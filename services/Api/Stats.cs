using IotTelemetry.Shared;
using IotTelemetry.Shared.Data;
using Microsoft.EntityFrameworkCore;
using MongoDB.Driver;

namespace IotTelemetry.Api;

/// <param name="RolledUp">Readings contained in the hourly rollups in PostgreSQL.</param>
/// <param name="Raw">Readings in MongoDB, only with exact=true because it counts every document.</param>
public sealed record StatsView(int Devices, int OpenAlerts, long RolledUp, long? Raw, long Lag);

public static class Stats
{
    public static async Task<StatsView> Get(
        bool? exact, IDbContextFactory<PlatformDb> dbs, IMongoCollection<ReadingDocument> readings, LagMonitor lag, CancellationToken ct)
    {
        await using var db = await dbs.CreateDbContextAsync(ct);
        return new(
            await db.Devices.CountAsync(ct),
            await db.Alerts.CountAsync(a => a.AckedAt == null, ct),
            await db.Rollups.SumAsync(r => r.Count, ct),
            exact == true ? await readings.CountDocumentsAsync(FilterDefinition<ReadingDocument>.Empty, cancellationToken: ct) : null,
            lag.Current);
    }
}
