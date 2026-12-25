using IotTelemetry.Shared;
using MongoDB.Driver;
using Npgsql;

namespace IotTelemetry.Processor;

/// <summary>
/// Stores one batch. Every step may run twice for the same readings:
/// MongoDB refuses a second copy by its unique index, PostgreSQL skips everything up to the watermark of the device.
/// </summary>
public sealed class BatchWriter(NpgsqlDataSource postgres, IMongoCollection<ReadingDocument> readings)
{
    private const int DuplicateKey = 11000;
    private Dictionary<string, double> limits = [];
    private DateTime limitsLoaded;

    public sealed record Result(int Stored, int Alerts);

    public async Task<Result> Store(IReadOnlyList<Reading> batch, CancellationToken ct)
    {
        if (limitsLoaded < DateTime.UtcNow.AddSeconds(-10) || batch.Any(r => !limits.ContainsKey(r.DeviceId))) await LoadLimits(ct);
        batch = [.. batch.Where(r => limits.ContainsKey(r.DeviceId))]; // not in the registry
        if (batch.Count == 0) return new(0, 0);

        await StoreRaw(batch, ct);
        return await StoreDerived(batch, ct);
    }

    private async Task StoreRaw(IReadOnlyList<Reading> batch, CancellationToken ct)
    {
        var documents = batch.Select(r => new ReadingDocument { DeviceId = r.DeviceId, Site = r.Site, Seq = r.Seq, Ts = r.Ts, Value = r.Value });
        try
        {
            await readings.InsertManyAsync(documents, new InsertManyOptions { IsOrdered = false }, ct);
        }
        catch (MongoBulkWriteException<ReadingDocument> e) when (e.WriteConcernError is null && e.WriteErrors.All(w => w.Code == DuplicateKey))
        {
            // Stored by an earlier attempt.
        }
    }

    private async Task<Result> StoreDerived(IReadOnlyList<Reading> batch, CancellationToken ct)
    {
        await using var connection = await postgres.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        var watermarks = new Dictionary<string, long>();
        await using (var select = new NpgsqlCommand(
            "select device_id, last_seq from ingest_watermarks where device_id = any($1) order by device_id for update", connection, transaction))
        {
            select.Parameters.Add(new() { Value = batch.Select(r => r.DeviceId).Distinct().ToArray() });
            await using var rows = await select.ExecuteReaderAsync(ct);
            while (await rows.ReadAsync(ct)) watermarks[rows.GetString(0)] = rows.GetInt64(1);
        }

        var fresh = BatchMath.OnlyNew(batch, watermarks);
        if (fresh.Count == 0) return new(0, 0);

        await UpsertRollups(connection, transaction, BatchMath.Rollups(fresh), ct);
        await MoveWatermarks(connection, transaction, fresh, ct);
        var alerts = await RaiseAlerts(connection, transaction, BatchMath.Breaches(fresh, limits), ct);
        await transaction.CommitAsync(ct);
        return new(fresh.Count, alerts);
    }

    private static async Task UpsertRollups(NpgsqlConnection connection, NpgsqlTransaction transaction, List<Rollup> rollups, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            insert into rollups_hourly as r (device_id, hour, min, max, avg, count)
            select * from unnest($1::text[], $2::timestamptz[], $3::float8[], $4::float8[], $5::float8[], $6::bigint[])
            on conflict (device_id, hour) do update set
              min = least(r.min, excluded.min),
              max = greatest(r.max, excluded.max),
              avg = (r.avg * r.count + excluded.avg * excluded.count) / (r.count + excluded.count),
              count = r.count + excluded.count
            """, connection, transaction);
        command.Parameters.Add(new() { Value = rollups.Select(r => r.DeviceId).ToArray() });
        command.Parameters.Add(new() { Value = rollups.Select(r => r.Hour).ToArray() });
        command.Parameters.Add(new() { Value = rollups.Select(r => r.Min).ToArray() });
        command.Parameters.Add(new() { Value = rollups.Select(r => r.Max).ToArray() });
        command.Parameters.Add(new() { Value = rollups.Select(r => r.Avg).ToArray() });
        command.Parameters.Add(new() { Value = rollups.Select(r => r.Count).ToArray() });
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task MoveWatermarks(NpgsqlConnection connection, NpgsqlTransaction transaction, List<Reading> fresh, CancellationToken ct)
    {
        var last = fresh.GroupBy(r => r.DeviceId).Select(g => (Id: g.Key, Seq: g.Max(r => r.Seq))).ToList();
        await using var command = new NpgsqlCommand("""
            insert into ingest_watermarks (device_id, last_seq)
            select * from unnest($1::text[], $2::bigint[])
            on conflict (device_id) do update set last_seq = excluded.last_seq
            """, connection, transaction);
        command.Parameters.Add(new() { Value = last.Select(l => l.Id).ToArray() });
        command.Parameters.Add(new() { Value = last.Select(l => l.Seq).ToArray() });
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>The notification is part of the transaction, so the API hears of every stored alert and of no other.</summary>
    private static async Task<int> RaiseAlerts(
        NpgsqlConnection connection, NpgsqlTransaction transaction, List<(Reading Reading, double Limit)> breaches, CancellationToken ct)
    {
        if (breaches.Count == 0) return 0;
        await using var command = new NpgsqlCommand("""
            with raised as (
              insert into alerts (device_id, value, "limit", raised_at)
              select * from unnest($1::text[], $2::float8[], $3::float8[], $4::timestamptz[])
              on conflict (device_id) where acked_at is null do nothing
              returning id, device_id, value, "limit", raised_at)
            select pg_notify('alerts', json_build_object('id', raised.id, 'deviceId', device_id, 'site', site,
              'value', value, 'limit', "limit", 'raisedAt', raised_at)::text)
            from raised join devices on devices.id = device_id
            """, connection, transaction);
        command.Parameters.Add(new() { Value = breaches.Select(b => b.Reading.DeviceId).ToArray() });
        command.Parameters.Add(new() { Value = breaches.Select(b => b.Reading.Value).ToArray() });
        command.Parameters.Add(new() { Value = breaches.Select(b => b.Limit).ToArray() });
        command.Parameters.Add(new() { Value = breaches.Select(b => b.Reading.Ts).ToArray() });
        var raised = 0;
        await using var rows = await command.ExecuteReaderAsync(ct);
        while (await rows.ReadAsync(ct)) raised++;
        return raised;
    }

    private async Task LoadLimits(CancellationToken ct)
    {
        await using var command = postgres.CreateCommand("""select d.id, r."limit" from devices d join device_rules r on r.type = d.type""");
        await using var rows = await command.ExecuteReaderAsync(ct);
        var loaded = new Dictionary<string, double>();
        while (await rows.ReadAsync(ct)) loaded[rows.GetString(0)] = rows.GetDouble(1);
        limits = loaded;
        limitsLoaded = DateTime.UtcNow;
    }
}
