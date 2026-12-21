using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Core.Tests.Physics;

public class StrafeMathTests
{
    private const double GridStep = 0.005;

    private static readonly double[] Speeds = [0, 10, 30, 50, 79, 80, 81, 100, 200, 320, 450, 700, 900, 1500];
    private static readonly double[] Caps = [50, 80, 115.2];
    private static readonly double[] Accels = [0.5, 10, 12.5, 46.875, 62.5, 80, 100, 130, 200];

    /// <summary>
    /// Independent re-implementation of Source's AirAccelerate with a capped wish speed, used as
    /// ground truth for the closed-form edges.
    /// </summary>
    private static (double NewX, double NewY, double AddSpeed) ReferenceAirAccelerate(
        double vx, double vy, double wx, double wy, double cap, double accel)
    {
        var currentSpeed = (vx * wx) + (vy * wy);
        var addSpeed = cap - currentSpeed;
        if (addSpeed <= 0)
        {
            return (vx, vy, addSpeed);
        }

        var accelSpeed = Math.Min(accel, addSpeed);
        return (vx + (accelSpeed * wx), vy + (accelSpeed * wy), addSpeed);
    }

    private static (double Gain, double AddSpeed, double DeflectionDegrees) Reference(
        double speed, double thetaDegrees, double cap, double accel)
    {
        var radians = thetaDegrees * Math.PI / 180.0;
        var (x, y, add) = ReferenceAirAccelerate(speed, 0, Math.Cos(radians), Math.Sin(radians), cap, accel);
        return (Math.Sqrt((x * x) + (y * y)) - speed, add, Math.Atan2(y, x) * 180.0 / Math.PI);
    }

