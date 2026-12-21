using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Overlay;

/// <summary>One frame kept for a post-jump review.</summary>
/// <param name="Sequence">One-based capture index; gaps are rejected reads.</param>
/// <param name="Time">Capture timestamp in seconds.</param>
/// <param name="State">Movement state the estimator supported at this frame.</param>
/// <param name="Keys">Movement keys at this frame.</param>
/// <param name="InputUncertain">Whether key timing was uncertain at this frame.</param>
/// <param name="ViewYawDegrees">Reported view yaw.</param>
/// <param name="Speed">Pre-step horizontal speed in u/s, when a heading existed.</param>
/// <param name="ThetaDegrees">Signed angle from velocity to wish direction, when measured.</param>
/// <param name="AngleErrorDegrees">Uncertainty of <paramref name="ThetaDegrees"/>.</param>
/// <param name="Feedback">The assessor's cue or neutral reason.</param>
/// <param name="Zone">Confirmed zone, only on graded frames.</param>
/// <param name="Edges">Zone edges at <paramref name="Speed"/>.</param>
public readonly record struct ReviewSample(int Sequence, double Time, MovementState State, MovementKeys Keys,
    bool InputUncertain, double ViewYawDegrees, double? Speed, double? ThetaDegrees, double AngleErrorDegrees,
    StrafeFeedback Feedback, StrafeZone? Zone, StrafeZoneEdges? Edges)
{
    /// <summary>The angle toward the held side (positive means toward it), for single-key strafes only.</summary>
    public double? SideAngleDegrees => OverlayFrame.SideOf(Keys) is var side and not 0 && ThetaDegrees is { } theta
        ? side * theta : null;
}

/// <summary>Kinds of moments marked on the review timeline.</summary>
public enum ReviewEventKind
{
    /// <summary>The held side changed from left alone to right alone or back.</summary>
    KeySwitch,

    /// <summary>The view turn changed direction (an extremum of the unwrapped yaw).</summary>
    Reversal,

    /// <summary>The estimator saw an abrupt velocity change, such as a double jump or dash.</summary>
    Impulse,
}

/// <summary>A marked moment in observed HUD and key timing, not engine timing.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Time">Best estimate in capture seconds.</param>
/// <param name="UncertaintySeconds">Half-width of the interval the moment must lie in.</param>
/// <param name="Side">
/// The side a key switch now holds, or the side a reversal now turns toward: 1 for left, −1 for
/// right, 0 for impulses. Yaw rises while turning left, so a reversal toward the right is a yaw peak.
/// </param>
public readonly record struct ReviewEvent(ReviewEventKind Kind, double Time, double UncertaintySeconds, int Side = 0);

/// <summary>A key switch matched with the nearest unmatched reversal toward the same side.</summary>
/// <param name="Switch">The key switch.</param>
/// <param name="Reversal">The matched view reversal.</param>
public readonly record struct SwitchTiming(ReviewEvent Switch, ReviewEvent Reversal)
{
    /// <summary>Switch time minus reversal time; negative means the keys changed before the view turned back.</summary>
    public double OffsetSeconds => Switch.Time - Reversal.Time;
}

/// <summary>
/// A summary of one observed flight, published only after it ends. Durations, speeds and timing
/// describe what the HUD showed, not a complete takeoff-to-landing measurement.
/// </summary>
public sealed record JumpReview
{
    /// <summary>Largest gap between paired key-switch and reversal times.</summary>
    public const double PairingWindowSeconds = 0.3;

    /// <summary>Longest interval between consecutive readings that is credited to a cue.</summary>
    public const double MaxCreditedIntervalSeconds = 0.050;

