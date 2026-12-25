using IotTelemetry.Shared.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using Npgsql;

namespace IotTelemetry.Shared;

public sealed class ReadingDocument
{
    [BsonId] public ObjectId Id { get; set; }
    [BsonElement("deviceId")] public required string DeviceId { get; set; }
    [BsonElement("site")] public required string Site { get; set; }
    [BsonElement("seq")] public long Seq { get; set; }
    [BsonElement("ts")] public DateTime Ts { get; set; }
    [BsonElement("value")] public double Value { get; set; }
}

public static class Stores
{
    public static IServiceCollection AddStores(this IServiceCollection services, IConfiguration config)
    {
        var postgres = NpgsqlDataSource.Create(config.Required("POSTGRES_CONNECTION"));
        services.AddSingleton(postgres);
        services.AddDbContextFactory<PlatformDb>(o => o.UseNpgsql(postgres));
        services.AddSingleton<IMongoClient>(_ => new MongoClient(config.Required("MONGO_CONNECTION")));
        services.AddSingleton(sp => sp.GetRequiredService<IMongoClient>()
            .GetDatabase("telemetry")
            .GetCollection<ReadingDocument>("readings", new() { WriteConcern = WriteConcern.W1.With(journal: true) }));
        return services;
    }

    public static Task EnsureIndexes(this IMongoCollection<ReadingDocument> readings, CancellationToken ct) =>
        readings.Indexes.CreateOneAsync(new CreateIndexModel<ReadingDocument>(
            Builders<ReadingDocument>.IndexKeys.Ascending(r => r.DeviceId).Descending(r => r.Seq),
            new CreateIndexOptions { Unique = true, Name = "device_seq" }), cancellationToken: ct);
}
