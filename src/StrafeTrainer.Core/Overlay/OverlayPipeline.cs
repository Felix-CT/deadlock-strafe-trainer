using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Overlay;

/// <summary>
/// Runs the causal estimator, the assessor and the jump review for one capture stream and
/// produces what the overlay draws. Replays and live capture share this path.
/// </summary>
/// <remarks>
/// Presentation is causal and uses capture time. A live cue is held, dimmed, for up to
/// <see cref="HoldSeconds"/> of ungraded frames within the same flight. After a flight ends its verdict
/// stays until the next flight produces a cue. Otherwise a neutral reason is shown, and it only
/// changes after the new reason persists for <see cref="NeutralSettleSeconds"/>.
/// </remarks>
public sealed class OverlayPipeline
{
    /// <summary>Longest ungraded stretch through which the last cue is held, in seconds.</summary>
    public const double HoldSeconds = 0.3;

    /// <summary>How long a new neutral reason must persist before it replaces the shown one, in seconds.</summary>
    public const double NeutralSettleSeconds = 0.15;

    private readonly MotionEstimator _estimator;
    private readonly StrafeAssessor _assessor;
    private readonly AirStrafeModel _model;
    private readonly JumpReviewBuilder _reviews = new();
    private readonly NeutralReasonFilter _neutral = new();
    private JumpReview? _lastReview;
    private OverlayFrame? _lastCue;
    private bool _verdictPending;

    /// <summary>Starts a stream with one hero profile for every stage.</summary>
    public OverlayPipeline(HeroProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Profile = profile;
        _estimator = new MotionEstimator(profile);
        _assessor = new StrafeAssessor(profile);
        _model = new AirStrafeModel(profile);
    }

    /// <summary>The profile every stage uses.</summary>
    public HeroProfile Profile { get; }

    /// <summary>Processes a recording in capture order, so each frame matches what live capture would have shown.</summary>
    public static OverlayFrame[] Review(IReadOnlyList<SessionFrame> frames, HeroProfile profile)
    {
        ArgumentNullException.ThrowIfNull(frames);
        var pipeline = new OverlayPipeline(profile);
        var result = new OverlayFrame[frames.Count];
        for (var i = 0; i < frames.Count; i++)
        {
            result[i] = pipeline.Update(frames[i]);
        }

        return result;
    }

    /// <summary>Discards all history, including the last completed review.</summary>
    public void Reset()
    {
        _estimator.Reset();
        _assessor.Reset();
        _reviews.Reset();
        _lastReview = null;
        _lastCue = null;
        _verdictPending = false;
        _neutral.Reset();
    }

    /// <summary>Consumes one recorded frame.</summary>
    public OverlayFrame Update(SessionFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return Present(frame.Sequence, _estimator.Update(frame), frame.Yaw);
    }

    /// <summary>Consumes one accepted live reading. <paramref name="sequence"/> counts every capture attempt.</summary>
    public OverlayFrame Update(int sequence, MovementSample sample, InputSample input, double confidence)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return Present(sequence, _estimator.Update(sequence, sample, input, confidence), sample.ViewYawDegrees);
    }

    private OverlayFrame Present(int sequence, MotionEstimate motion, double viewYaw)
    {
        var assessment = _assessor.Update(motion);
        var speed = motion.PreStepVelocity?.Length;
        StrafeZoneEdges? edges = speed is >= 1 and var v && double.IsFinite(v) ? _model.EdgesAt(v) : null;
        var sample = new ReviewSample(sequence, motion.Time, motion.State, motion.Keys, motion.InputUncertain,
            viewYaw, speed, motion.ThetaDegrees, motion.AngleErrorDegrees, assessment.Feedback, assessment.Zone, edges);
        if (_reviews.Add(sample) is { } review)
        {
            _lastReview = review;
            _verdictPending = true;
            _lastCue = null;
        }

        var frame = new OverlayFrame(sequence, assessment, viewYaw, edges, _lastReview);
        if (frame.IsGraded)
        {
            _lastCue = frame;
            _verdictPending = false;
            _neutral.Reset();
            return frame;
        }

        if (motion.State == MovementState.GroundedOrSliding
            || _lastCue is { } last && motion.Time - last.Time is not (>= 0 and <= HoldSeconds))
        {
            _lastCue = null;
        }

        if (_lastCue is not null)
        {
            _neutral.Reset();
            return frame with { HeldCue = _lastCue };
        }

        if (_verdictPending && _lastReview is not null)
        {
            _neutral.Reset();
            return frame with { ShowVerdict = true };
        }

        return frame with { NeutralText = _neutral.Show(CoachingText.Describe(assessment), motion.Time) };
    }
}
