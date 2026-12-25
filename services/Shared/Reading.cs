using System.Text.Json;

namespace IotTelemetry.Shared;

/// <summary>What a device sends. The sequence number only ever grows for one device.</summary>
public sealed record DevicePayload(long Seq, DateTime Ts, double Value);

/// <summary>A reading as it travels on the stream. The message key is the device id.</summary>
public sealed record Reading(string DeviceId, string Site, long Seq, DateTime Ts, double Value)
{
    public byte[] ToJson() => JsonSerializer.SerializeToUtf8Bytes(this, JsonSerializerOptions.Web);

    public static Reading? FromJson(ReadOnlySpan<byte> json)
    {
        try { return JsonSerializer.Deserialize<Reading>(json, JsonSerializerOptions.Web); }
        catch (JsonException) { return null; }
    }
}

public sealed record AlertRaised(long Id, string DeviceId, string Site, double Value, double Limit, DateTime RaisedAt);
