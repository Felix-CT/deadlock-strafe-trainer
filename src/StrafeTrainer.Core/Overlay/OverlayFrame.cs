using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Overlay;

/// <summary>What the overlay presents for a frame, in priority order.</summary>
public enum OverlayMode
{
    /// <summary>This frame carries a confirmed cue.</summary>
    Live,

    /// <summary>
    /// A cue from at most <see cref="OverlayPipeline.HoldSeconds"/> earlier in the same flight, drawn
    /// dimmed through a short ungraded stretch such as a key switch or an unread frame.
    /// </summary>
    Held,

    /// <summary>The last completed flight's verdict, shown from landing until the next flight's first cue.</summary>
    Verdict,

    /// <summary>No grade; the text gives a reason that changes only once it persists.</summary>
    Neutral,
}

/// <summary>
/// Everything the overlay draws for one capture frame. The assessment holds only this frame's
/// verdict; a held cue or a flight verdict is carried separately and always labeled as such.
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
    /// No fresh frame arrived within the grading continuity limit, so a live cue is shown as held
    /// and the last measurement stays visible.
    /// </summary>
    public bool Expired { get; init; }

    /// <summary>A recent graded frame from the same flight to draw dimmed, when this frame is ungraded.</summary>
    public OverlayFrame? HeldCue { get; init; }

    /// <summary>Whether to show <see cref="LastReview"/> as the verdict of the previous flight.</summary>
    public bool ShowVerdict { get; init; }

    /// <summary>The neutral reason after debouncing; falls back to this frame's own reason.</summary>
    public CoachingText? NeutralText { get; init; }

    /// <summary>Capture timestamp in seconds.</summary>
    public double Time => Assessment.Motion.Time;

    /// <summary>Whether this frame carries a confirmed cue.</summary>
    public bool IsGraded => !Expired && Assessment.Zone.HasValue;

    /// <summary>What the overlay presents: a live cue, a held cue, the last verdict or a neutral reason.</summary>
    public OverlayMode Mode => IsGraded ? OverlayMode.Live
        : HeldCue is not null ? OverlayMode.Held
        : ShowVerdict && LastReview is not null ? OverlayMode.Verdict
        : OverlayMode.Neutral;

    /// <summary>
    /// Seconds since this frame's capture with no newer accepted reading, set by <see cref="Expire"/>;
    /// zero for a frame as captured.
    /// </summary>
    public double StaleSeconds { get; init; }

    /// <summary>
    /// The frame whose measurement the dial and gauge draw: the held cue in held mode, otherwise this
    /// frame. A method rather than a property so the record's generated printout does not recurse.
    /// </summary>
    public OverlayFrame ShownFrame() => Mode == OverlayMode.Held ? HeldCue! : this;

    /// <summary>Opacity a held cue reaches at the end of <see cref="OverlayPipeline.HoldSeconds"/>.</summary>
    public const double HeldMinimumOpacity = 0.4;

    /// <summary>
    /// How strongly to draw the cue: 1 unless held, then fading linearly toward
    /// <see cref="HeldMinimumOpacity"/> with the held cue's age, which includes
    /// <see cref="StaleSeconds"/> so the fade continues through a capture stall. A brief gap barely
    /// dims the cue, so a cue that returns does not blink.
    /// </summary>
    public double CueOpacity => Mode != OverlayMode.Held ? 1
        : 1 - (1 - HeldMinimumOpacity)
            * Math.Clamp((Time + StaleSeconds - HeldCue!.Time) / OverlayPipeline.HoldSeconds, 0, 1);

    /// <summary>Headline, detail and tone for the current <see cref="Mode"/>.</summary>
    public CoachingText Text => Mode switch
    {
        OverlayMode.Live => CoachingText.Describe(Assessment),
        OverlayMode.Held => HeldCue!.Text with { Detail = HeldCue.Text.Detail + " · held" },
        OverlayMode.Verdict => CoachingText.ForReview(LastReview!),
        _ when Expired => new("No grade", "Waiting for fresh HUD data", OverlayTone.Neutral),
        _ => NeutralText ?? CoachingText.Describe(Assessment),
    };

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

    /// <summary>
    /// Turns a live cue into a held one after a capture stall without discarding the measurement.
    /// </summary>
    /// <param name="staleSeconds">Seconds since capture with no newer accepted reading.</param>
    public OverlayFrame Expire(double staleSeconds) =>
        this with { Expired = true, HeldCue = IsGraded ? this : HeldCue, StaleSeconds = staleSeconds };

    /// <summary>+1 for left alone, −1 for right alone, otherwise 0.</summary>
    public static int SideOf(MovementKeys keys) => keys switch
    {
        MovementKeys.Left => 1,
        MovementKeys.Right => -1,
        _ => 0,
    };
}
