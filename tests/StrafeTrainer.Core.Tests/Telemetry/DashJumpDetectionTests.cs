using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Telemetry;
using static StrafeTrainer.Core.Tests.Telemetry.SyntheticLaunches;

namespace StrafeTrainer.Core.Tests.Telemetry;

public sealed class DashJumpDetectionTests
{
    private const double Takeoff = 0.2025;
    private static readonly Launch DashJump = new(Takeoff, 413, 690);

    [Fact]
    public void DetectsADashJumpAndEndsItsBoostAfterTheObservedWindow()
    {
        var flight = Airborne(Frames(0.8, 635, DashJump));
        Assert.All(flight, m => Assert.Equal(LaunchKind.DashJump, m.Launch!.Value.Kind));
        var launch = flight[0].Launch!.Value;
        Assert.InRange(launch.LaunchSpeed!.Value, 410, 416);
        Assert.InRange(Takeoff, launch.EarliestTakeoff, launch.LatestTakeoff);
        Assert.InRange(launch.LatestTakeoff - launch.EarliestTakeoff, 0, 0.02);

        Assert.Equal(new[] { DashBoost.Active, DashBoost.Uncertain, DashBoost.None }, Phases(flight));
        Assert.All(flight.Where(m => m.DashBoost == DashBoost.Active),
            m => Assert.True(GradedStep(m) - Takeoff <= HeroProfiles.DashJumpBoostSeconds));
        Assert.All(flight.Where(m => GradedStep(m) - Takeoff >= HeroProfiles.DashJumpBoostMaxSeconds + 0.03),
            m => Assert.Equal(DashBoost.None, m.DashBoost));
    }

    [Theory]
    [InlineData(340, 290, 370)]
    [InlineData(635, 600, 690)]
    [InlineData(635, 420, 1500)]
    public void OrdinaryJumpsVentsAndFastLaunchesGetNoBoost(double run, double launchSpeed, double horizontal)
    {
        var flight = Airborne(Frames(0.8, run, new Launch(Takeoff, launchSpeed, horizontal)));
        Assert.NotEmpty(flight);
        Assert.All(flight, m =>
        {
            Assert.Equal(LaunchKind.Ordinary, m.Launch!.Value.Kind);
            Assert.Equal(DashBoost.None, m.DashBoost);
        });
        Assert.InRange(flight[0].Launch!.Value.LaunchSpeed!.Value, launchSpeed - 3, launchSpeed + 3);
    }

    [Theory]
    [InlineData(8000, 0.065)]
    [InlineData(8000, 0.070)]
    [InlineData(8000, 0.075)]
    [InlineData(7000, 0.080)]
    public void ASlowVentPushGetsNoBoost(double acceleration, double duration)
    {
        // A push longer than the classifier's window bends the arc while the climb so far still looks like
        // a dash-jump's, but the arc after the push is faster than that climb.
        var push = Enumerable.Range(1, (int)Math.Round(duration / 0.001))
            .Select(k => new Launch(Takeoff + (k - 1) * 0.001, acceleration * k * 0.001, 700)).ToArray();
        var flight = Airborne(Frames(0.9, 635, push));
        Assert.NotEmpty(flight);
        Assert.All(flight, m => Assert.Equal(DashBoost.None, m.DashBoost));
    }

    [Theory]
    [InlineData(285, 0.052)]
    [InlineData(303, 0.036)]
    public void AnOrdinaryJumpAndADoubleJumpGetNoBoost(double jump, double delay)
    {
        var flight = Airborne(Frames(0.9, 635, new Launch(Takeoff, jump, 690), new Launch(Takeoff + delay, 264, 690)));
        Assert.NotEmpty(flight);
        Assert.All(flight, m => Assert.Equal(DashBoost.None, m.DashBoost));
    }

