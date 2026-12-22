using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Simulation;

namespace StrafeTrainer.Core.Tests.Simulation;

public class AirStrafeSimulatorTests
{
    private static IReadOnlyList<SimulatedTick> Run(
        HeroProfile profile, double speed, int ticks, Func<AirStrafeModel, Func<SimulationState, StrafeInput>> controller)
    {
        var simulator = new AirStrafeSimulator(profile, AirStrafeSimulator.InitialState(speed));
        return simulator.Run(ticks, controller(simulator.Model));
    }

    [Theory]
    [InlineData(450)]
    [InlineData(675)]
    [InlineData(900)]
    public void OptimalAngleGainsMaxSpeedEveryTickAndBeatsPerpendicular(double speed)
    {
        var optimal = Run(HeroProfiles.Default, speed, 64, m => StrafeControllers.HoldOptimal(m, MovementKeys.Left));
        var perpendicular = Run(HeroProfiles.Default, speed, 64, _ => StrafeControllers.HoldAngle(90, MovementKeys.Left));

        foreach (var tick in optimal)
        {
            Assert.Equal(StrafeZone.SweetSpot, tick.Zone);
            Assert.Equal(StrafeMath.MaxSpeedGain(tick.Before.Speed, tick.Cap, tick.AccelPerTick), tick.SpeedGain, 1e-9);
        }

        Assert.True(optimal[^1].After.Speed > perpendicular[^1].After.Speed + 1);
    }

    [Fact]
    public void LockoutGainsNothingAndOverStrafingLosesSpeed()
    {
        var lockout = Run(HeroProfiles.Default, 450, 64, _ => StrafeControllers.HoldAngle(70, MovementKeys.Right));
        var overStrafe = Run(HeroProfiles.Default, 450, 8, _ => StrafeControllers.HoldAngle(160, MovementKeys.Right));

        Assert.All(lockout, t => Assert.Equal(StrafeZone.Lockout, t.Zone));
        Assert.Equal(450, lockout[^1].After.Speed, 1e-9);
        Assert.All(overStrafe, t => Assert.Equal(StrafeZone.SpeedLoss, t.Zone));
        Assert.True(overStrafe[^1].After.Speed < 400);
    }

    [Theory]
    [InlineData(MovementKeys.Left, 1)]
    [InlineData(MovementKeys.Right, -1)]
    [InlineData(MovementKeys.Forward | MovementKeys.Left, 1)]
    [InlineData(MovementKeys.Forward | MovementKeys.Right, -1)]
    public void ControllerAngleSignFollowsStrafeSideAndHeadingTurnsThatWay(MovementKeys keys, int sign)
    {
        var ticks = Run(HeroProfiles.Default, 450, 1, _ => StrafeControllers.HoldAngle(85, keys));
        var tick = ticks[0];
        var expected = new AirStrafeModel(HeroProfiles.Default).Evaluate(450, sign * 85.0);

        Assert.Equal(sign * 85.0, tick.ThetaDegrees!.Value, 1e-9);
        Assert.Equal(expected.HeadingDeflectionDegrees, tick.After.Velocity.HeadingDegrees, 1e-9);
        Assert.Equal(sign, Math.Sign(tick.After.Velocity.HeadingDegrees));
    }

    [Fact]
    public void GravityFollowsHeroScale()
    {
        var ticks = Run(HeroProfiles.Celeste, 300, 64, _ => StrafeControllers.HoldAngle(90, MovementKeys.Left));
        Assert.Equal(-600, ticks[^1].After.VerticalVelocity, 1e-9);
        Assert.Equal(-300, ticks[^1].After.Position.Z, 1e-9);
    }

    [Fact]
    public void NoInputLeavesVelocityUnchanged()
    {
        var ticks = Run(HeroProfiles.Default, 450, 10, _ => _ => new StrafeInput(30, MovementKeys.Left | MovementKeys.Right));
        Assert.All(ticks, t => Assert.Null(t.ThetaDegrees));
        Assert.Equal(450, ticks[^1].After.Speed, 1e-9);
    }
}
