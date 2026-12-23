using System.Globalization;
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
/// <param name="Headline">The turn cue, the flight verdict, or <c>No grade</c>.</param>
/// <param name="Detail">The zone name, the verdict's breakdown, or the neutral reason.</param>
/// <param name="Tone">Color family; <see cref="OverlayTone.Neutral"/> whenever nothing is graded.</param>
public readonly record struct CoachingText(string Headline, string Detail, OverlayTone Tone)
{
    /// <summary>Least graded time a flight needs before its verdict names a dominant zone, in seconds.</summary>
    public const double MinimumVerdictSeconds = 0.1;

    /// <summary>Share of graded time a zone needs to be called the dominant one.</summary>
    public const double DominantShare = 0.5;

    /// <summary>Describes an assessment without adding information the assessor did not confirm.</summary>
    /// <exception cref="ArgumentException">A cue arrived without a confirmed zone.</exception>
    public static CoachingText Describe(StrafeAssessment assessment)
    {
        if (assessment.Zone is { } zone)
        {
            var cue = ForZone(zone);
            var detail = cue.Detail;
            if (assessment.Motion.DashBoost == DashBoost.Active)
            {
                detail += " · dash boost";
            }

            if (assessment.Estimated)
            {
                detail += " · estimated speed";
            }

            return cue with { Detail = detail };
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
            StrafeFeedback.DashBoostUncertain => "Dash boost timing uncertain",
            StrafeFeedback.Settling => "Checking turn consistency",
            _ => throw new ArgumentException("A turn cue requires a confirmed zone.", nameof(assessment)),
        };
        return new("No grade", reason, OverlayTone.Neutral);
    }

    /// <summary>
    /// Summarizes a completed flight: the zone holding at least <see cref="DominantShare"/> of graded
    /// time, and every zone's share. Flights with less than <see cref="MinimumVerdictSeconds"/> graded say so.
    /// </summary>
    public static CoachingText ForReview(JumpReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        var graded = review.GradedSeconds;
        if (!(graded >= MinimumVerdictSeconds))
        {
            return new("Too little graded strafing", string.Create(CultureInfo.InvariantCulture,
                $"Last jump: {graded:F2} s graded of {review.DurationSeconds:F2} s observed"), OverlayTone.Neutral);
        }

        var under = review.UnderSeconds / graded;
        var sweet = review.SweetSeconds / graded;
        var over = review.OverSeconds / graded;
        var (headline, advice, tone) = sweet >= DominantShare ? ("Mostly sweet spot", "keep that turn rate", OverlayTone.Sweet)
            : under >= DominantShare ? ("Mostly under-strafing", "turn faster next jump", OverlayTone.Under)
            : over >= DominantShare ? ("Mostly over-strafing", "turn slower next jump", OverlayTone.Over)
            : ("Mixed strafing", "aim for a steadier turn", OverlayTone.Neutral);
        return new(headline, string.Create(CultureInfo.InvariantCulture,
            $"Last jump: sweet {sweet * 100:F0}% · under {under * 100:F0}% · over {over * 100:F0}% — {advice}"), tone);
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
