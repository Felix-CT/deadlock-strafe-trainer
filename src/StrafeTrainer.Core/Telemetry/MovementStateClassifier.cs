using StrafeTrainer.Core.Geometry;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>Separates flat travel, gravity-driven flight and abrupt velocity changes.</summary>
/// <remarks>
/// An abrupt change (a jump, double jump, landing or dash) clears the history, so flight is only
/// reported again after a fresh <see cref="WindowSeconds"/> of evidence that follows a gravity arc,
/// rising or falling, with a horizontal speed change that air control alone can explain. Sustained
/// lifts and slopes never pass that test, so they stay ungraded.
/// </remarks>
/// <param name="gravity">Effective gravity in units per second squared.</param>
/// <param name="airAcceleration">Largest horizontal speed change per second that air control can apply.</param>
internal sealed class MovementStateClassifier(double gravity, double airAcceleration)
{
    /// <summary>History needed to compare the two vertical velocity windows.</summary>
    internal const double WindowSeconds = 0.090;

    private Vector3D? _lastVelocity;
    private double _lastVelocityTime;

    internal void Reset() => _lastVelocity = null;

    internal MovementState Update(MotionHistory history)
    {
        var current = history[0];
        if (HasImpulse(history))
        {
            history.Clear();
            history.Add(current);
            return MovementState.Impulse;
        }

        if (history.Duration >= 0.045 && IsLevel(history))
        {
            return MovementState.GroundedOrSliding;
        }

        // Compare two disjoint velocity windows rather than differentiating adjacent rounded Z values.
        if (gravity <= 0 || history.Duration < WindowSeconds || history.VelocityAt(0.075, 0.030) is not { } first
            || history.VelocityAt(0.015, 0.030) is not { } last)
        {
            return MovementState.NoData;
        }

        var fall = gravity * 0.060;
        var speedChange = Math.Abs(last.Horizontal.Length - first.Horizontal.Length);
        // Double the air-control limit plus reading noise: drag and the cap are not calibrated, but a
        // dash ending or a launch pad easing off changes speed far faster.
        var horizontalLimit = 2 * airAcceleration * 0.060 + 20;
        return Math.Abs(first.Z - last.Z - fall) <= 0.20 * fall && speedChange <= horizontalLimit
            ? MovementState.Airborne : MovementState.NoData;
    }

    private bool HasImpulse(MotionHistory history)
    {
        var current = history[0];
        var velocity = current.Velocity;
        var jump = false;
        if (history.Count >= 2 && velocity is null)
        {
            var previous = history[1];
            var delta = current.Position - previous.Position;
            jump = Math.Abs(current.Speed!.Value - previous.Speed!.Value) > 50;
            if (delta.Length >= 0.5)
            {
                velocity = delta * (current.Speed.Value / delta.Length);
            }
        }

        if (velocity is { } v)
        {
            if (_lastVelocity is { } last)
            {
                jump |= (v - last).Length > 55 + 1200 * (current.Timestamp - _lastVelocityTime);
            }

            _lastVelocity = v;
            _lastVelocityTime = current.Timestamp;
        }

        return jump;
    }

    private static bool IsLevel(MotionHistory history)
    {
        var height = history[0].Position.Z;
        for (var i = 1; i < history.Count; i++)
        {
            if (Math.Abs(history[i].Position.Z - height) > 0.05)
            {
                return false;
            }

            if (history[0].Timestamp - history[i].Timestamp >= 0.045)
            {
                return true;
            }
        }

        return false;
    }
}