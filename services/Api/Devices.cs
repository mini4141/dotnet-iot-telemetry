using System.Text.RegularExpressions;
using IotTelemetry.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace IotTelemetry.Api;

public sealed record DeviceView(string Id, string Site, string Type, bool Enabled, string Metric, string Unit, double Limit);
public sealed record NewDevice(string Id, string Site, string Type);
public sealed record NewFleet(string[] Sites, int PerSite);
public sealed record DeviceCredentials(string Id, string Site, string Type, string Password);
public sealed record DeviceChange(bool Enabled);

public static partial class Devices
{
    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,48}$")]
    private static partial Regex Name(); // ends up in MQTT topics, so no wildcards or slashes

    public static void MapDevices(this RouteGroupBuilder group)
    {
        group.MapGet("/", async (IDbContextFactory<PlatformDb> dbs, string? site, CancellationToken ct) =>
        {
            await using var db = await dbs.CreateDbContextAsync(ct);
            return await db.Devices
                .Where(d => site == null || d.Site == site)
                .OrderBy(d => d.Id)
                .Join(db.Rules, d => d.Type, r => r.Type, (d, r) => new DeviceView(d.Id, d.Site, d.Type, d.Enabled, r.Metric, r.Unit, r.Limit))
                .ToListAsync(ct);
        });

        group.MapPost("/", async Task<IResult> (NewDevice request, IDbContextFactory<PlatformDb> dbs, BrokerAccounts broker, CancellationToken ct) =>
        {
            await using var db = await dbs.CreateDbContextAsync(ct);
            if (!Name().IsMatch(request.Id) || !Name().IsMatch(request.Site))
                return Results.Problem("Id and site take lower case letters, digits and hyphens.", statusCode: 400);
            if (!await db.Rules.AnyAsync(r => r.Type == request.Type, ct))
                return Results.Problem($"Unknown device type {request.Type}.", statusCode: 400);
            if (await db.Devices.AnyAsync(d => d.Id == request.Id, ct))
                return Results.Problem($"Device {request.Id} exists already.", statusCode: 409);
            var device = new Device { Id = request.Id, Site = request.Site, Type = request.Type };
            db.Devices.Add(device);
            await db.SaveChangesAsync(ct);
            await broker.Provision([device], ct);
            return Results.Created($"/api/devices/{device.Id}", Credentials(device, broker));
        }).Produces<DeviceCredentials>(201).ProducesProblem(400).ProducesProblem(409);

        // Registers whole sites at once. Repeating the call returns the same devices and credentials.
        group.MapPost("/fleet", async Task<IResult> (NewFleet request, IDbContextFactory<PlatformDb> dbs, BrokerAccounts broker, CancellationToken ct) =>
        {
            if (request.PerSite is < 1 or > 500 || request.Sites.Length is < 1 or > 20 || !request.Sites.All(s => Name().IsMatch(s)))
                return Results.Problem("Give 1 to 20 sites and 1 to 500 devices per site.", statusCode: 400);
            await using var db = await dbs.CreateDbContextAsync(ct);
            var types = await db.Rules.Select(r => r.Type).OrderBy(t => t).ToArrayAsync(ct);
            var fleet = request.Sites.SelectMany(site => Enumerable.Range(1, request.PerSite).Select(n =>
            {
                var type = types[n % types.Length];
                return new Device { Id = $"{site}-{type}-{n:000}", Site = site, Type = type };
            })).ToList();
            var ids = fleet.Select(d => d.Id).ToList();
            var known = await db.Devices.Where(d => ids.Contains(d.Id)).Select(d => d.Id).ToHashSetAsync(ct);
            var added = fleet.Where(d => !known.Contains(d.Id)).ToList();
            db.Devices.AddRange(added);
            await db.SaveChangesAsync(ct);
            await broker.Provision(added, ct);
            return Results.Ok(fleet.Select(d => Credentials(d, broker)));
        }).Produces<DeviceCredentials[]>().ProducesProblem(400);

        group.MapPatch("/{id}", async Task<IResult> (string id, DeviceChange change, IDbContextFactory<PlatformDb> dbs, BrokerAccounts broker, CancellationToken ct) =>
        {
            await using var db = await dbs.CreateDbContextAsync(ct);
            if (await db.Devices.FindAsync([id], ct) is not { } device) return Results.NotFound();
            device.Enabled = change.Enabled;
            await db.SaveChangesAsync(ct);
            await broker.SetEnabled(device, ct);
            return Results.NoContent();
        }).Produces(204).ProducesProblem(404);
    }

    private static DeviceCredentials Credentials(Device device, BrokerAccounts broker) =>
        new(device.Id, device.Site, device.Type, broker.Password(device.Id));
}
