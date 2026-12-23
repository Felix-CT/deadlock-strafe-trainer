using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>
/// Pairs command yaw with earlier velocity using only the current and past readings. Short gaps from
/// rejected reads are bridged by time, and a capture that repeats the previous game frame adds no evidence.
/// </summary>
public sealed class MotionEstimator
{
    /// <summary>Longest interval between accepted distinct readings that keeps the history continuous.</summary>
    public const double MaxGapSeconds = 0.050;

    /// <summary>Lowest OCR confidence whose reading is used as motion evidence.</summary>
    public const double MinConfidence = 0.65;

    private readonly MotionHistory _history = new();
    private readonly MovementStateClassifier _classifier;
    private readonly DashJumpDetector _dash;
    private readonly double _tick;
    private readonly double? _yawLead;
    private int _sequence;
    private MovementKeys _keys;
    private double _stableSince;
    private MotionEstimate _last;

    /// <summary>Starts a fresh movement stream.</summary>
    /// <param name="profile">Supplies tick duration and effective gravity.</param>
    /// <param name="yawLeadSeconds">
    /// Known display yaw lead relative to interpolated movement, for example from synthetic telemetry.
    /// When omitted, use the provisional practice phase range for scalar HUD readings and synchronous vectors.
    /// </param>
    public MotionEstimator(HeroProfile profile, double? yawLeadSeconds = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        profile.Validate();
        if (yawLeadSeconds is { } lead && (!double.IsFinite(lead) || Math.Abs(lead) > 0.050))
        {
            throw new ArgumentOutOfRangeException(nameof(yawLeadSeconds));
        }

        _tick = profile.TickInterval;
        _yawLead = yawLeadSeconds;
        _classifier = new MovementStateClassifier(profile.EffectiveGravity, profile.MaxAccelPerTick * profile.TickRate);
        _dash = new DashJumpDetector(profile.EffectiveGravity);
    }

    /// <summary>Forgets all readings, for example when a capture ends.</summary>
    public void Reset()
    {
        ClearHistory();
        _dash.Reset();
    }

    /// <summary>
    /// Drops the velocity history after a discontinuity. The dash-jump detector keeps the current flight,
    /// which is confirmed against its arc once flight is seen again.
    /// </summary>
    private void ClearHistory()
    {
        _history.Clear();
        _classifier.Reset();
        _dash.Interrupt();
        _sequence = 0;
    }

    /// <summary>Processes a recorded frame in capture order, preserving its input clock and gaps.</summary>
    public MotionEstimate Update(SessionFrame frame) => Update(frame.Sequence, frame.ToSample(),
        new InputSample(frame.InputTime, frame.Keys, frame.InputUncertain), frame.Confidence);

    /// <summary>
    /// Processes one accepted reading and its matched input. Sequence counts all capture attempts, so
    /// a jump in sequence marks rejected reads. Rejected reads, low-confidence or invalid readings and
    /// repeated captures add no evidence; they are bridged while readings stay within <see cref="MaxGapSeconds"/>.
    /// </summary>
    public MotionEstimate Update(int sequence, MovementSample sample, InputSample input, double confidence)
    {
        var time = sample.Timestamp;
        var empty = new MotionEstimate(time, MovementState.NoData, input.Keys, true, null, null, 0, 0, 0);
        var usable = sequence >= 1 && confidence is >= MinConfidence and <= 1 && IsValid(sample);
        var uncertain = input.Uncertain || time - input.Time is not (>= 0 and <= 0.010);
        if (_history.Count != 0)
        {
            var previous = _history[0];
            if (sequence > _sequence && time > previous.Timestamp && time <= previous.Timestamp + MaxGapSeconds
                && (!usable || IsRepeat(sample, previous)))
            {
                return _last = Repeat(sequence, time, input.Keys, uncertain);
            }
        }

        if (!usable)
        {
            ClearHistory();
            return _last = empty;
        }

        if (_history.Count != 0)
        {
            var previous = _history[0];
            if (sequence <= _sequence || time <= previous.Timestamp || time > previous.Timestamp + MaxGapSeconds
                || sample.Velocity.HasValue != previous.Velocity.HasValue
                || Math.Abs(Angles.Difference(previous.ViewYawDegrees, sample.ViewYawDegrees)) > 20)
            {
                ClearHistory();
            }
        }

        return _last = Estimate(sequence, sample, input, uncertain, empty);
    }

