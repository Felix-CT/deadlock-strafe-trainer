using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Tests.Telemetry;

public sealed class StrafeAssessorTests
{
    [Theory]
    [InlineData(70, StrafeZone.Lockout, StrafeFeedback.TurnFaster)]
    [InlineData(79.49, StrafeZone.SweetSpot, StrafeFeedback.Maintain)]
    [InlineData(98, StrafeZone.SpeedLoss, StrafeFeedback.TurnSlower)]
    public void WaitsForFiftyMillisecondsOfConfidenceOnEitherSide(double angle, StrafeZone zone, StrafeFeedback cue)
    {
        foreach (var sign in new[] { 1, -1 })
        {
            var assessor = new StrafeAssessor(HeroProfiles.Default);
            var motion = Turn(sign * angle);
            Assert.Equal(StrafeFeedback.Settling, assessor.Update(motion).Feedback);
            Assert.Null(assessor.Update(motion with { Time = 0.049 }).Zone);
            var result = assessor.Update(motion with { Time = 0.050 });
            Assert.Equal(zone, result.Zone);
            Assert.Equal(cue, result.Feedback);
            Assert.Equal(zone == StrafeZone.SweetSpot ? 1 : 0, result.Efficiency!.Value, 0.001);
        }
    }

    [Fact]
    public void ExactDwellUsesCaptureTimeEvenWithANonzeroClockOrigin()
    {
        var assessor = new StrafeAssessor(HeroProfiles.Default);
        foreach (var start in new[] { 1.0, 101.0 })
        {
            Assert.Null(assessor.Update(Turn(83) with { Time = start }).Zone);
            Assert.Equal(StrafeZone.SweetSpot, assessor.Update(Turn(83) with { Time = start + 0.050 }).Zone);
        }
    }

    [Fact]
    public void DistinguishesSmallOverTurnFromLossWhenTheWindowCanBeResolved()
    {
        var assessor = new StrafeAssessor(HeroProfiles.Default);
        var motion = Turn(90.8) with { PreStepVelocity = new Vector2D(210, 0) };
        assessor.Update(motion);
        var result = assessor.Update(motion with { Time = 0.050 });
        Assert.Equal(StrafeZone.OverStrafe, result.Zone);
        Assert.Equal(StrafeFeedback.TurnSlower, result.Feedback);
        Assert.True(result.Efficiency is > 0 and < 1);
        Assert.Null(assessor.Update(motion with { Time = 0.060, ThetaDegrees = 91.7 }).Zone);
    }

    [Fact]
    public void GradesEverySpeedAboveTheCapAndMarksExtrapolatedSpeeds()
    {
        var model = new AirStrafeModel(HeroProfiles.Default);
        // The whole speed interval must lie inside 200–430 u/s; SpeedError is 0.5 here.
        foreach (var (speed, estimated) in new[] { (200.0, true), (200.5, false), (429.5, false), (429.9, true), (650.0, true) })
        {
            var assessor = new StrafeAssessor(HeroProfiles.Default);
            var middle = (model.EdgesAt(speed).LockoutDegrees + StrafeZoneEdges.PerpendicularDegrees) / 2;
            var turn = Turn(middle) with { PreStepVelocity = new Vector2D(speed, 0) };
            var settling = assessor.Update(turn);
            Assert.Equal(StrafeFeedback.Settling, settling.Feedback);
            Assert.Equal(estimated, settling.Estimated);
            var result = assessor.Update(turn with { Time = 0.050 });
            Assert.Equal(StrafeZone.SweetSpot, result.Zone);
            Assert.Equal(estimated, result.Estimated);
        }
    }

    [Theory]
    [InlineData(700)]
    [InlineData(900)]
    [InlineData(1500)]
    public void FastOptimumIsGradableButAnUncertainLockoutEdgeIsNot(double speed)
    {
        var assessor = new StrafeAssessor(HeroProfiles.Default);
        var edges = new AirStrafeModel(HeroProfiles.Default).EdgesAt(speed);
        var turn = Turn(edges.OptimalDegrees) with { PreStepVelocity = new Vector2D(speed, 0) };
        Assert.Equal(StrafeFeedback.Settling, assessor.Update(turn).Feedback);
        var result = assessor.Update(turn with { Time = 0.050 });
        Assert.Equal(StrafeFeedback.Maintain, result.Feedback);
        Assert.True(result.Estimated);
        Assert.Equal(1, result.Efficiency!.Value, 1e-9);
        var overlap = turn with { Time = 0.060, ThetaDegrees = edges.LockoutDegrees + 0.05 };
        Assert.Equal(StrafeFeedback.UncertainAngle, assessor.Update(overlap).Feedback);
    }

