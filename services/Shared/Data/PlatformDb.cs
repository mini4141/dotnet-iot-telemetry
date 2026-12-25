using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace IotTelemetry.Shared.Data;

public sealed class Device
{
    public required string Id { get; set; }
    public required string Site { get; set; }
    public required string Type { get; set; }
    public bool Enabled { get; set; } = true;
}

/// <summary>What a device type measures and the limit above which an alert is raised.</summary>
public sealed class DeviceRule
{
    public required string Type { get; set; }
    public required string Metric { get; set; }
    public required string Unit { get; set; }
    public double Limit { get; set; }
}

public sealed class HourlyRollup
{
    public required string DeviceId { get; set; }
    public DateTime Hour { get; set; }
    public double Min { get; set; }
    public double Max { get; set; }
    public double Avg { get; set; }
    public long Count { get; set; }
}

/// <summary>The highest sequence number per device that the rollups already contain.</summary>
public sealed class Watermark
{
    public required string DeviceId { get; set; }
    public long LastSeq { get; set; }
}

public sealed class Alert
{
    public long Id { get; set; }
    public required string DeviceId { get; set; }
    public double Value { get; set; }
    public double Limit { get; set; }
    public DateTime RaisedAt { get; set; }
    public DateTime? AckedAt { get; set; }
}

public sealed class PlatformDb(DbContextOptions<PlatformDb> options) : DbContext(options)
{
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<DeviceRule> Rules => Set<DeviceRule>();
    public DbSet<HourlyRollup> Rollups => Set<HourlyRollup>();
    public DbSet<Alert> Alerts => Set<Alert>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Device>(e =>
        {
            e.ToTable("devices");
            e.HasIndex(d => d.Site);
            e.HasOne<DeviceRule>().WithMany().HasForeignKey(d => d.Type);
        });
        model.Entity<DeviceRule>(e =>
        {
            e.ToTable("device_rules").HasKey(r => r.Type);
            e.HasData(
                new DeviceRule { Type = "pump", Metric = "Temperature", Unit = "°C", Limit = 85 },
                new DeviceRule { Type = "motor", Metric = "Vibration", Unit = "mm/s", Limit = 7.1 },
                new DeviceRule { Type = "compressor", Metric = "Pressure", Unit = "bar", Limit = 10 },
                new DeviceRule { Type = "furnace", Metric = "Temperature", Unit = "°C", Limit = 920 });
        });
        model.Entity<HourlyRollup>(e =>
        {
            e.ToTable("rollups_hourly").HasKey(r => new { r.DeviceId, r.Hour });
            e.HasOne<Device>().WithMany().HasForeignKey(r => r.DeviceId);
        });
        model.Entity<Watermark>(e =>
        {
            e.ToTable("ingest_watermarks").HasKey(w => w.DeviceId);
            e.HasOne<Device>().WithMany().HasForeignKey(w => w.DeviceId);
        });
        model.Entity<Alert>(e =>
        {
            e.ToTable("alerts");
            e.HasOne<Device>().WithMany().HasForeignKey(a => a.DeviceId);
            // One open alert per device: a machine above its limit does not raise one per reading.
            e.HasIndex(a => a.DeviceId).IsUnique().HasFilter("acked_at is null").HasDatabaseName("alerts_one_open");
            e.HasIndex(a => a.RaisedAt);
        });
        foreach (var property in model.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
            property.SetColumnName(SnakeCase(property.Name));
    }

    private static string SnakeCase(string name) =>
        string.Concat(name.Select((c, i) => char.IsUpper(c) ? (i > 0 ? "_" : "") + char.ToLowerInvariant(c) : c.ToString()));
}

/// <summary>Used by "dotnet ef migrations add" only.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<PlatformDb>
{
    public PlatformDb CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<PlatformDb>().UseNpgsql("Host=design-time").Options);
}
