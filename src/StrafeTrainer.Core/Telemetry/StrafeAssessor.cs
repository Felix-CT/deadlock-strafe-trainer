using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>Grades sustained turns above the air-control cap without smoothing across movement or input changes.</summary>
public sealed class StrafeAssessor
{
    /// <summary>Lower bound of the original Violet control range, in horizontal u/s.</summary>
    public const double CalibratedMinSpeed = 200;

    /// <summary>Upper bound of the original Violet control range, in horizontal u/s.</summary>
    public const double CalibratedMaxSpeed = 430;

    private readonly AirStrafeModel _model;
    private MovementKeys _side;
    private StrafeZone? _candidate;
    private double _since;
    private double _lastTime;
    private bool _confirmed;

    /// <summary>Starts an assessment stream with the same profile as the estimator.</summary>
    public StrafeAssessor(HeroProfile profile) => _model = new AirStrafeModel(profile);

    /// <summary>Processes a validated recording in capture order so random seeks are deterministic.</summary>
    public static StrafeAssessment[] Review(IReadOnlyList<SessionFrame> frames, HeroProfile profile)
    {
        ArgumentNullException.ThrowIfNull(frames);
        var estimator = new MotionEstimator(profile);
        var assessor = new StrafeAssessor(profile);
        var results = new StrafeAssessment[frames.Count];
        for (var i = 0; i < frames.Count; i++)
        {
            results[i] = assessor.Update(estimator.Update(frames[i]));
        }

        return results;
    }

    /// <summary>Discards the pending and displayed verdicts when the stream ends.</summary>
    public void Reset()
    {
        _candidate = null;
        _confirmed = false;
    }

    /// <summary>Consumes one estimate, including neutral frames. Dwell uses capture time, not frame count.</summary>
    public StrafeAssessment Update(MotionEstimate motion)
    {
        if (motion.Keys != _side || motion.Time <= _lastTime || motion.Time > _lastTime + 0.050)
        {
            Reset();
        }

        _lastTime = motion.Time;
        _side = motion.Keys;
        if (motion.State != MovementState.Airborne || !double.IsFinite(motion.Time) || motion.Time < 0)
        {
            return Neutral(motion, StrafeFeedback.NoFlight);
        }

        if (motion.PreStepVelocity?.Length is not { } speed || !double.IsFinite(speed) || speed < 1)
        {
            return Neutral(motion, StrafeFeedback.NoHeading);
        }

        if (speed <= _model.Profile.CapAt(speed))
        {
            return Neutral(motion, StrafeFeedback.NoLockout);
        }

        if (!(motion.SpeedError >= 0) || !double.IsFinite(motion.SpeedError))
        {
            return Neutral(motion, StrafeFeedback.UncertainAngle);
        }

        // The vent trials inform the high-speed curve, not the accuracy of individual cues.
        var low = speed - motion.SpeedError;
        var high = speed + motion.SpeedError;
        var estimated = low < CalibratedMinSpeed || high > CalibratedMaxSpeed;

        if (motion.InputUncertain)
        {
            return Neutral(motion, StrafeFeedback.InputUncertain);
        }

        if (motion.Keys is not (MovementKeys.Left or MovementKeys.Right))
        {
            return Neutral(motion, StrafeFeedback.SideKeyRequired);
        }

        if (motion.ThetaDegrees is not { } theta || motion.AngleErrorDegrees is not (>= 0 and <= 2)
            || !double.IsFinite(theta) || Math.Abs(theta) + motion.AngleErrorDegrees >= 180)
        {
            return Neutral(motion, StrafeFeedback.UncertainAngle);
        }

        var side = motion.Keys == MovementKeys.Left ? 1 : -1;
        if (!double.IsFinite(motion.YawRateDegrees) || side * motion.YawRateDegrees < 15
            || side * theta <= motion.AngleErrorDegrees)
        {
            return Neutral(motion, StrafeFeedback.NotTurning);
        }

        var step = _model.Evaluate(speed, theta);
        if (step.Zone != _candidate)
        {
            _candidate = step.Zone;
            _since = motion.Time;
            _confirmed = false;
        }

        if (!Inside(step.Zone, low, Math.Abs(theta), motion.AngleErrorDegrees)
            || !Inside(step.Zone, high, Math.Abs(theta), motion.AngleErrorDegrees))
        {
            return Neutral(motion, StrafeFeedback.UncertainAngle);
        }

        if (motion.Time < _since + 0.050)
        {
            return new(motion, StrafeFeedback.Settling, Estimated: estimated);
        }

        var maximum = StrafeMath.MaxSpeedGain(speed, _model.Profile.CapAt(speed), _model.Profile.AccelPerTickAt(speed));
        if (!(maximum > 0))
        {
            return Neutral(motion, StrafeFeedback.UncertainAngle);
        }

        _confirmed = true;
        var cue = step.Zone switch
        {
            StrafeZone.Lockout => StrafeFeedback.TurnFaster,
            StrafeZone.SweetSpot => StrafeFeedback.Maintain,
            _ => StrafeFeedback.TurnSlower,
        };
        return new(motion, cue, step.Zone, Math.Clamp(step.SpeedGain / maximum, 0, 1), estimated);
    }

    private bool Inside(StrafeZone zone, double speed, double angle, double error)
    {
        var edges = _model.EdgesAt(speed);
        if (!edges.HasLockout)
        {
            return false;
        }

        const double perpendicular = StrafeZoneEdges.PerpendicularDegrees;
        var loss = edges.SpeedLossDegrees ?? double.PositiveInfinity;
        var entry = _confirmed ? 0 : 0.5;
        var margin = error + entry;
        // At high speed the optimum itself can be less than 0.5 degrees from lockout.
        // Limit only the extra entry clearance on that edge, never the measurement error.
        var sweetEntry = error + Math.Min(entry, (edges.OptimalDegrees - edges.LockoutDegrees) / 2);
        return zone switch
        {
            StrafeZone.Lockout => angle + margin < edges.LockoutDegrees,
            StrafeZone.SweetSpot => angle - sweetEntry > edges.LockoutDegrees && angle + margin < perpendicular,
            StrafeZone.OverStrafe => angle - margin > perpendicular && angle + margin < loss,
            StrafeZone.SpeedLoss => angle - margin > loss,
            _ => false,
        };
    }

    private StrafeAssessment Neutral(MotionEstimate motion, StrafeFeedback feedback)
    {
        Reset();
        return new(motion, feedback);
    }
}
