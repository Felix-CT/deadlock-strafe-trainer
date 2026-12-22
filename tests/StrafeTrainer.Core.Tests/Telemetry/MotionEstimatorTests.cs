using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Simulation;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Tests.Telemetry;

public sealed class MotionEstimatorTests
{
    [Theory]
    [InlineData(VelocityReadout.Scalar, MovementKeys.Left)]
    [InlineData(VelocityReadout.Vector, MovementKeys.Right)]
    public void TickBoundaryUsesVelocityBeforeTheCommand(VelocityReadout readout, MovementKeys keys)
    {
        var profile = HeroProfiles.Default;
        var sim = new AirStrafeSimulator(profile, AirStrafeSimulator.InitialState(370));
        var ticks = sim.Run(32, StrafeControllers.HoldOptimal(sim.Model, keys));
        var frames = SyntheticTelemetry.Generate(ticks, new()
        {
            FrameRate = profile.TickRate,
            Velocity = readout,
            DecimalPlaces = null,
        });
        var estimator = new MotionEstimator(profile, yawLeadSeconds: 0);
        for (var i = 0; i < frames.Count; i++)
        {
            var sample = frames[i].Reading;
            var motion = estimator.Update(i + 1, sample, new InputSample(sample.Timestamp, keys, false), 1);
            if (i < 8)
            {
                continue;
            }

            var tick = ticks[i - 1];
            Assert.Equal(MovementState.Airborne, motion.State);
            Assert.Equal(tick.Before.Velocity.HeadingDegrees, motion.PreStepVelocity!.Value.HeadingDegrees, 7);
            Assert.Equal(tick.ThetaDegrees!.Value, motion.ThetaDegrees!.Value, 7);
            Assert.True(Math.Abs(motion.ThetaDegrees.Value) > sim.Model.EdgesAt(tick.After.Speed).LockoutDegrees);
        }
    }

    [Theory]
    [InlineData(VelocityReadout.Scalar, 120, 0.025)]
    [InlineData(VelocityReadout.Scalar, 240, 0)]
    [InlineData(VelocityReadout.Vector, 120, 0.010)]
    public void RecoversKnownAngleWithJitterRoundingYawLeadAndWrap(VelocityReadout readout, int fps, double lead)
    {
        var profile = HeroProfiles.Default;
        var sim = new AirStrafeSimulator(profile, AirStrafeSimulator.InitialState(500, 158));
        var angle = sim.Model.EdgesAt(500).SpeedLossDegrees!.Value;
        var ticks = sim.Run(48, StrafeControllers.HoldAngle(angle, MovementKeys.Left));
        var frames = SyntheticTelemetry.Generate(ticks, new()
        {
            FrameRate = fps,
            Velocity = readout,
            FrameJitterSeconds = 0.0015,
            YawLeadSeconds = lead,
            LatencySeconds = 0.035,
        });
        var estimator = new MotionEstimator(profile, lead);
        var errors = new List<double>();
        for (var i = 0; i < frames.Count; i++)
        {
            var sample = frames[i].Reading;
            var motion = estimator.Update(i + 1, sample, new InputSample(sample.Timestamp, MovementKeys.Left, false), 1);
            if (frames[i].StateTime is > 0.12 and < 0.70 && motion.ThetaDegrees is { } theta)
            {
                errors.Add(theta - frames[i].TrueTick.ThetaDegrees!.Value);
            }
        }

        Assert.True(errors.Count >= 0.5 * fps);
        Assert.InRange(Math.Abs(errors.Average()), 0, 1);
        Assert.InRange(Math.Sqrt(errors.Average(e => e * e)), 0, 1);
    }

    [Fact]
    public void ScalarPracticePhaseRecoversAnOptimalTurnWithoutFutureReadings()
    {
        var profile = HeroProfiles.Default;
        var sim = new AirStrafeSimulator(profile, AirStrafeSimulator.InitialState(320));
        var ticks = sim.Run(24, StrafeControllers.HoldOptimal(sim.Model, MovementKeys.Right));
        var data = SyntheticTelemetry.Generate(ticks, new()
        {
            FrameRate = 128,
            Velocity = VelocityReadout.Scalar,
            YawLeadSeconds = profile.TickInterval / 2 - 0.025,
        });
        var estimator = new MotionEstimator(profile);
        for (var i = 0; i < data.Count; i++)
        {
            var sample = data[i].Reading;
            var motion = estimator.Update(i + 1, sample, new InputSample(sample.Timestamp, MovementKeys.Right, false), 1);
            if (sample.Timestamp > 0.12)
            {
                var optimal = sim.Model.EdgesAt(motion.PreStepVelocity!.Value.Length).OptimalDegrees;
                Assert.InRange(Math.Abs(motion.ThetaDegrees!.Value + optimal), 0, 0.25);
                Assert.InRange(motion.AngleErrorDegrees, 0.45, 1);
                Assert.True(motion.YawRateDegrees < 0);
            }
        }
    }

