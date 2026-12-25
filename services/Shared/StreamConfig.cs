using Confluent.Kafka;
using Microsoft.Extensions.Configuration;

namespace IotTelemetry.Shared;

/// <summary>Kafka client settings. With a connection string the same code talks to Azure Event Hubs.</summary>
public sealed class StreamConfig(IConfiguration config)
{
    public const string ProcessorGroup = "processor";

    public string Topic { get; } = config["KAFKA_TOPIC"] ?? "telemetry";

    private T Common<T>(T client) where T : ClientConfig
    {
        client.BootstrapServers = config.Required("KAFKA_BOOTSTRAP");
        var connectionString = config["EVENTHUBS_CONNECTION"];
        if (!string.IsNullOrEmpty(connectionString))
        {
            client.SecurityProtocol = SecurityProtocol.SaslSsl;
            client.SaslMechanism = SaslMechanism.Plain;
            client.SaslUsername = "$ConnectionString";
            client.SaslPassword = connectionString;
        }
        client.SocketKeepaliveEnable = true;
        return client;
    }

    public ProducerConfig Producer() => Common(new ProducerConfig
    {
        Acks = Acks.All,
        EnableIdempotence = true, // keeps the order per device across retries
        LingerMs = 10,
        MessageTimeoutMs = 120_000,
    });

    public ConsumerConfig Consumer(string group) => Common(new ConsumerConfig
    {
        GroupId = group,
        EnableAutoCommit = false,
        AutoOffsetReset = AutoOffsetReset.Earliest,
        SessionTimeoutMs = 10_000, // a killed processor is replaced after ten seconds
        HeartbeatIntervalMs = 3_000,
    });
}

public static class ConfigurationExtensions
{
    public static string Required(this IConfiguration config, string name) =>
        config[name] is { Length: > 0 } value ? value : throw new InvalidOperationException($"{name} is not set");
}
