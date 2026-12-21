using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Overlay;

/// <summary>
/// Runs the causal estimator, the assessor and the jump review for one capture stream and
/// produces what the overlay draws. Replays and live capture share this path.
/// </summary>
public sealed class OverlayPipeline
{
    private readonly MotionEstimator _estimator;
    private readonly StrafeAssessor _assessor;
    private readonly AirStrafeModel _model;
    private readonly JumpReviewBuilder _reviews = new();
    private JumpReview? _lastReview;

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
        _lastReview = _reviews.Add(sample) ?? _lastReview;
        return new OverlayFrame(sequence, assessment, viewYaw, edges, _lastReview);
    }
}