    /// <summary>Builds the summary from ordered samples.</summary>
    /// <param name="samples">Samples in capture order, beginning with confirmed flight.</param>
    /// <param name="truncated">Whether samples were dropped because the segment was too long.</param>
    /// <param name="reversalHysteresisDegrees">How far the view must turn back to count as a reversal.</param>
    public JumpReview(IReadOnlyList<ReviewSample> samples, bool truncated, double reversalHysteresisDegrees = 1.5)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Count == 0)
        {
            throw new ArgumentException("A review needs at least one sample.", nameof(samples));
        }

        Samples = samples;
        Truncated = truncated;
        var events = new List<ReviewEvent>();
        var switches = new List<ReviewEvent>();
        var reversals = Reversals(samples, reversalHysteresisDegrees);
        ReviewSample? lastSide = null;
        for (var i = 0; i < samples.Count; i++)
        {
            var sample = samples[i];
            if (i > 0)
            {
                var previous = samples[i - 1];
                var dt = sample.Time - previous.Time;
                if (sample.Sequence != previous.Sequence + 1)
                {
                    RejectedReads += Math.Max(sample.Sequence - previous.Sequence - 1, 0);
                }
                else if (dt is > 0 and <= MaxCreditedIntervalSeconds && sample.Zone is { } zone && previous.Zone == zone)
                {
                    // Credit only intervals whose both ends carry the same confirmed cue.
                    switch (zone)
                    {
                        case StrafeZone.Lockout:
                            UnderSeconds += dt;
                            break;
                        case StrafeZone.SweetSpot:
                            SweetSeconds += dt;
                            break;
                        default:
                            OverSeconds += dt;
                            break;
                    }
                }
            }

            if (sample.State == MovementState.Impulse && (i == 0 || samples[i - 1].State != MovementState.Impulse))
            {
                events.Add(new(ReviewEventKind.Impulse, sample.Time, 0));
            }

            var side = OverlayFrame.SideOf(sample.Keys);
            if (side != 0)
            {
                if (lastSide is { } last && OverlayFrame.SideOf(last.Keys) == -side)
                {
                    var half = (sample.Time - last.Time) / 2;
                    switches.Add(new(ReviewEventKind.KeySwitch, last.Time + half, half, side));
                }

                lastSide = sample;
            }
        }

        events.AddRange(switches);
        events.AddRange(reversals);
        events.Sort((a, b) => a.Time.CompareTo(b.Time));
        Events = events;
        KeySwitches = switches.Count;
        ReversalCount = reversals.Count;
        Pairs = Pair(switches, reversals);
        if (Pairs.Count > 0)
        {
            var offsets = Pairs.Select(p => p.OffsetSeconds).Order().ToArray();
            var middle = offsets.Length / 2;
            MedianSwitchOffsetSeconds = offsets.Length % 2 == 1
                ? offsets[middle] : (offsets[middle - 1] + offsets[middle]) / 2;
        }

        var speeds = samples.Where(s => s.Speed.HasValue).ToArray();
        StartSpeed = speeds.Length > 0 ? speeds[0].Speed : null;
        EndSpeed = speeds.Length > 0 ? speeds[^1].Speed : null;
    }

    /// <summary>Samples in capture order, from the first confirmed flight frame.</summary>
    public IReadOnlyList<ReviewSample> Samples { get; }

    /// <summary>Key switches, reversals and impulses in time order.</summary>
    public IReadOnlyList<ReviewEvent> Events { get; }

    /// <summary>
    /// Key switches paired one-to-one, in time order without crossing, each with the nearest reversal
    /// toward the same side within <see cref="PairingWindowSeconds"/>.
    /// </summary>
    public IReadOnlyList<SwitchTiming> Pairs { get; }

    /// <summary>Whether the segment exceeded the sample capacity and its end is missing.</summary>
    public bool Truncated { get; }

    /// <summary>Capture frames inside the segment whose HUD read was rejected, counted from sequence gaps.</summary>
    public int RejectedReads { get; }

    /// <summary>First sample time.</summary>
    public double StartTime => Samples[0].Time;

    /// <summary>Last sample time.</summary>
    public double EndTime => Samples[^1].Time;

    /// <summary>Observed span in seconds.</summary>
    public double DurationSeconds => EndTime - StartTime;

    /// <summary>First observed pre-step horizontal speed.</summary>
    public double? StartSpeed { get; }

    /// <summary>Last observed pre-step horizontal speed.</summary>
    public double? EndSpeed { get; }

    /// <summary>Continuously observed seconds with a confirmed under-strafing cue.</summary>
    public double UnderSeconds { get; }

    /// <summary>Continuously observed seconds with a confirmed sweet-spot cue.</summary>
    public double SweetSeconds { get; }

    /// <summary>Continuously observed seconds with a confirmed over-strafing or speed-loss cue.</summary>
    public double OverSeconds { get; }

    /// <summary>Total continuously observed graded seconds.</summary>
    public double GradedSeconds => UnderSeconds + SweetSeconds + OverSeconds;

    /// <summary>Number of left/right switches.</summary>
    public int KeySwitches { get; }

    /// <summary>Number of view reversals.</summary>
    public int ReversalCount { get; }

    /// <summary>Key switches without a reversal within the window.</summary>
    public int UnmatchedSwitches => KeySwitches - Pairs.Count;

    /// <summary>Reversals without a key switch within the window.</summary>
    public int UnmatchedReversals => ReversalCount - Pairs.Count;

    /// <summary>Median of <see cref="SwitchTiming.OffsetSeconds"/>, when any pair exists.</summary>
    public double? MedianSwitchOffsetSeconds { get; }

    private static List<ReviewEvent> Reversals(IReadOnlyList<ReviewSample> samples, double hysteresis)
    {
        var result = new List<ReviewEvent>();
        var yaw = 0.0;
        var high = 0.0;
        var low = 0.0;
        var highTime = samples[0].Time;
        var lowTime = highTime;
        var direction = 0;
        for (var i = 1; i < samples.Count; i++)
        {
            yaw += Angles.Difference(samples[i - 1].ViewYawDegrees, samples[i].ViewYawDegrees);
            var time = samples[i].Time;
            if (direction >= 0 && yaw > high)
            {
                (high, highTime) = (yaw, time);
            }

            if (direction <= 0 && yaw < low)
            {
                (low, lowTime) = (yaw, time);
            }

            // The extremum is confirmed only once the view has turned back by the hysteresis.
            if (direction >= 0 && yaw < high - hysteresis)
            {
                if (direction > 0)
                {
                    result.Add(new(ReviewEventKind.Reversal, highTime, 0, -1));
                }

                (direction, low, lowTime) = (-1, yaw, time);
            }
            else if (direction <= 0 && yaw > low + hysteresis)
            {
                if (direction < 0)
                {
                    result.Add(new(ReviewEventKind.Reversal, lowTime, 0, 1));
                }

                (direction, high, highTime) = (1, yaw, time);
            }
        }

        return result;
    }

    /// <summary>
    /// Pairs each switch, in time order, with the nearest unmatched reversal toward the side it now
    /// holds. Pairs never cross, and a reversal nearer the next switch toward the same side is left
    /// for that switch, so a small view correction cannot shift every later pair.
    /// </summary>
    private static List<SwitchTiming> Pair(List<ReviewEvent> switches, List<ReviewEvent> reversals)
    {
        var pairs = new List<SwitchTiming>();
        var from = 0;
        for (var s = 0; s < switches.Count; s++)
        {
            var key = switches[s];
            ReviewEvent? rival = null;
            for (var n = s + 1; n < switches.Count && rival is null; n++)
            {
                rival = switches[n].Side == key.Side ? switches[n] : null;
            }

            var best = -1;
            var bestDistance = double.MaxValue;
            for (var r = from; r < reversals.Count && reversals[r].Time <= key.Time + PairingWindowSeconds; r++)
            {
                var distance = Math.Abs(key.Time - reversals[r].Time);
                if (reversals[r].Side == key.Side && distance <= PairingWindowSeconds && distance < bestDistance
                    && !(rival is { } next && Math.Abs(next.Time - reversals[r].Time) < distance))
                {
                    (best, bestDistance) = (r, distance);
                }
            }

            if (best >= 0)
            {
                pairs.Add(new(key, reversals[best]));
                from = best + 1;
            }
        }

        return pairs;
    }
}

