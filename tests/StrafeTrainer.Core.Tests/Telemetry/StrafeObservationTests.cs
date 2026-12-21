using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Tests.Telemetry;

public sealed class StrafeObservationTests
{
    [Theory]
    [InlineData(MovementKeys.Left, 1)]
    [InlineData(MovementKeys.Right, -1)]
    public void MeasuresCircularFlightAcrossYawWrap(MovementKeys keys, int side)
    {
        var frames = Flight(keys, side);
        var result = Assert.Single(StrafeObservation.Measure(frames), x => x.Time == 10);
        Assert.Equal(300, result.Speed, 6);
        Assert.Equal(0, result.Projection, 6);
        Assert.Equal(Angles.ToDegrees(2), result.HeadingRate, 6);
        Assert.Equal(result.YawRate, result.HeadingRate, 6);
        Assert.Equal(600, result.Acceleration, 6);
        Assert.Equal(0, result.SpeedRate, 6);
    }

    [Fact]
    public void RejectsGroundAndBrokenFlightWindows()
    {
        var frames = Flight(MovementKeys.Left, 1);
        Assert.Empty(StrafeObservation.Measure(frames.Select(f => f with { Z = 0 }).ToArray()));
        var center = frames[20];
        foreach (var invalid in new[]
        {
            center with { Keys = MovementKeys.Right },
            center with { InputUncertain = true },
            center with { Speed = 700 },
            center with { Confidence = 0.6 },
        })
        {
            frames[20] = invalid;
            Assert.Empty(StrafeObservation.Measure(frames));
        }

        Assert.Empty(StrafeObservation.Measure(frames.Where((_, i) => i != 20).ToArray()));
    }

    private static SessionFrame[] Flight(MovementKeys keys, int side) =>
        Enumerable.Range(-20, 41).Select(i =>
        {
            var t = i * 0.005;
            var angle = 2 * t;
            return new SessionFrame(i + 21, 10 + t, -150 * Math.Sin(angle), side * 150 * (Math.Cos(angle) - 1),
                100 - 400 * t * t, Angles.Wrap180(180 + side * Angles.ToDegrees(angle)),
                Math.Sqrt(300 * 300 + 800 * 800 * t * t), 900, 0.9, keys, 10 + t);
        }).ToArray();
}