    [Fact]
    public void ASecondLaunchInsideTheWindowLeavesTheBoostUncertain()
    {
        var second = Takeoff + 0.12;
        var all = Airborne(Frames(0.9, 635, DashJump, new Launch(second, 520, 690)));
        var dash = all[0].Launch!.Value;
        Assert.Contains(all, m => m.Time < second && m.DashBoost == DashBoost.Active);

        var after = all.Where(m => m.Time > second).ToArray();
        Assert.All(after, m => Assert.Equal(LaunchKind.Uncertain, m.Launch!.Value.Kind));
        Assert.Equal((dash.EarliestTakeoff, dash.LatestTakeoff),
            (after[0].Launch!.Value.EarliestTakeoff, after[0].Launch!.Value.LatestTakeoff));
        Assert.Equal(new[] { DashBoost.Uncertain, DashBoost.None }, Phases(after));
    }

    [Theory]
    [InlineData(0.09)]
    [InlineData(0.10)]
    [InlineData(0.12)]
    public void ADoubleJumpThatOnlyBendsTheArcStillEndsTheActiveBoost(double delay)
    {
        // A double jump resets vz to the ordinary 299 u/s, which here is within 45 u/s of the dash arc, too
        // little for an impulse. The classifier only loses the arc for a few readings.
        var second = Takeoff + delay;
        var all = Airborne(Frames(0.9, 635, DashJump, new Launch(second, 299, 690)));
        Assert.Contains(all, m => GradedStep(m) < second && m.DashBoost == DashBoost.Active);

        var after = all.Where(m => GradedStep(m) > second).ToArray();
        Assert.NotEmpty(after);
        Assert.DoesNotContain(after, m => m.DashBoost == DashBoost.Active);
        Assert.Equal(new[] { DashBoost.Uncertain, DashBoost.None }, Phases(after));
    }

    [Theory]
    [InlineData(413, 0.01, 299, 690)]
    [InlineData(413, 0.02, 299, 690)]
    [InlineData(413, 0.04, 299, 690)]
    [InlineData(413, 0.07, 299, 690)]
    // Slower double jumps soon after takeoff: the energy from the dash takeoff alone looks ordinary.
    [InlineData(413, 0.02, 280, 690)]
    [InlineData(413, 0.02, 264, 690)]
    [InlineData(413, 0.035, 264, 690)]
    // Turning the horizontal speed makes this one an impulse in a cluster of its own.
    [InlineData(413, 0.08, 299, 600)]
    // Bends that raise no impulse; the arc after them still extrapolates to a dash-jump.
    [InlineData(413, 0.088, 303, 690)]
    [InlineData(413, 0.092, 299, 740)]
    [InlineData(420, 0.09, 299, 690)]
    [InlineData(424, 0.09, 299, 690)]
    public void ADoubleJumpBeforeFlightIsConfirmedLeavesTheBoostUncertain(double dash, double delay, double doubleJump,
        double horizontal)
    {
        var flight = Airborne(Frames(0.9, 635, DashJump with { VerticalSpeed = dash },
            new Launch(Takeoff + delay, doubleJump, horizontal)));

        // Flight is confirmed about 0.1 s after takeoff, so the latest double jumps here come only a reading
        // before it; steps graded before the double jump still had the boost.
        var after = flight.Where(m => GradedStep(m) >= Takeoff + delay).ToArray();
        Assert.NotEmpty(after);
        Assert.All(after, m => Assert.Equal(LaunchKind.Uncertain, m.Launch!.Value.Kind));
        Assert.Equal(new[] { DashBoost.Uncertain, DashBoost.None }, Phases(after));
    }

    [Theory]
    [InlineData(401, 0.2013, 0.057, 690)]
    [InlineData(401, 0.2005, 0.052, 740)]
    [InlineData(413, 0.2013, 0.067, 690)]
    [InlineData(413, 0.2037, 0.064, 690)]
    public void ABendThatHidesTheDashTakeoffStillKeepsItsBoostWindow(double dash, double takeoff, double delay,
        double horizontal)
    {
        // A 264 u/s double jump between two readings raises no impulse, and the bent arc extrapolates to
        // just outside the dash's reading interval, so only the climb up to the bend shows the takeoff.
        var flight = Airborne(Frames(0.9, 635, new Launch(takeoff, dash, 690),
            new Launch(takeoff + delay, 264, horizontal)));
        Assert.NotEmpty(flight);
        Assert.All(flight, m => Assert.Equal(LaunchKind.Uncertain, m.Launch!.Value.Kind));
        Assert.All(flight.Where(m => GradedStep(m) - takeoff < HeroProfiles.DashJumpBoostMaxSeconds),
            m => Assert.Equal(DashBoost.Uncertain, m.DashBoost));
        Assert.Equal(new[] { DashBoost.Uncertain, DashBoost.None }, Phases(flight));
    }

