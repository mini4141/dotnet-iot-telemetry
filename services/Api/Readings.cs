using IotTelemetry.Shared;
using IotTelemetry.Shared.Data;
using Microsoft.EntityFrameworkCore;
using MongoDB.Driver;

namespace IotTelemetry.Api;

public sealed record ReadingView(long Seq, DateTime Ts, double Value);

public static class Readings
{
    public static void MapReadings(this RouteGroupBuilder group)
    {
        group.MapGet("/", async (string deviceId, int? limit, IMongoCollection<ReadingDocument> readings, CancellationToken ct) =>
        {
            var latest = await readings.Find(r => r.DeviceId == deviceId)
                .SortByDescending(r => r.Seq)
                .Limit(Math.Clamp(limit ?? 200, 1, 2000))
                .Project(r => new ReadingView(r.Seq, r.Ts, r.Value))
                .ToListAsync(ct);
            latest.Reverse();
            return latest;
        });

        group.MapGet("/hourly", async (string deviceId, IDbContextFactory<PlatformDb> dbs, CancellationToken ct) =>
        {
            await using var db = await dbs.CreateDbContextAsync(ct);
            return await db.Rollups.AsNoTracking().Where(r => r.DeviceId == deviceId)
                .OrderByDescending(r => r.Hour).Take(24).ToListAsync(ct);
        });
    }
}
