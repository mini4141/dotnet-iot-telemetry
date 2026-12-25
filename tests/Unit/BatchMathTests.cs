using IotTelemetry.Processor;
using IotTelemetry.Shared;

namespace IotTelemetry.Tests.Unit;

public class BatchMathTests
{
    private static readonly DateTime Noon = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
    private static Reading Read(string device, long seq, double value, int minute = 0) => new(device, "hamburg", seq, Noon.AddMinutes(minute), value);

    [Fact]
    public void Readings_up_to_the_watermark_and_repeats_are_dropped()
    {
        Reading[] batch = [Read("a", 4, 1), Read("a", 5, 1), Read("a", 6, 1), Read("a", 6, 1), Read("b", 1, 1)];

        var fresh = BatchMath.OnlyNew(batch, new Dictionary<string, long> { ["a"] = 5 });

        Assert.Equal([("a", 6L), ("b", 1L)], fresh.Select(r => (r.DeviceId, r.Seq)));
    }

    [Fact]
    public void Rollups_are_split_by_device_and_hour()
    {
        var rollups = BatchMath.Rollups([Read("a", 1, 10, 58), Read("a", 2, 20, 59), Read("a", 3, 99, 60), Read("b", 1, 5)]);

        Assert.Equal(3, rollups.Count);
        Assert.Contains(new Rollup("a", Noon, 10, 20, 15, 2), rollups);
        Assert.Contains(new Rollup("a", Noon.AddHours(1), 99, 99, 99, 1), rollups);
    }

    [Fact]
    public void Only_the_first_reading_above_the_limit_is_a_breach()
    {
        var limits = new Dictionary<string, double> { ["a"] = 85, ["b"] = 85 };

        var breaches = BatchMath.Breaches([Read("a", 1, 85), Read("a", 2, 91), Read("a", 3, 95), Read("b", 1, 20)], limits);

        var (reading, limit) = Assert.Single(breaches);
        Assert.Equal((91d, 85d), (reading.Value, limit));
    }
}