    [Fact]
    public void ACaptureGapKeepsTheFlightOnlyWhileItsArcStillFits()
    {
        static bool Kept(SessionFrame f) => f.Time is < 0.31 or > 0.37;

        var intact = Airborne(Frames(0.9, 635, DashJump).Where(Kept));
        var dash = intact[0].Launch!.Value;
        Assert.Contains(intact, m => m.Time < 0.31);
        Assert.All(intact, m => Assert.Equal(dash, m.Launch));
        Assert.Contains(intact, m => m.Time > 0.37 && m.DashBoost == DashBoost.Active);

        // A launch hidden by the gap, here a vent, means the takeoff that set the current arc was not seen.
        var hidden = Airborne(Frames(0.9, 635, DashJump, new Launch(0.34, 520, 690)).Where(Kept));
        var after = hidden.Where(m => m.Time > 0.37).ToArray();
        Assert.All(after, m => Assert.Equal(LaunchKind.Uncertain, m.Launch!.Value.Kind));
        Assert.DoesNotContain(after, m => m.DashBoost == DashBoost.Active);
        Assert.Equal(DashBoost.None, after[^1].DashBoost);
    }

    [Theory]
    [InlineData(0.03, LaunchKind.Uncertain)]
    [InlineData(0.4, LaunchKind.Ordinary)]
    public void AnUnseenTakeoffIsUncertainOnlyWhileADashJumpCouldStillBeBoosted(double joined, LaunchKind kind)
    {
        var flight = Airborne(Frames(1.0, 635, DashJump).Where(f => f.Time >= Takeoff + joined));
        Assert.All(flight, m => Assert.Equal(kind, m.Launch!.Value.Kind));
        Assert.Null(flight[0].Launch!.Value.LaunchSpeed);
        Assert.DoesNotContain(flight, m => m.DashBoost == DashBoost.Active);
        Assert.Equal(DashBoost.None, flight[^1].DashBoost);
    }

    [Theory]
    [InlineData(LaunchKind.DashJump, 1.200, 0.005, DashBoost.Active)]
    [InlineData(LaunchKind.DashJump, 1.250, 0.005, DashBoost.Uncertain)]
    [InlineData(LaunchKind.DashJump, 1.310, 0.005, DashBoost.Uncertain)]
    [InlineData(LaunchKind.DashJump, 1.316, 0.005, DashBoost.None)]
    [InlineData(LaunchKind.DashJump, 1.005, 0, DashBoost.Uncertain)]
    [InlineData(LaunchKind.Uncertain, 1.200, 0.005, DashBoost.Uncertain)]
    [InlineData(LaunchKind.Ordinary, 1.200, 0.005, DashBoost.None)]
    public void BoostNeedsTheWholeTakeoffIntervalInsideOrPastTheWindow(LaunchKind kind, double time, double error,
        DashBoost expected) =>
        Assert.Equal(expected, new FlightLaunch(kind, 1.0, 1.01, 413, 690).BoostAt(time, error));

    private static MotionEstimate[] Airborne(IEnumerable<SessionFrame> frames)
    {
        var estimator = new MotionEstimator(HeroProfiles.Violet);
        return frames.Select(estimator.Update).Where(m => m.Launch is not null).ToArray();
    }

    /// <summary>Practice estimates grade the step 25 ms before the reading.</summary>
    private static double GradedStep(MotionEstimate estimate) => estimate.Time - 0.025;

    /// <summary>Boost states in order with consecutive repeats removed.</summary>
    private static DashBoost[] Phases(IEnumerable<MotionEstimate> estimates) =>
        estimates.Select(m => m.DashBoost).Aggregate(new List<DashBoost>(), (list, boost) =>
        {
            if (list.Count == 0 || list[^1] != boost)
            {
                list.Add(boost);
            }

            return list;
        }).ToArray();
}
