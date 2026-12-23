using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>A provisional turn cue or the reason the assessment is neutral.</summary>
public enum StrafeFeedback
{
    /// <summary>Check the movement state: no confirmed free flight.</summary>
    NoFlight,

    /// <summary>There is too little horizontal movement for a heading.</summary>
    NoHeading,

    /// <summary>Speed is at or below the air-control cap.</summary>
    NoLockout,


    /// <summary>Movement input is missing, stale or changing.</summary>
    InputUncertain,

    /// <summary>Only single-key left and right strafes have been checked.</summary>
    SideKeyRequired,

    /// <summary>The view is not consistently turning toward the held side.</summary>
    NotTurning,

    /// <summary>Timing, rounding or proximity to a boundary makes the zone uncertain.</summary>
    UncertainAngle,

    /// <summary>
    /// A dash-jump boost may or may not apply, and the boosted and unboosted models disagree about the zone.
    /// </summary>
    DashBoostUncertain,

    /// <summary>The candidate zone hasn't persisted long enough.</summary>
    Settling,

    /// <summary>Turn farther toward the held side to leave lockout.</summary>
    TurnFaster,

    /// <summary>The turn is in the useful window, not necessarily at the optimum.</summary>
    Maintain,

    /// <summary>Ease the turn back toward the useful window.</summary>
    TurnSlower,
}

/// <summary>Feedback for one frame. A neutral result never carries a previous grade or efficiency.</summary>
/// <param name="Motion">The underlying motion estimate.</param>
/// <param name="Feedback">Provisional cue or neutral reason.</param>
/// <param name="Zone">Confirmed model zone, otherwise null.</param>
/// <param name="Efficiency">Fraction of the model's maximum one-tick speed gain, clamped to [0, 1], excluding drag.</param>
/// <param name="Estimated">
/// True when the speed interval leaves the original controlled range
/// (<see cref="StrafeAssessor.CalibratedMinSpeed"/> to <see cref="StrafeAssessor.CalibratedMaxSpeed"/>),
/// even if later practice turns support the provisional model at that speed.
/// </param>
public readonly record struct StrafeAssessment(MotionEstimate Motion, StrafeFeedback Feedback,
    StrafeZone? Zone = null, double? Efficiency = null, bool Estimated = false);
