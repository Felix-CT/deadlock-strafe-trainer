using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Overlay;

/// <summary>
/// Everything the overlay draws for one capture frame. It holds only the current frame's verdict:
/// a neutral assessment never inherits an earlier cue, zone highlight or efficiency.
/// </summary>
/// <param name="Sequence">One-based capture index, counting rejected reads.</param>
/// <param name="Assessment">The assessor's verdict, the only source of cues.</param>
/// <param name="ViewYawDegrees">Reported view yaw, used for turn reversals and when no angle is known.</param>
/// <param name="Edges">Zone edges at the pre-step horizontal speed, when a heading exists.</param>
/// <param name="LastReview">The most recent completed jump, which may predate this frame by several seconds.</param>
public sealed record OverlayFrame(int Sequence, StrafeAssessment Assessment, double ViewYawDegrees,
    StrafeZoneEdges? Edges, JumpReview? LastReview)
{
    /// <summary>
    /// No fresh frame arrived within the grading continuity limit, so the cue is withdrawn while
    /// the last measurement stays visible.
    /// </summary>
    public bool Expired { get; init; }

    /// <summary>Capture timestamp in seconds.</summary>
    public double Time => Assessment.Motion.Time;

    /// <summary>Whether this frame carries a confirmed cue.</summary>
    public bool IsGraded => !Expired && Assessment.Zone.HasValue;

    /// <summary>Headline, detail and tone. Expired frames are neutral.</summary>
    public CoachingText Text => Expired
        ? new("Waiting for fresh HUD data", "Neutral", OverlayTone.Neutral)
        : CoachingText.Describe(Assessment);

    /// <summary>+1 while only the left key is held, −1 for right alone, otherwise 0.</summary>
    public int Side => SideOf(Assessment.Motion.Keys);

    /// <summary>Signed angle from velocity to wish direction (positive is left), when measured.</summary>
    public double? ThetaDegrees => Assessment.Motion.ThetaDegrees;

    /// <summary>Uncertainty of <see cref="ThetaDegrees"/> in degrees.</summary>
    public double AngleErrorDegrees => Assessment.Motion.AngleErrorDegrees;

    /// <summary>Pre-step horizontal speed in u/s, when a heading exists.</summary>
    public double? Speed => Assessment.Motion.PreStepVelocity?.Length;

    /// <summary>
    /// View direction relative to the velocity heading (positive is left). When an angle is
    /// measured, it follows that phase-corrected angle so the facing and input arrows agree.
    /// </summary>
    public double? FacingDegrees
    {
        get
        {
            if (Assessment.Motion.PreStepVelocity is not { } velocity || velocity.Length < 1)
            {
                return null;
            }

            if (ThetaDegrees is { } theta && WishDirection.TryGetOffset(Assessment.Motion.Keys, out var offset))
            {
                return Angles.Wrap180(theta - offset);
            }

            return Angles.Difference(velocity.HeadingDegrees, ViewYawDegrees);
        }
    }

    /// <summary>Withdraws the cue after a capture stall without discarding the measurement.</summary>
    public OverlayFrame Expire() => Expired ? this : this with { Expired = true };

    /// <summary>+1 for left alone, −1 for right alone, otherwise 0.</summary>
    public static int SideOf(MovementKeys keys) => keys switch
    {
        MovementKeys.Left => 1,
        MovementKeys.Right => -1,
        _ => 0,
    };
}