    [Fact]
    public void SpeedConfidenceNeedsTheFullIntervalAndAnActualLockout()
    {
        var assessor = new StrafeAssessor(HeroProfiles.Default);
        var turn = Turn(82);
        Assert.Equal(StrafeFeedback.UncertainAngle, assessor.Update(turn with { SpeedError = double.NaN }).Feedback);
        Assert.Equal(StrafeFeedback.UncertainAngle, assessor.Update(turn with { SpeedError = -1 }).Feedback);

        var slow = turn with { PreStepVelocity = new Vector2D(80, 0) };
        Assert.Equal(StrafeFeedback.NoLockout, assessor.Update(slow).Feedback);
        Assert.Equal(StrafeFeedback.NoHeading, assessor.Update(slow with { PreStepVelocity = null }).Feedback);
        Confirm(assessor);
        Assert.Null(assessor.Update(turn with { Time = 0.110 }).Zone);
    }

    [Fact]
    public void CannotScoreAgainstAZeroAccelerationBudget()
    {
        var assessor = new StrafeAssessor(HeroProfiles.Default with { AirAcceleration = 0 });
        assessor.Update(Turn(83));
        var result = assessor.Update(Turn(83) with { Time = 0.050 });
        Assert.Null(result.Zone);
        Assert.Null(result.Efficiency);
    }

    [Fact]
    public void HysteresisCannotKeepACueWhenEitherSpeedOrAngleCrossesAnEdge()
    {
        var assessor = new StrafeAssessor(HeroProfiles.Default);
        var near = Turn(89.6);
        Assert.Equal(StrafeFeedback.UncertainAngle, assessor.Update(near).Feedback);
        Confirm(assessor);
        Assert.Equal(StrafeZone.SweetSpot, assessor.Update(near with { Time = 0.060 }).Zone);
        var overlap = assessor.Update(near with { Time = 0.070, AngleErrorDegrees = 0.5 });
        Assert.Equal(StrafeFeedback.UncertainAngle, overlap.Feedback);
        Assert.Null(overlap.Zone);
        Assert.Null(overlap.Efficiency);

        Confirm(assessor);
        var uncertainSpeed = assessor.Update(Turn(78) with { Time = 0.060, SpeedError = 20 });
        Assert.Equal(StrafeFeedback.UncertainAngle, uncertainSpeed.Feedback);
    }

    [Fact]
    public void MotionAndInputInterruptionsCancelBothCueAndPendingDwell()
    {
        foreach (var interrupted in new[]
        {
            Turn(-83),
            Turn(83) with { InputUncertain = true },
            Turn(83) with { YawRateDegrees = -80 },
            Turn(83) with { YawRateDegrees = 0 },
            Turn(83) with { YawRateDegrees = double.NaN },
            Turn(83) with { ThetaDegrees = null },
            Turn(83) with { ThetaDegrees = -83 },
            Turn(83) with { AngleErrorDegrees = 2.1 },
            Turn(83) with { Keys = MovementKeys.None },
            Turn(83) with { Keys = MovementKeys.Left | MovementKeys.Forward },
            Turn(83) with { State = MovementState.GroundedOrSliding },
            Turn(83) with { State = MovementState.Impulse },
            Turn(83) with { State = MovementState.NoData },
            Turn(83) with { SpeedError = double.PositiveInfinity },
            Turn(83) with { PreStepVelocity = new Vector2D(80, 0) },
        })
        {
            var assessor = new StrafeAssessor(HeroProfiles.Default);
            Confirm(assessor);
            Assert.Null(assessor.Update(interrupted with { Time = 0.060 }).Zone);
            Assert.Equal(StrafeFeedback.Settling, assessor.Update(Turn(83) with { Time = 0.070 }).Feedback);
        }
    }

