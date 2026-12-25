using System.Collections.Concurrent;
using System.Text.Json;
using Confluent.Kafka;
using IotTelemetry.Shared;
using Microsoft.AspNetCore.SignalR;
using Npgsql;

namespace IotTelemetry.Api;

public sealed record LiveValue(string Id, double Value, DateTime Ts);

public interface ILiveClient
{
    Task Values(IReadOnlyCollection<LiveValue> values);
    Task Alert(AlertRaised alert);
}

/// <summary>The latest value of every device since this instance started.</summary>
public sealed class LatestValues : ConcurrentDictionary<string, LiveValue>;

/// <summary>A browser gets all latest values when it connects, and after that only changes.</summary>
public sealed class LiveHub(LatestValues latest) : Hub<ILiveClient>
{
    public override Task OnConnectedAsync() => Clients.Caller.Values([.. latest.Values]);
}

/// <summary>Reads the stream beside the processor and sends the latest value of each device once a second.</summary>
public sealed class LiveValues(
    StreamConfig stream, LatestValues latest, IHubContext<LiveHub, ILiveClient> hub, ILogger<LiveValues> log) : BackgroundService
{
    private readonly ConcurrentDictionary<string, LiveValue> changed = new();

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var reading = Task.Factory.StartNew(() => Read(ct), ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(ct))
        {
            var values = new List<LiveValue>();
            foreach (var id in changed.Keys)
                if (changed.TryRemove(id, out var value)) values.Add(value);
            if (values.Count > 0) await hub.Clients.All.Values(values);
        }
        await reading;
    }

    private void Read(CancellationToken ct)
    {
        using var consumer = new ConsumerBuilder<Ignore, byte[]>(stream.Consumer("api-live")).Build();
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (consumer.Assignment.Count == 0) AssignNewest(consumer, ct);
                if (consumer.Consume(1000) is { } message && Reading.FromJson(message.Message.Value) is { } r)
                    changed[r.DeviceId] = latest[r.DeviceId] = new(r.DeviceId, r.Value, r.Ts);
            }
            catch (KafkaException e)
            {
                log.LogWarning("Live values: {Reason}", e.Error.Reason);
                ct.WaitHandle.WaitOne(1000);
            }
        }
    }

    /// <summary>Every API instance needs all partitions and no history, so it takes them itself instead of joining a group.</summary>
    private void AssignNewest(IConsumer<Ignore, byte[]> consumer, CancellationToken ct)
    {
        using var admin = new DependentAdminClientBuilder(consumer.Handle).Build();
        var partitions = admin.GetMetadata(stream.Topic, TimeSpan.FromSeconds(10)).Topics.Single().Partitions;
        if (partitions.Count == 0) ct.WaitHandle.WaitOne(1000);
        else consumer.Assign(partitions.Select(p => new TopicPartitionOffset(stream.Topic, p.PartitionId, Offset.End)));
    }
}

/// <summary>Passes alerts on from the transaction that stored them (PostgreSQL NOTIFY) to the browsers.</summary>
public sealed class AlertListener(NpgsqlDataSource postgres, IHubContext<LiveHub, ILiveClient> hub, ILogger<AlertListener> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var connection = await postgres.OpenConnectionAsync(ct);
                connection.Notification += (_, e) =>
                    _ = hub.Clients.All.Alert(JsonSerializer.Deserialize<AlertRaised>(e.Payload, JsonSerializerOptions.Web)!);
                await using (var listen = new NpgsqlCommand("listen alerts", connection)) await listen.ExecuteNonQueryAsync(ct);
                while (true) await connection.WaitAsync(ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogWarning("Alert listener: {Reason}", e.Message);
                await Task.Delay(2000, ct);
            }
        }
    }
}
