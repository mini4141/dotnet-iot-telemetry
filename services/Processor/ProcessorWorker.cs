using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text;
using Confluent.Kafka;
using IotTelemetry.Shared;
using MongoDB.Driver;

namespace IotTelemetry.Processor;

public static class ProcessorSetup
{
    public static IServiceCollection AddProcessor(this IServiceCollection services, IConfiguration config) => services
        .AddStores(config)
        .AddSingleton<StreamConfig>()
        .AddSingleton<BatchWriter>()
        .AddHostedService<ProcessorWorker>();
}

/// <summary>Reads the stream in batches. Offsets are committed only after both databases accepted the batch.</summary>
public sealed class ProcessorWorker(
    StreamConfig stream, BatchWriter writer, IMongoCollection<ReadingDocument> readings, ILogger<ProcessorWorker> log) : BackgroundService
{
    private const int MaxBatch = 1000;
    private static readonly TimeSpan MaxWait = TimeSpan.FromMilliseconds(300);
    private static readonly Counter<long> Stored = Observability.Meter.CreateCounter<long>("telemetry.readings.stored");
    private static readonly Counter<long> Skipped = Observability.Meter.CreateCounter<long>("telemetry.readings.skipped");
    private static readonly Counter<long> Alerts = Observability.Meter.CreateCounter<long>("telemetry.alerts.raised");
    private static readonly Histogram<double> BatchTime = Observability.Meter.CreateHistogram("telemetry.batch.duration", "s",
        advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.01, 0.025, 0.05, 0.075, 0.1, 0.15, 0.2, 0.3, 0.5, 1, 2, 5] });

    protected override Task ExecuteAsync(CancellationToken ct) => Task.Factory.StartNew(
        () => Run(ct), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();

    private async Task Run(CancellationToken ct)
    {
        await Retry("create the MongoDB index", async () => { await readings.EnsureIndexes(ct); return true; }, ct);
        using var consumer = new ConsumerBuilder<string, byte[]>(stream.Consumer(StreamConfig.ProcessorGroup))
            .SetErrorHandler((_, e) => log.LogWarning("Stream: {Reason}", e.Reason))
            .SetPartitionsAssignedHandler((_, p) => log.LogInformation("Assigned partitions {Partitions}", string.Join(",", p.Select(x => x.Partition.Value))))
            .Build();
        consumer.Subscribe(stream.Topic);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var messages = NextBatch(consumer, ct);
                if (messages.Count == 0) continue;
                var started = DateTime.UtcNow;
                var clock = Stopwatch.StartNew();
                var batch = messages.Select(m => Reading.FromJson(m.Message.Value)).OfType<Reading>().ToList();

                var result = await Retry("store the batch", () => writer.Store(batch, ct), ct);
                consumer.Commit(messages
                    .GroupBy(m => m.TopicPartition)
                    .Select(g => new TopicPartitionOffset(g.Key, g.Max(m => m.Offset.Value) + 1)));

                Stored.Add(result.Stored);
                Skipped.Add(messages.Count - result.Stored);
                Alerts.Add(result.Alerts);
                BatchTime.Record(clock.Elapsed.TotalSeconds);
                Trace(messages, started);
            }
        }
        catch (OperationCanceledException) { }
        finally { consumer.Close(); }
    }

    private static List<ConsumeResult<string, byte[]>> NextBatch(IConsumer<string, byte[]> consumer, CancellationToken ct)
    {
        var messages = new List<ConsumeResult<string, byte[]>>();
        var clock = Stopwatch.StartNew();
        while (messages.Count < MaxBatch && clock.Elapsed < MaxWait && !ct.IsCancellationRequested)
        {
            ConsumeResult<string, byte[]>? message;
            try { message = consumer.Consume(TimeSpan.FromMilliseconds(50)); }
            catch (ConsumeException e) when (!e.Error.IsFatal) { continue; } // for example: the topic does not exist yet
            if (message is not null) messages.Add(message);
        }
        return messages;
    }

    private async Task<T> Retry<T>(string what, Func<Task<T>> action, CancellationToken ct)
    {
        for (var wait = 1; ; wait = Math.Min(wait * 2, 10))
        {
            try { return await action(); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "Could not {What}, next try in {Wait} s", what, wait);
                await Task.Delay(TimeSpan.FromSeconds(wait), ct);
            }
        }
    }

    /// <summary>Continues the trace that the bridge started for a sampled reading.</summary>
    private static void Trace(List<ConsumeResult<string, byte[]>> messages, DateTime started)
    {
        foreach (var message in messages)
        {
            if (message.Message.Headers?.TryGetLastBytes(Observability.TraceParent, out var id) != true) continue;
            if (!ActivityContext.TryParse(Encoding.ASCII.GetString(id), null, out var parent)) continue;
            using var activity = Observability.Traces.StartActivity("processor store batch", ActivityKind.Consumer, parent, startTime: started);
            activity?.SetTag("batch.size", messages.Count).SetTag("device.id", message.Message.Key);
        }
    }
}
