using System.Diagnostics.Metrics;
using Confluent.Kafka;
using IotTelemetry.Shared;

namespace IotTelemetry.Api;

/// <summary>
/// Measures how many readings wait for the processor. It lives outside the processor,
/// because the number matters most while the processor is down.
/// </summary>
public sealed class LagMonitor : BackgroundService
{
    private readonly StreamConfig stream;
    private readonly ILogger<LagMonitor> log;

    public long Current { get; private set; }

    public LagMonitor(StreamConfig stream, ILogger<LagMonitor> log)
    {
        (this.stream, this.log) = (stream, log);
        Observability.Meter.CreateObservableGauge("telemetry.stream.lag", () => new Measurement<long>(Current));
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Yield();
        // Asks for the committed offsets of the group without joining it.
        using var consumer = new ConsumerBuilder<Ignore, Ignore>(stream.Consumer(StreamConfig.ProcessorGroup)).Build();
        using var admin = new DependentAdminClientBuilder(consumer.Handle).Build();
        while (!ct.IsCancellationRequested)
        {
            try { Current = await Task.Run(() => Measure(consumer, admin), ct); }
            catch (KafkaException e) { log.LogWarning("Lag is unknown: {Reason}", e.Error.Reason); }
            await Task.Delay(2000, ct);
        }
    }

    private long Measure(IConsumer<Ignore, Ignore> consumer, IAdminClient admin)
    {
        var timeout = TimeSpan.FromSeconds(10);
        var partitions = admin.GetMetadata(stream.Topic, timeout).Topics.Single().Partitions
            .Select(p => new TopicPartition(stream.Topic, p.PartitionId)).ToList();
        if (partitions.Count == 0) return 0; // topic does not exist yet
        return consumer.Committed(partitions, timeout).Sum(committed =>
        {
            var range = consumer.QueryWatermarkOffsets(committed.TopicPartition, timeout);
            var done = committed.Offset.IsSpecial ? range.Low.Value : committed.Offset.Value;
            return Math.Max(0, range.High.Value - Math.Max(done, range.Low.Value));
        });
    }
}