    [Fact]
    public void ReviewIsCausalBridgesARejectedCaptureButNotAStall()
    {
        var frames = Enumerable.Range(0, 60).Select(i =>
        {
            var t = i * 0.005;
            var position = new Vector3D(340 * t, 0, 100 - 400 * t * t);
            return new SessionFrame(i + 1, t, position.X, position.Y, position.Z, -36 + 60 * t,
                Math.Sqrt(340 * 340 + 800 * 800 * t * t), 900, 0.92, MovementKeys.Left, t);
        }).ToArray();
        var review = StrafeAssessor.Review(frames, HeroProfiles.Default);
        Assert.Equal(frames.Length, review.Length);
        Assert.Equal(StrafeFeedback.TurnFaster, review[35].Feedback);
        Assert.Equal(review[..36], StrafeAssessor.Review(frames[..36], HeroProfiles.Default));

        // One unread frame is bridged by time; 55 ms without a reading restarts flight detection.
        var afterGap = StrafeAssessor.Review(frames.Where(f => f.Sequence != 37).ToArray(), HeroProfiles.Default);
        Assert.Equal(review[37..].Select(r => r.Feedback), afterGap[36..].Select(r => r.Feedback));
        var afterStall = StrafeAssessor.Review(frames.Where(f => f.Sequence is < 37 or > 47).ToArray(), HeroProfiles.Default);
        Assert.All(afterStall[36..], row => Assert.Null(row.Zone));
    }

    [Fact]
    public void DashBoostGradesWithTheBoostedModelAndAnUncertainBoostNeedsBothModelsToAgree()
    {
        const double speed = 690;
        var plain = new AirStrafeModel(HeroProfiles.Default).EdgesAt(speed);
        var boosted = new StrafeAssessor(HeroProfiles.Default).ModelFor(DashBoost.Active).EdgesAt(speed);
        Assert.True(plain.LockoutDegrees - boosted.LockoutDegrees > 1.5);

        // A higher cap moves lockout to smaller angles, so this turn only clears it with the boost.
        var between = Turn((plain.LockoutDegrees + boosted.LockoutDegrees) / 2) with { PreStepVelocity = new Vector2D(speed, 0) };
        Assert.Equal(StrafeZone.Lockout, Grade(between, DashBoost.None).Zone);
        Assert.Equal(StrafeZone.SweetSpot, Grade(between, DashBoost.Active).Zone);
        var disputed = Grade(between, DashBoost.Uncertain);
        Assert.Equal(StrafeFeedback.DashBoostUncertain, disputed.Feedback);
        Assert.Null(disputed.Zone);

        var shared = Turn((plain.LockoutDegrees + StrafeZoneEdges.PerpendicularDegrees) / 2)
            with { PreStepVelocity = new Vector2D(speed, 0) };
        var unboosted = Grade(shared, DashBoost.None).Efficiency!.Value;
        var dash = Grade(shared, DashBoost.Active).Efficiency!.Value;
        var either = Grade(shared, DashBoost.Uncertain);
        Assert.Equal(StrafeZone.SweetSpot, either.Zone);
        Assert.NotEqual(unboosted, dash, 3);
        Assert.Equal(Math.Min(unboosted, dash), either.Efficiency!.Value, 9);

        // Between the two caps only the unboosted model has a lockout to grade against.
        var cap = HeroProfiles.Default.CapAt(100);
        var slow = Turn(85) with { PreStepVelocity = new Vector2D(cap * 1.15, 0), SpeedError = 0.1 };
        Assert.Equal(StrafeFeedback.NoLockout, new StrafeAssessor(HeroProfiles.Default).Update(slow with { DashBoost = DashBoost.Active }).Feedback);
        Assert.Equal(StrafeFeedback.DashBoostUncertain,
            new StrafeAssessor(HeroProfiles.Default).Update(slow with { DashBoost = DashBoost.Uncertain }).Feedback);
    }

    private static StrafeAssessment Grade(MotionEstimate motion, DashBoost boost)
    {
        var assessor = new StrafeAssessor(HeroProfiles.Default);
        assessor.Update(motion with { DashBoost = boost });
        return assessor.Update(motion with { DashBoost = boost, Time = 0.050 });
    }

    private static MotionEstimate Turn(double angle) =>
        new(0, MovementState.Airborne, angle > 0 ? MovementKeys.Left : MovementKeys.Right,
            false, new Vector2D(370, 0), angle, 0.1, 0.5, Math.Sign(angle) * 90);

    private static void Confirm(StrafeAssessor assessor)
    {
        assessor.Update(Turn(83));
        assessor.Update(Turn(83) with { Time = 0.025 });
        Assert.Equal(StrafeZone.SweetSpot, assessor.Update(Turn(83) with { Time = 0.050 }).Zone);
    }
}
