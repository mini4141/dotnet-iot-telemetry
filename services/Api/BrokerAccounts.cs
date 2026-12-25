using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using IotTelemetry.Shared;
using IotTelemetry.Shared.Data;
using Microsoft.EntityFrameworkCore;
using MQTTnet;

namespace IotTelemetry.Api;

/// <summary>
/// Keeps one broker account per device through the dynamic security plugin of Mosquitto.
/// The device table is the source of truth: after every (re)connect all accounts are written again,
/// so a broker that lost its state gets it back. Passwords are derived, never stored.
/// </summary>
public sealed class BrokerAccounts(
    IConfiguration config, IDbContextFactory<PlatformDb> dbs, ILogger<BrokerAccounts> log) : BackgroundService
{
    private const string Control = "$CONTROL/dynamic-security/v1";
    private readonly IMqttClient mqtt = new MqttClientFactory().CreateMqttClient();
    private readonly SemaphoreSlim oneRequest = new(1);
    private readonly byte[] deviceKey = Encoding.UTF8.GetBytes(config.Required("DEVICE_KEY"));
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource<JsonNode> response = new();

    public string Password(string deviceId) =>
        Base64Url.EncodeToString(HMACSHA256.HashData(deviceKey, Encoding.UTF8.GetBytes(deviceId)));

    public Task Provision(IEnumerable<Device> devices, CancellationToken ct) => SendWhenReady(devices.SelectMany(Account), ct);

    /// <summary>Disabling also closes the open connection of the device.</summary>
    public Task SetEnabled(Device device, CancellationToken ct) => SendWhenReady([Switch(device)], ct);

    /// <summary>Requests that arrive before the first complete write of all accounts wait for it.</summary>
    private async Task SendWhenReady(IEnumerable<JsonObject> commands, CancellationToken ct)
    {
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(45), ct);
        await Send(commands, ct);
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        mqtt.ApplicationMessageReceivedAsync += e =>
        {
            response.TrySetResult(JsonNode.Parse(e.ApplicationMessage.Payload.ToArray())!);
            return Task.CompletedTask;
        };
        var options = new MqttClientOptionsBuilder()
            .WithTcpServer(config.Required("MQTT_HOST"), 1883)
            .WithClientId("api").WithCredentials("admin", config.Required("MQTT_ADMIN_PASSWORD"))
            .Build();
        while (!ct.IsCancellationRequested)
        {
            if (!mqtt.IsConnected)
            {
                try
                {
                    await mqtt.ConnectAsync(options, ct);
                    await mqtt.SubscribeAsync($"{Control}/response", cancellationToken: ct);
                    await Send(BridgeAccount(), ct);
                    await using var db = await dbs.CreateDbContextAsync(ct);
                    var devices = await db.Devices.AsNoTracking().ToListAsync(ct);
                    await Send(devices.SelectMany(Account), ct);
                    ready.TrySetResult();
                    log.LogInformation("Broker accounts are up to date for {Count} devices", devices.Count);
                }
                catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    log.LogWarning("Broker accounts: {Reason}", e.Message);
                    if (mqtt.IsConnected) await mqtt.DisconnectAsync(cancellationToken: ct);
                }
            }
            await Task.Delay(1000, ct);
        }
    }

    private IEnumerable<JsonObject> Account(Device device)
    {
        yield return Role(device.Id, "publishClientSend", $"sites/{device.Site}/devices/{device.Id}/telemetry");
        yield return Client(device.Id, Password(device.Id));
        yield return Switch(device);
    }

    private IEnumerable<JsonObject> BridgeAccount() =>
        [Role("bridge", "subscribePattern", "sites/#"), Client("bridge", config.Required("MQTT_BRIDGE_PASSWORD"))];

    private static JsonObject Role(string name, string kind, string topic) => new()
    {
        ["command"] = "createRole",
        ["rolename"] = name,
        ["acls"] = new JsonArray(new JsonObject { ["acltype"] = kind, ["topic"] = topic, ["allow"] = true }),
    };

    private static JsonObject Client(string name, string password) => new()
    {
        ["command"] = "createClient",
        ["username"] = name,
        ["password"] = password,
        ["roles"] = new JsonArray(new JsonObject { ["rolename"] = name }),
    };

    private static JsonObject Switch(Device device) =>
        new() { ["command"] = device.Enabled ? "enableClient" : "disableClient", ["username"] = device.Id };

    private async Task Send(IEnumerable<JsonObject> commands, CancellationToken ct)
    {
        foreach (var chunk in commands.Chunk(150))
        {
            await oneRequest.WaitAsync(ct);
            try
            {
                response = new(TaskCreationOptions.RunContinuationsAsynchronously);
                var request = new JsonObject { ["commands"] = new JsonArray([.. chunk]) };
                await mqtt.PublishAsync(new MqttApplicationMessageBuilder().WithTopic(Control).WithPayload(request.ToJsonString()).Build(), ct);
                var answer = await response.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
                foreach (var item in answer["responses"]!.AsArray())
                {
                    var error = (string?)item!["error"];
                    if (error is not null && !error.EndsWith("already exists", StringComparison.Ordinal))
                        throw new InvalidOperationException($"{item["command"]}: {error}");
                }
            }
            finally { oneRequest.Release(); }
        }
    }
}
