using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Buffers;
using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using IotTelemetry.Shared;
using MQTTnet;
using MQTTnet.Formatter;

namespace IotTelemetry.Bridge;

/// <summary>
/// Forwards device messages from MQTT to the stream. A message is acknowledged to the broker only
/// after the stream has stored it, so a crash here makes the broker deliver it again.
/// </summary>
public sealed class BridgeWorker(
    IConfiguration config, StreamConfig stream, IHostApplicationLifetime lifetime, ILogger<BridgeWorker> log) : BackgroundService
{
    private const string Topics = "sites/+/devices/+/telemetry";
    private static readonly Counter<long> Forwarded = Observability.Meter.CreateCounter<long>("telemetry.readings.forwarded");
    private static readonly Counter<long> Malformed = Observability.Meter.CreateCounter<long>("telemetry.readings.malformed");

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var producer = new ProducerBuilder<string, byte[]>(stream.Producer())
            .SetErrorHandler((_, e) => log.LogWarning("Stream: {Reason}", e.Reason)).Build();
        using var mqtt = new MqttClientFactory().CreateMqttClient();
        mqtt.ApplicationMessageReceivedAsync += e => Forward(e, producer, ct);

        // The session survives a restart of the bridge: the broker keeps messages for it in the meantime.
        var options = new MqttClientOptionsBuilder()
            .WithTcpServer(config.Required("MQTT_HOST"), 1883)
            .WithProtocolVersion(MqttProtocolVersion.V500)
            .WithClientId("bridge").WithCredentials("bridge", config.Required("MQTT_BRIDGE_PASSWORD"))
            .WithCleanStart(false).WithSessionExpiryInterval(3600)
            .WithReceiveMaximum(2000)
            .Build();

        while (!ct.IsCancellationRequested)
        {
            if (!mqtt.IsConnected)
            {
                try
                {
                    await mqtt.ConnectAsync(options, ct);
                    await mqtt.SubscribeAsync(new MqttClientSubscribeOptionsBuilder()
                        .WithTopicFilter(f => f.WithTopic(Topics).WithAtLeastOnceQoS()).Build(), ct);
                    log.LogInformation("Connected to the MQTT broker, forwarding {Topics} to {Topic}", Topics, stream.Topic);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // Until the API has created the bridge account, the broker refuses it.
                    log.LogWarning("MQTT connection failed: {Reason}", e.Message);
                }
            }
            await Task.Delay(1000, ct);
        }
    }

    private Task Forward(MqttApplicationMessageReceivedEventArgs e, IProducer<string, byte[]> producer, CancellationToken ct)
    {
        e.AutoAcknowledge = false;
        var topic = e.ApplicationMessage.Topic.Split('/'); // the broker lets a device publish to its own topic only
        DevicePayload? payload = null;
        try { payload = JsonSerializer.Deserialize<DevicePayload>(e.ApplicationMessage.Payload.ToArray(), JsonSerializerOptions.Web); }
        catch (JsonException) { }
        if (payload is null)
        {
            Malformed.Add(1);
            return e.AcknowledgeAsync(ct);
        }

        var reading = new Reading(topic[3], topic[1], payload.Seq, payload.Ts.ToUniversalTime(), payload.Value);
        var message = new Message<string, byte[]> { Key = reading.DeviceId, Value = reading.ToJson() };
        var activity = Observability.Traces.StartActivity("bridge forward", ActivityKind.Producer, default(ActivityContext));
        if (activity is { Recorded: true })
        {
            activity.SetTag("device.id", reading.DeviceId).SetTag("device.seq", reading.Seq);
            message.Headers = new Headers { { Observability.TraceParent, Encoding.ASCII.GetBytes(activity.Id!) } };
        }
        Activity.Current = null;

        while (true)
        {
            try
            {
                producer.Produce(stream.Topic, message, report => Delivered(report, e, activity, ct));
                return Task.CompletedTask;
            }
            catch (ProduceException<string, byte[]> full) when (full.Error.Code == ErrorCode.Local_QueueFull)
            {
                producer.Poll(TimeSpan.FromMilliseconds(100));
            }
        }
    }

    private void Delivered(DeliveryReport<string, byte[]> report, MqttApplicationMessageReceivedEventArgs e, Activity? activity, CancellationToken ct)
    {
        activity?.Dispose();
        if (report.Error.IsError)
        {
            // Not acknowledged. Restart, so that the broker sends the open messages again in order.
            log.LogCritical("Delivery failed: {Reason}", report.Error.Reason);
            Environment.ExitCode = 1;
            lifetime.StopApplication();
            return;
        }
        Forwarded.Add(1);
        _ = e.AcknowledgeAsync(ct);
    }
}
