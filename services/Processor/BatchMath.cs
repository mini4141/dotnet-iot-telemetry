using IotTelemetry.Shared;

namespace IotTelemetry.Processor;

public sealed record Rollup(string DeviceId, DateTime Hour, double Min, double Max, double Avg, long Count);

/// <summary>The rules of the processor, free of any database.</summary>
public static class BatchMath
{
    /// <summary>Drops readings that the rollups already contain, and repeats inside the batch.</summary>
    public static List<Reading> OnlyNew(IEnumerable<Reading> batch, IReadOnlyDictionary<string, long> watermarks)
    {
        var last = new Dictionary<string, long>(watermarks);
        var fresh = new List<Reading>();
        foreach (var reading in batch)
        {
            if (last.TryGetValue(reading.DeviceId, out var seq) && reading.Seq <= seq) continue;
            last[reading.DeviceId] = reading.Seq;
            fresh.Add(reading);
        }
        return fresh;
    }

    public static List<Rollup> Rollups(IEnumerable<Reading> readings) =>
        [.. readings
            .GroupBy(r => (r.DeviceId, Hour: Hour(r.Ts)))
            .Select(g => new Rollup(g.Key.DeviceId, g.Key.Hour, g.Min(r => r.Value), g.Max(r => r.Value), g.Average(r => r.Value), g.LongCount()))];

    /// <summary>The first reading above the limit for each device.</summary>
    public static List<(Reading Reading, double Limit)> Breaches(IEnumerable<Reading> readings, IReadOnlyDictionary<string, double> limits) =>
        [.. readings
            .Where(r => limits.TryGetValue(r.DeviceId, out var limit) && r.Value > limit)
            .DistinctBy(r => r.DeviceId)
            .Select(r => (r, limits[r.DeviceId]))];

    private static DateTime Hour(DateTime ts) => new(ts.Year, ts.Month, ts.Day, ts.Hour, 0, 0, DateTimeKind.Utc);
}