/// <summary>
/// Collects samples from the first confirmed flight frame until landing, a long stall or the end
/// of motion evidence, then publishes a <see cref="JumpReview"/>. It never alters frames already shown.
/// </summary>
public sealed class JumpReviewBuilder
{
    /// <summary>Most samples kept for one review; later samples are dropped and the review is marked truncated.</summary>
    public const int Capacity = 4096;

    /// <summary>Shortest confirmed flight span worth reviewing, in seconds.</summary>
    public const double MinimumFlightSeconds = 0.15;

    /// <summary>A gap between accepted readings at least this long ends the segment.</summary>
    public const double MaxGapSeconds = 0.1;

    /// <summary>How long inconclusive readings may continue a segment after the last flight or impulse evidence.</summary>
    public const double EvidenceTimeoutSeconds = 0.3;

    private readonly List<ReviewSample> _samples = [];
    private bool _open;
    private bool _truncated;
    private double _lastTime;
    private double _lastEvidence;
    private int _lastEvidenceIndex;
    private double _lastAirborne;

    /// <summary>Whether a flight is currently being collected.</summary>
    public bool IsCollecting => _open;

    /// <summary>Discards the segment in progress.</summary>
    public void Reset()
    {
        _samples.Clear();
        _open = false;
        _truncated = false;
    }

    /// <summary>Adds one frame and returns a review if this frame ended a qualifying flight.</summary>
    public JumpReview? Add(ReviewSample sample)
    {
        JumpReview? review = null;
        if (_open && (sample.Time <= _lastTime || sample.Time - _lastTime >= MaxGapSeconds))
        {
            review = Close();
        }

        if (_open)
        {
            switch (sample.State)
            {
                case MovementState.GroundedOrSliding:
                    review = Close();
                    break;
                case MovementState.NoData when sample.Time - _lastEvidence > EvidenceTimeoutSeconds:
                    review = Close();
                    break;
                default:
                    Append(sample);
                    break;
            }
        }
        else if (sample.State == MovementState.Airborne)
        {
            _open = true;
            Append(sample);
        }

        _lastTime = sample.Time;
        return review;
    }

    private void Append(ReviewSample sample)
    {
        if (_samples.Count < Capacity)
        {
            _samples.Add(sample);
        }
        else
        {
            _truncated = true;
        }

        if (sample.State is MovementState.Airborne or MovementState.Impulse)
        {
            _lastEvidence = sample.Time;
            _lastEvidenceIndex = _samples.Count - 1;
            if (sample.State == MovementState.Airborne)
            {
                _lastAirborne = sample.Time;
            }
        }
    }

    private JumpReview? Close()
    {
        JumpReview? review = null;
        // Keep impulse tails but drop trailing inconclusive readings with no flight evidence.
        if (_samples.Count > 0 && _lastAirborne - _samples[0].Time >= MinimumFlightSeconds)
        {
            review = new JumpReview(_samples.Take(_lastEvidenceIndex + 1).ToArray(), _truncated);
        }

        Reset();
        return review;
    }
}
