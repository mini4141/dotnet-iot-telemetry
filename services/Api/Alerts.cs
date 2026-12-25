using IotTelemetry.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace IotTelemetry.Api;

public sealed record AlertView(
    long Id, string DeviceId, string Site, string Metric, string Unit, double Value, double Limit, DateTime RaisedAt, DateTime? AckedAt);

public static class Alerts
{
    public static void MapAlerts(this RouteGroupBuilder group)
    {
        // Open alerts first, then the latest acknowledged ones.
        group.MapGet("/", async (IDbContextFactory<PlatformDb> dbs, CancellationToken ct) =>
        {
            await using var db = await dbs.CreateDbContextAsync(ct);
            return await (
                from alert in db.Alerts
                join device in db.Devices on alert.DeviceId equals device.Id
                join rule in db.Rules on device.Type equals rule.Type
                orderby alert.AckedAt != null, alert.RaisedAt descending
                select new AlertView(alert.Id, alert.DeviceId, device.Site, rule.Metric, rule.Unit, alert.Value, alert.Limit, alert.RaisedAt, alert.AckedAt))
                .Take(100).ToListAsync(ct);
        });

        group.MapPost("/{id:long}/ack", async Task<IResult> (long id, IDbContextFactory<PlatformDb> dbs, CancellationToken ct) =>
        {
            await using var db = await dbs.CreateDbContextAsync(ct);
            var changed = await db.Alerts.Where(a => a.Id == id && a.AckedAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(a => a.AckedAt, DateTime.UtcNow), ct);
            return changed == 1 ? Results.NoContent() : Results.NotFound();
        }).Produces(204).ProducesProblem(404);
    }
}
