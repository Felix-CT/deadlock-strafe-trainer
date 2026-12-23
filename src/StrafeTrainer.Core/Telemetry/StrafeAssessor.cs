using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>Grades sustained turns above the air-control cap without smoothing across movement or input changes.</summary>
/// <remarks>
/// Steps covered by a detected dash-jump boost (<see cref="DashBoost.Active"/>) are graded with the boosted
/// model. When the boost may or may not apply (<see cref="DashBoost.Uncertain"/>), a step is graded only if
/// both models agree on the zone and the angle clears every model's boundaries; efficiency is then the lower
/// of the two.
/// </remarks>
public sealed class StrafeAssessor
{
    /// <summary>Lower bound of the original Violet control range, in horizontal u/s.</summary>
    public const double CalibratedMinSpeed = 200;

    /// <summary>Upper bound of the original Violet control range, in horizontal u/s.</summary>
    public const double CalibratedMaxSpeed = 430;

    private readonly AirStrafeModel _base;
    private readonly AirStrafeModel _boosted;
    private readonly AirStrafeModel[] _baseOnly;
    private readonly AirStrafeModel[] _boostedOnly;
    private readonly AirStrafeModel[] _both;
    private MovementKeys _side;
    private StrafeZone? _candidate;
    private double _since;
    private double _lastTime;
    private bool _confirmed;

    /// <summary>Starts an assessment stream with the same profile as the estimator.</summary>
    /// <param name="profile">The unboosted hero profile; the dash-jump model is derived from it.</param>
    public StrafeAssessor(HeroProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _base = new AirStrafeModel(profile);
        _boosted = new AirStrafeModel(profile.WithAirMovementBoost(HeroProfiles.DashJumpAirControlBoost));
        _baseOnly = [_base];
        _boostedOnly = [_boosted];
        _both = [_base, _boosted];
    }

    /// <summary>
    /// The model whose zone edges describe a step with this boost status: the boosted model while a
    /// detected dash-jump boost certainly applies, otherwise the unboosted one. Uncertain steps are only
    /// graded where both models agree, so the unboosted edges stay a valid illustration.
    /// </summary>
    public AirStrafeModel ModelFor(DashBoost boost) => boost == DashBoost.Active ? _boosted : _base;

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

        var models = motion.DashBoost switch
        {
            DashBoost.Active => _boostedOnly,
            DashBoost.Uncertain => _both,
            _ => _baseOnly,
        };
        var lockouts = models.Count(model => speed > model.Profile.CapAt(speed));
        if (lockouts == 0)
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

        if (lockouts != models.Length)
        {
            return Neutral(motion, StrafeFeedback.DashBoostUncertain);
        }

        var steps = Array.ConvertAll(models, model => model.Evaluate(speed, theta));
        var zone = steps[0].Zone;
        if (steps.Any(step => step.Zone != zone))
        {
            return Neutral(motion, StrafeFeedback.DashBoostUncertain);
        }

        if (zone != _candidate)
        {
            _candidate = zone;
            _since = motion.Time;
            _confirmed = false;
        }

        if (!models.All(model => Inside(model, zone, low, Math.Abs(theta), motion.AngleErrorDegrees)
            && Inside(model, zone, high, Math.Abs(theta), motion.AngleErrorDegrees)))
        {
            return Neutral(motion, StrafeFeedback.UncertainAngle);
        }

        if (motion.Time < _since + 0.050)
        {
            return new(motion, StrafeFeedback.Settling, Estimated: estimated);
        }

        var efficiency = 1.0;
        for (var i = 0; i < models.Length; i++)
        {
            var profile = models[i].Profile;
            var maximum = StrafeMath.MaxSpeedGain(speed, profile.CapAt(speed), profile.AccelPerTickAt(speed));
            if (!(maximum > 0))
            {
                return Neutral(motion, StrafeFeedback.UncertainAngle);
            }

            efficiency = Math.Min(efficiency, steps[i].SpeedGain / maximum);
        }

        _confirmed = true;
        var cue = zone switch
        {
            StrafeZone.Lockout => StrafeFeedback.TurnFaster,
            StrafeZone.SweetSpot => StrafeFeedback.Maintain,
            _ => StrafeFeedback.TurnSlower,
        };
        return new(motion, cue, zone, Math.Clamp(efficiency, 0, 1), estimated);
    }

    private bool Inside(AirStrafeModel model, StrafeZone zone, double speed, double angle, double error)
    {
        var edges = model.EdgesAt(speed);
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