    [Fact]
    public void UsesTheOldestReadingAtTheExactFlightWindowBoundary()
    {
        var estimator = new MotionEstimator(HeroProfiles.Default);
        MotionEstimate result = default;
        for (var i = 0; i <= 18; i++)
        {
            var time = (12 + 5 * i) / 1000.0;
            result = estimator.Update(Reading(i) with { Time = time, InputTime = time });
        }

        Assert.Equal(MovementState.Airborne, result.State);
        Assert.Equal(340, result.PreStepVelocity!.Value.Length, 1);
    }

    [Fact]
    public void SeparatesFlatTravelFromFlightAndResumesOnceASecondLaunchIsBallistic()
    {
        var estimator = new MotionEstimator(HeroProfiles.Default);
        MotionEstimate result = default;
        for (var i = 0; i <= 40; i++)
        {
            var frame = Reading(i);
            result = estimator.Update(frame with { Z = 0, Speed = 340 });
        }

        Assert.Equal(MovementState.GroundedOrSliding, result.State);
        estimator.Reset();
        for (var i = 0; i <= 40; i++)
        {
            result = estimator.Update(Reading(i));
        }

        Assert.Equal(MovementState.Airborne, result.State);
        Assert.Equal(340, result.PreStepVelocity!.Value.Length, 1);
        var second = Reading(41) with { Z = Reading(40).Z + 2.5, Speed = 605 };
        result = estimator.Update(second);
        Assert.Equal(MovementState.Impulse, result.State);
        Assert.Null(result.ThetaDegrees);

        // The new arc still rises at 500 u/s; it is graded once a fresh window shows plain gravity.
        double? resumed = null;
        for (var i = 42; i < 120; i++)
        {
            var frame = Reading(i);
            var t = frame.Time - second.Time;
            result = estimator.Update(frame with
            {
                Z = second.Z + 500 * t - 400 * t * t,
                Speed = Math.Sqrt(340 * 340 + Math.Pow(500 - 800 * t, 2)),
            });
            resumed ??= result.ThetaDegrees is null ? null : t;
        }

        Assert.Equal(MovementState.Airborne, result.State);
        Assert.Equal(340, result.PreStepVelocity!.Value.Length, 1);
        Assert.InRange(resumed!.Value, MovementStateClassifier.WindowSeconds, 0.15);
    }

    [Fact]
    public void BridgesSkippedUnreliableAndRepeatedCapturesWithinTheGapLimit()
    {
        foreach (var next in new[]
        {
            Reading(41) with { Sequence = 45 },
            Reading(41) with { Confidence = 0.55 },
            Reading(41) with { Speed = double.NaN },
            Reading(40) with { Sequence = 42, Time = 0.205, InputTime = 0.205 },
            Reading(40) with { Sequence = 42, Time = 0.205, InputTime = 0.205, Yaw = -9, Speed = 339 },
        })
        {
            var estimator = new MotionEstimator(HeroProfiles.Default);
            for (var i = 0; i <= 40; i++)
            {
                estimator.Update(Reading(i));
            }

            var bridged = estimator.Update(next);
            Assert.Equal(MovementState.Airborne, bridged.State);
            Assert.NotNull(bridged.ThetaDegrees);
            Assert.NotNull(estimator.Update(Reading(42) with { Sequence = 50 }).ThetaDegrees);
        }
    }

    [Fact]
    public void NeverCarriesAnglesAcrossBadTimingMissingCapturesOrInputChanges()
    {
        foreach (var next in new[]
        {
            Reading(41) with { Time = 0.2 },
            Reading(41) with { Time = 0.3, InputTime = 0.3 },
            Reading(41) with { Time = 0.26, InputTime = 0.26, Confidence = 0.55 },
            Reading(41) with { InputTime = 0.18 },
            Reading(41) with { InputTime = 0.22 },
            Reading(41) with { InputUncertain = true },
            Reading(41) with { Keys = MovementKeys.Right },
            Reading(40) with { Sequence = 42, Time = 0.205, InputTime = 0.205, Keys = MovementKeys.Right },
            Reading(40) with { Sequence = 42, Time = 0.205, InputTime = 0.205, InputUncertain = true },
        })
        {
            var estimator = new MotionEstimator(HeroProfiles.Default);
            MotionEstimate last = default;
            for (var i = 0; i <= 40; i++)
            {
                last = estimator.Update(Reading(i));
            }

            Assert.NotNull(last.ThetaDegrees);
            Assert.Null(estimator.Update(next).ThetaDegrees);
        }
    }

    private static SessionFrame Reading(int i)
    {
        var t = i * 0.005;
        return new SessionFrame(i + 1, t, t * 340, 0, 100 - 400 * t * t, -10, Math.Sqrt(340 * 340 + 800 * 800 * t * t),
            1500, 0.95, MovementKeys.Left, t);
    }
}
