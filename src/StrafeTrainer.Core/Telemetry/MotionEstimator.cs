using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>Pairs command yaw with earlier velocity using only the current and past readings.</summary>
public sealed class MotionEstimator
{
    private readonly MotionHistory _history = new();
    private readonly MovementStateClassifier _classifier;
    private readonly double _tick;
    private readonly double? _yawLead;
    private int _sequence;
    private MovementKeys _keys;
    private double _stableSince;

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
        _classifier = new MovementStateClassifier(profile.EffectiveGravity);
    }

    /// <summary>Forgets all readings and impulses, for example when a capture ends.</summary>
    public void Reset() => ClearHistory(newStream: true);

    private void ClearHistory(bool newStream)
    {
        _history.Clear();
        _classifier.Reset(newStream);
        _sequence = 0;
    }

    /// <summary>Processes a recorded frame in capture order, preserving its input clock and gaps.</summary>
    public MotionEstimate Update(SessionFrame frame) => Update(frame.Sequence, frame.ToSample(),
        new InputSample(frame.InputTime, frame.Keys, frame.InputUncertain), frame.Confidence);

    /// <summary>Processes one accepted reading and its matched input. Sequence counts all capture attempts.</summary>
    public MotionEstimate Update(int sequence, MovementSample sample, InputSample input, double confidence)
    {
        var time = sample.Timestamp;
        var empty = new MotionEstimate(time, MovementState.NoData, input.Keys, true, null, null, 0, 0, 0);
        if (sequence < 1 || confidence is not (>= 0.65 and <= 1) || !IsValid(sample))
        {
            ClearHistory(newStream: false);
            return empty;
        }

        if (_history.Count != 0)
        {
            var previous = _history[0];
            if (sequence != _sequence + 1 || time <= previous.Timestamp || time > previous.Timestamp + 0.050
                || sample.Velocity.HasValue != previous.Velocity.HasValue
                || Math.Abs(Angles.Difference(previous.ViewYawDegrees, sample.ViewYawDegrees)) > 20)
            {
                ClearHistory(newStream: time <= previous.Timestamp || sequence <= _sequence);
            }
        }

        var uncertain = input.Uncertain || time - input.Time is not (>= 0 and <= 0.010);
        if (_history.Count == 0 || uncertain || input.Keys != _keys)
        {
            _stableSince = time;
        }

        _keys = input.Keys;
        _sequence = sequence;
        _history.Add(sample);
        var state = _classifier.Update(_history);
        if (state != MovementState.Airborne)
        {
            return empty with { State = state, InputUncertain = uncertain };
        }

        if (sample.Velocity is null && sample.Position == _history[1].Position)
        {
            return empty;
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
        var estimate = empty with
        {
            State = state,
            PreStepVelocity = horizontal,
            InputUncertain = uncertain || time - _stableSince < baseline,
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

    private static bool IsValid(MovementSample sample) =>
        double.IsFinite(sample.Timestamp) && sample.Timestamp >= 0 && double.IsFinite(sample.ViewYawDegrees)
        && double.IsFinite(sample.Position.Length)
        && (sample.Velocity is { } v ? double.IsFinite(v.Length) : sample.Speed is >= 0 and < 10000);
}
