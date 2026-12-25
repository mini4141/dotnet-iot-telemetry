using Confluent.Kafka;
using IotTelemetry.Processor;
using IotTelemetry.Shared;
using IotTelemetry.Shared.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MongoDB.Driver;
using Testcontainers.Kafka;
using Testcontainers.MongoDb;
using Testcontainers.PostgreSql;

namespace IotTelemetry.Tests.Integration;

public sealed class ProcessorTests : IAsyncLifetime
{
    private readonly KafkaContainer kafka = new KafkaBuilder("apache/kafka:4.0.0").Build();
    private readonly MongoDbContainer mongo = new MongoDbBuilder("mongo:8.0").Build();
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();

    public async ValueTask InitializeAsync() => await Task.WhenAll(kafka.StartAsync(), mongo.StartAsync(), postgres.StartAsync());

    public async ValueTask DisposeAsync()
    {
        await kafka.DisposeAsync();
        await mongo.DisposeAsync();
        await postgres.DisposeAsync();
    }

    [Fact]
    public async Task Every_reading_is_stored_once_although_all_are_delivered_twice_and_the_processor_restarts()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = await CreateSchemaWithDevices(ct);
        var start = DateTime.UtcNow;
        var readings = Enumerable.Range(1, 200).SelectMany(seq => Enumerable.Range(1, 5).Select(d =>
            new Reading($"pump-{d}", "hamburg", seq, start, d == 1 && seq == 100 ? 99 : 50))).ToList();

        await Publish(readings);
        using (var first = Processor())
        {
            await first.StartAsync(ct);
            await Until(async () => await Raw(first).CountDocumentsAsync(_ => true, cancellationToken: ct) >= 1000);
            await first.StopAsync(ct);
        }
        await Publish(readings); // the same readings at new offsets, as after a lost acknowledgement
        await Publish([new Reading("pump-1", "hamburg", 201, start, 50)]);
        using var second = Processor();
        await second.StartAsync(ct);
        await Until(async () => await db.Rollups.Where(r => r.DeviceId == "pump-1").SumAsync(r => r.Count, ct) >= 201);
        await second.StopAsync(ct);

        Assert.Equal(1001, await Raw(second).CountDocumentsAsync(_ => true, cancellationToken: ct));
        Assert.Equal(1001, await db.Rollups.SumAsync(r => r.Count, ct));
        var alert = await db.Alerts.SingleAsync(ct);
        Assert.Equal(("pump-1", 99d, 85d), (alert.DeviceId, alert.Value, alert.Limit));
    }

    private IHost Processor()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["KAFKA_BOOTSTRAP"] = kafka.GetBootstrapAddress(),
            ["MONGO_CONNECTION"] = mongo.GetConnectionString(),
            ["POSTGRES_CONNECTION"] = postgres.GetConnectionString(),
        });
        builder.Services.AddProcessor(builder.Configuration);
        return builder.Build();
    }

    private static IMongoCollection<ReadingDocument> Raw(IHost host) => host.Services.GetRequiredService<IMongoCollection<ReadingDocument>>();

    private async Task<PlatformDb> CreateSchemaWithDevices(CancellationToken ct)
    {
        var db = new PlatformDb(new DbContextOptionsBuilder<PlatformDb>().UseNpgsql(postgres.GetConnectionString()).Options);
        await db.Database.MigrateAsync(ct);
        db.Devices.AddRange(Enumerable.Range(1, 5).Select(d => new Device { Id = $"pump-{d}", Site = "hamburg", Type = "pump" }));
        await db.SaveChangesAsync(ct);
        return db;
    }

    private async Task Publish(IEnumerable<Reading> readings)
    {
        using var producer = new ProducerBuilder<string, byte[]>(new ProducerConfig { BootstrapServers = kafka.GetBootstrapAddress() }).Build();
        foreach (var reading in readings) producer.Produce("telemetry", new() { Key = reading.DeviceId, Value = reading.ToJson() });
        producer.Flush(TimeSpan.FromSeconds(30));
        await Task.CompletedTask;
    }

    private static async Task Until(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "timed out");
            await Task.Delay(200);
        }
    }
}