    [Fact]
    public void ClosedFormEdgesMatchBruteForceOverParameterGrid()
    {
        var failures = new List<string>();
        var steps = (int)Math.Round(180.0 / GridStep);

        foreach (var v in Speeds)
        {
            foreach (var c in Caps)
            {
                foreach (var a in Accels)
                {
                    var edges = StrafeMath.ComputeEdges(v, c, a);
                    var bestGain = double.NegativeInfinity;
                    var bestTheta = 0.0;
                    double? firstAdd = null;
                    double? firstLoss = null;

                    for (var i = 0; i <= steps; i++)
                    {
                        var theta = i * GridStep;
                        var (gain, add, _) = Reference(v, theta, c, a);
                        if (gain > bestGain + 1e-12)
                        {
                            bestGain = gain;
                            bestTheta = theta;
                        }

                        if (firstAdd is null && add > 0)
                        {
                            firstAdd = theta;
                        }

                        if (firstLoss is null && gain < -1e-9)
                        {
                            firstLoss = theta;
                        }
                    }

                    var label = $"v={v} C={c} A={a}";
                    var optimalGain = Reference(v, edges.OptimalDegrees, c, a).Gain;
                    if (optimalGain < bestGain - 1e-9)
                    {
                        failures.Add($"{label}: optimal gain {optimalGain} < brute force {bestGain}");
                    }

                    if (v > 0 && Math.Abs(bestTheta - edges.OptimalDegrees) > 2 * GridStep)
                    {
                        failures.Add($"{label}: optimal {edges.OptimalDegrees} vs brute force {bestTheta}");
                    }

                    if (firstAdd is null || Math.Abs(firstAdd.Value - edges.LockoutDegrees) > 2 * GridStep)
                    {
                        failures.Add($"{label}: lockout {edges.LockoutDegrees} vs brute force {firstAdd}");
                    }

                    if (edges.SpeedLossDegrees is null != firstLoss is null
                        || (firstLoss is { } loss && Math.Abs(loss - edges.SpeedLossDegrees!.Value) > 2 * GridStep))
                    {
                        failures.Add($"{label}: speed-loss {edges.SpeedLossDegrees} vs brute force {firstLoss}");
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void StepAndClassifyAgreeWithReferenceAwayFromEdges()
    {
        var failures = new List<string>();
        foreach (var v in Speeds)
        {
            foreach (var c in Caps)
            {
                foreach (var a in Accels)
                {
                    var edges = StrafeMath.ComputeEdges(v, c, a);
                    for (var theta = -180.0; theta <= 180.0; theta += 0.5)
                    {
                        var abs = Math.Abs(theta);
                        if (NearEdge(abs, edges))
                        {
                            continue;
                        }

                        var (gain, add, deflection) = Reference(v, abs, c, a);
                        var step = StrafeMath.Step(v, theta, c, a);
                        var expectedZone = add <= 0 ? StrafeZone.Lockout
                            : abs <= 90 ? StrafeZone.SweetSpot
                            : gain < 0 ? StrafeZone.SpeedLoss
                            : StrafeZone.OverStrafe;

                        var label = $"v={v} C={c} A={a} θ={theta}";
                        if (Math.Abs(step.SpeedGain - gain) > 1e-9)
                        {
                            failures.Add($"{label}: gain {step.SpeedGain} vs {gain}");
                        }

                        var wrappedSign = Math.Sign(Angles.Wrap180(theta));
                        if (Math.Abs(Math.Abs(step.HeadingDeflectionDegrees) - Math.Abs(deflection)) > 1e-9
                            || (step.HeadingDeflectionDegrees != 0 && Math.Sign(step.HeadingDeflectionDegrees) != wrappedSign))
                        {
                            failures.Add($"{label}: deflection {step.HeadingDeflectionDegrees} vs {deflection}");
                        }

                        if (step.Zone != expectedZone || StrafeMath.Classify(v, theta, c, a) != expectedZone)
                        {
                            failures.Add($"{label}: zone {step.Zone} vs {expectedZone}");
                        }
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures.Take(20)));
    }

    private static bool NearEdge(double abs, StrafeZoneEdges edges) =>
        Math.Abs(abs - edges.LockoutDegrees) < 0.01
        || Math.Abs(abs - 90) < 0.01
        || (edges.SpeedLossDegrees is { } loss && Math.Abs(abs - loss) < 0.01);

    [Theory]
    [InlineData(50, 80, 46.875, 0)]
    [InlineData(80, 80, 46.875, 0)]
    [InlineData(160, 80, 46.875, 60)]
    public void LockoutEdgeIsZeroAtOrBelowCap(double v, double c, double a, double expected) =>
        Assert.Equal(expected, StrafeMath.ComputeEdges(v, c, a).LockoutDegrees, 1e-9);

    [Theory]
    [InlineData(30, 80, 46.875, 0)]
    [InlineData(450, 80, 80, 90)]
    [InlineData(450, 80, 100, 90)]
    [InlineData(0, 80, 46.875, 0)]
    public void OptimalAngleClampsAtBothEnds(double v, double c, double a, double expected) =>
        Assert.Equal(expected, StrafeMath.OptimalAngleDegrees(v, c, a), 1e-9);

    [Fact]
    public void SpeedLossEdgeUsesCapWhenAccelExceedsTwiceCap()
    {
        var expected = 90 + (Math.Asin(50.0 / 200.0) * 180 / Math.PI);
        Assert.Equal(expected, StrafeMath.SpeedLossEdgeDegrees(200, 50, 150)!.Value, 1e-9);
    }

    [Theory]
    [InlineData(0, 80, 46.875)]
    [InlineData(20, 80, 46.875)]
    [InlineData(450, 80, 0)]
    public void SpeedLossEdgeIsNullWhenNoAngleLosesSpeed(double v, double c, double a) =>
        Assert.Null(StrafeMath.SpeedLossEdgeDegrees(v, c, a));

    [Fact]
    public void ZeroSpeedGainsFullBudgetInAnyDirection()
    {
        var step = StrafeMath.Step(0, 37, 80, 46.875);
        Assert.Equal(46.875, step.NewSpeed, 1e-9);
        Assert.Equal(StrafeZone.SweetSpot, step.Zone);
    }

    [Theory]
    [InlineData(-1, 80, 10)]
    [InlineData(double.NaN, 80, 10)]
    [InlineData(100, 0, 10)]
    [InlineData(100, 80, -1)]
    public void InvalidArgumentsThrow(double v, double c, double a) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => StrafeMath.Step(v, 45, c, a));

    /// <summary>
    /// Regression test for the sampling phase: after an optimal tick, the same wish direction sits
    /// exactly on the new lockout edge. Pairing the input with post-tick velocity would mark perfect
    /// strafing as lockout, so the angle must use the start-of-tick velocity.
    /// </summary>
    [Fact]
    public void OptimalInputLandsOnLockoutEdgeWhenMeasuredAgainstPostTickVelocity()
    {
        const double cap = 80, accel = 46.875, speed = 450;
        var thetaOptimal = StrafeMath.OptimalAngleDegrees(speed, cap, accel);
        Assert.Equal(85.78, thetaOptimal, 0.01);
        Assert.Equal(StrafeZone.SweetSpot, StrafeMath.Classify(speed, thetaOptimal, cap, accel));

        var wish = Vector2D.FromYaw(thetaOptimal);
        var after = StrafeMath.Accelerate(new Vector2D(speed, 0), wish, cap, accel);
        Assert.Equal(5.89, after.HeadingDegrees, 0.01);

        var thetaAfter = Angles.Difference(after.HeadingDegrees, thetaOptimal);
        Assert.Equal(79.89, thetaAfter, 0.01);
        Assert.Equal(StrafeMath.LockoutEdgeDegrees(after.Length, cap), thetaAfter, 1e-9);
        Assert.Equal(cap, after.Dot(wish), 1e-9);
    }
}