    private MotionEstimate Estimate(int sequence, MovementSample sample, InputSample input, bool uncertain,
        MotionEstimate empty)
    {
        var time = sample.Timestamp;
        if (_history.Count == 0 || uncertain || input.Keys != _keys)
        {
            _stableSince = time;
        }

        _keys = input.Keys;
        _sequence = sequence;
        MovementSample? previous = _history.Count != 0 ? _history[0] : null;
        _history.Add(sample);
        var state = _classifier.Update(_history);
        _dash.Observe(previous, state, _history);
        if (state != MovementState.Airborne)
        {
            return empty with { State = state, InputUncertain = uncertain };
        }

        var scalar = sample.Velocity is null;
        var practice = scalar && _yawLead is null;
        var lead = _yawLead ?? 0;
        var yawAge = Math.Max(0, lead - _tick);
        // Synthetic position increments carry the *end* velocity. The preceding tick's
        // displacement therefore ends at command time minus one tick. HUD data instead
        // has a fitted phase between displayed yaw and the center of a displacement.
        var span = practice ? 2 * _tick : scalar ? _tick : 0;
        var age = practice ? 0.025 + _tick : Math.Max(0, _tick - lead) + span / 2;
        var phaseError = practice ? 0.005 : 0;
        var baseline = Math.Max(yawAge + 0.050, age + phaseError + span / 2);
        if (_history.Duration < baseline || _history.VelocityAt(age, span) is not { } velocity)
        {
            return empty;
        }

        var horizontal = velocity.Horizontal;
        // The graded step follows the pre-step velocity by one tick; widen it by the phase allowance.
        var launch = _dash.Flight;
        var estimate = empty with
        {
            State = state,
            PreStepVelocity = horizontal,
            InputUncertain = uncertain || time - _stableSince < baseline,
            Launch = launch,
            DashBoost = launch?.BoostAt(time - age + _tick, phaseError) ?? DashBoost.None,
        };
        if (estimate.InputUncertain || horizontal.Length < 1 || (scalar && horizontal.Length * span < 2)
            || !WishDirection.TryGetWishYaw(_history.At(yawAge).Yaw, input.Keys, out var wish))
        {
            return estimate;
        }

        var heading = horizontal.HeadingDegrees;
        var error = Angles.ToDegrees(Math.Atan2(0.015, horizontal.Length * (scalar ? span : 1)));
        var speedError = 0.01;
        if (practice)
        {
            if (_history.VelocityAt(age - phaseError, span) is not { } early
                || _history.VelocityAt(age + phaseError, span) is not { } late)
            {
                return estimate;
            }

            error += Math.Max(Math.Abs(Angles.Difference(heading, early.Horizontal.HeadingDegrees)),
                Math.Abs(Angles.Difference(heading, late.Horizontal.HeadingDegrees)));
            speedError = 2 + Math.Max(Math.Abs(horizontal.Length - early.Horizontal.Length),
                Math.Abs(horizontal.Length - late.Horizontal.Length));
        }

        return estimate with
        {
            ThetaDegrees = Angles.Difference(heading, wish),
            AngleErrorDegrees = error,
            SpeedError = speedError,
            YawRateDegrees = SustainedTurn(yawAge),
        };
    }

    private double SustainedTurn(double age)
    {
        var middle = _history.At(age + 0.025).Yaw;
        var first = Angles.Difference(_history.At(age + 0.050).Yaw, middle);
        var last = Angles.Difference(middle, _history.At(age).Yaw);
        var latest = Angles.Difference(_history[1].ViewYawDegrees, _history[0].ViewYawDegrees);
        if (first * last <= 0 || latest * last < 0)
        {
            return 0;
        }

        return (first + last) / 0.050;
    }

    /// <summary>
    /// A reading with no new evidence (a repeated or unreliable capture) keeps the previous estimate,
    /// but changed or unsettled input withdraws its angle and restarts the input baseline.
    /// </summary>
    private MotionEstimate Repeat(int sequence, double time, MovementKeys keys, bool uncertain)
    {
        _sequence = sequence;
        if (keys == _keys && !uncertain)
        {
            return _last with { Time = time };
        }

        _keys = keys;
        _stableSince = time;
        return _last with { Time = time, Keys = keys, InputUncertain = true, ThetaDegrees = null };
    }

    /// <summary>
    /// While moving, a reading at an unchanged position is a repeated capture of one game frame rather
    /// than new motion, even if the yaw or speed readout already changed. Its zero displacement would
    /// corrupt the velocity window. Standing still is not a repeat, so level ground is still seen.
    /// </summary>
    private static bool IsRepeat(MovementSample sample, MovementSample previous) =>
        sample.Velocity is null && previous.Velocity is null && sample.Speed is > 1
        && sample.Position == previous.Position;

    private static bool IsValid(MovementSample sample) =>
        double.IsFinite(sample.Timestamp) && sample.Timestamp >= 0 && double.IsFinite(sample.ViewYawDegrees)
        && double.IsFinite(sample.Position.Length)
        && (sample.Velocity is { } v ? double.IsFinite(v.Length) : sample.Speed is >= 0 and < 10000);
}
