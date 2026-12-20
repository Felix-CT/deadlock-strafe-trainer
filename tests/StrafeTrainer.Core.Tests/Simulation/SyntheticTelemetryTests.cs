using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Simulation;

namespace StrafeTrainer.Core.Tests.Simulation;

public class SyntheticTelemetryTests
{
    private static IReadOnlyList<SimulatedTick> StrafeTicks()
    {
        var simulator = new AirStrafeSimulator(HeroProfiles.Default, AirStrafeSimulator.InitialState(450, 30, 100));
        var model = simulator.Model;
        return simulator.Run(64, StrafeControllers.Alternate(
            16,
            StrafeControllers.HoldOptimal(model, MovementKeys.Left),
            StrafeControllers.HoldOptimal(model, MovementKeys.Right)));
    }

    [Fact]
    public void ReadingsAreRoundedAndInTimestampOrderWithJitter()
    {
        var options = new SyntheticTelemetryOptions { FrameJitterSeconds = 0.003, Seed = 7 };
        var samples = SyntheticTelemetry.Generate(StrafeTicks(), options);

        Assert.InRange(samples.Count, 120, 121);
        for (var i = 1; i < samples.Count; i++)
        {
            Assert.True(samples[i].Reading.Timestamp > samples[i - 1].Reading.Timestamp);
        }

        Assert.All(samples, s =>
        {
            Assert.Equal(Math.Round(s.Reading.Position.X, 2), s.Reading.Position.X);
            Assert.Equal(Math.Round(s.Reading.ViewYawDegrees, 2), s.Reading.ViewYawDegrees);
            Assert.Equal(Math.Round(s.Reading.Velocity!.Value.Y, 2), s.Reading.Velocity.Value.Y);
        });

        Assert.Equal(samples, SyntheticTelemetry.Generate(StrafeTicks(), options));
    }

    [Fact]
    public void ScalarReadoutReportsOnly3DSpeed()
    {
        var samples = SyntheticTelemetry.Generate(StrafeTicks(), new() { Velocity = VelocityReadout.Scalar, DecimalPlaces = null });

        Assert.All(samples, s =>
        {
            Assert.Null(s.Reading.Velocity);
            Assert.True(s.Reading.Speed >= 450);
        });
    }

    [Fact]
    public void LatencyDelaysTheDisplayedState()
    {
        var samples = SyntheticTelemetry.Generate(StrafeTicks(), new() { LatencySeconds = 0.05 });
        Assert.All(samples, s => Assert.Equal(s.Reading.Timestamp - 0.05, s.StateTime, 1e-9));
    }

    [Fact]
    public void CameraOffsetMovesReportedPositionAwayFromHero()
    {
        var ticks = StrafeTicks();
        var exact = SyntheticTelemetry.Generate(ticks, new() { DecimalPlaces = null });
        var camera = SyntheticTelemetry.Generate(ticks, new() { DecimalPlaces = null, Camera = new CameraOffset(-135, -34, 0) });

        var expected = Math.Sqrt((135 * 135) + (34 * 34));
        for (var i = 0; i < exact.Count; i++)
        {
            var offset = (camera[i].Reading.Position - exact[i].Reading.Position).Horizontal;
            Assert.Equal(expected, offset.Length, 1e-6);
        }
    }

    [Fact]
    public void JitterOfHalfAFrameOrMoreIsRejected() =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SyntheticTelemetry.Generate(StrafeTicks(), new() { FrameRate = 100, FrameJitterSeconds = 0.005 }));
}
