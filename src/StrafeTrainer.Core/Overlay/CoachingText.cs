using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Overlay;

/// <summary>Color family for coaching text and highlights. <see cref="Neutral"/> never implies a grade.</summary>
public enum OverlayTone
{
    /// <summary>No confirmed grade.</summary>
    Neutral,

    /// <summary>Under-strafing (lockout).</summary>
    Under,

    /// <summary>The useful window between lockout and perpendicular.</summary>
    Sweet,

    /// <summary>Past perpendicular, still gaining a little speed.</summary>
    Over,

    /// <summary>Far enough past perpendicular that the model predicts speed loss.</summary>
    Loss,
}

/// <summary>Short coaching text shared by the replay review and the overlay.</summary>
/// <param name="Headline">The turn cue for a graded frame, otherwise the neutral reason.</param>
/// <param name="Detail">The zone name for a graded frame, otherwise <c>Neutral</c>.</param>
/// <param name="Tone">Color family; <see cref="OverlayTone.Neutral"/> for every ungraded frame.</param>
public readonly record struct CoachingText(string Headline, string Detail, OverlayTone Tone)
{
    /// <summary>Describes an assessment without adding information the assessor did not confirm.</summary>
    /// <exception cref="ArgumentException">A cue arrived without a confirmed zone.</exception>
    public static CoachingText Describe(StrafeAssessment assessment)
    {
        if (assessment.Zone is { } zone)
        {
            var cue = ForZone(zone);
            return assessment.Estimated ? cue with { Detail = cue.Detail + " · estimated speed" } : cue;
        }

        var state = assessment.Motion.State;
        var reason = assessment.Feedback switch
        {
            StrafeFeedback.NoFlight when state == MovementState.GroundedOrSliding => "Grounded or sliding",
            StrafeFeedback.NoFlight when state == MovementState.Impulse => "Movement impulse",
            StrafeFeedback.NoFlight => "No clear flight data",
            StrafeFeedback.NoHeading => "No horizontal heading",
            StrafeFeedback.NoLockout => "No lockout at this speed",
            StrafeFeedback.InputUncertain => "Input timing uncertain",
            StrafeFeedback.SideKeyRequired => "Requires left or right alone",
            StrafeFeedback.NotTurning => "No steady turn toward the held key",
            StrafeFeedback.UncertainAngle => "Angle or zone boundary uncertain",
            StrafeFeedback.Settling => "Checking turn consistency",
            _ => throw new ArgumentException("A turn cue requires a confirmed zone.", nameof(assessment)),
        };
        return new(reason, "Neutral", OverlayTone.Neutral);
    }

    /// <summary>The cue and tone for a confirmed model zone.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The zone is not defined.</exception>
    public static CoachingText ForZone(StrafeZone zone) => zone switch
    {
        StrafeZone.Lockout => new("Turn faster", "Under-strafing", OverlayTone.Under),
        StrafeZone.SweetSpot => new("Maintain this turn", "Sweet spot", OverlayTone.Sweet),
        StrafeZone.OverStrafe => new("Turn slower", "Over-strafing", OverlayTone.Over),
        StrafeZone.SpeedLoss => new("Turn slower", "Over-strafing, predicted speed loss", OverlayTone.Loss),
        _ => throw new ArgumentOutOfRangeException(nameof(zone)),
    };
}
