using StrafeTrainer.Core.Geometry;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>Separates flat travel, gravity-driven flight and abrupt velocity changes.</summary>
internal sealed class MovementStateClassifier(double gravity)
{
    private Vector3D? _lastVelocity;
    private double _lastVelocityTime;
    private double _impulseUntil;

    internal void Reset(bool newStream)
    {
        _lastVelocity = null;
        // Losing a glyph must not make an already detected second launch safe to grade.
        if (newStream)
        {
            _impulseUntil = 0;
        }
    }

    internal MovementState Update(MotionHistory history)
    {
        var current = history[0];
        var time = current.Timestamp;
        if (HasImpulse(history))
        {
            history.Clear();
            history.Add(current);
            _impulseUntil = Math.Max(_impulseUntil, time + 0.090);
            return MovementState.Impulse;
        }

        if (history.Duration >= 0.045 && IsLevel(history))
        {
            _impulseUntil = 0;
            return MovementState.GroundedOrSliding;
        }

        if (time < _impulseUntil)
        {
            return MovementState.Impulse;
        }

        // Compare two disjoint velocity windows rather than differentiating adjacent rounded Z values.
        if (gravity <= 0 || history.Duration < 0.090 || history.VelocityAt(0.075, 0.030) is not { } first
            || history.VelocityAt(0.015, 0.030) is not { } last)
        {
            return MovementState.NoData;
        }

        var fall = gravity * 0.060;
        return Math.Abs(first.Z - last.Z - fall) <= 0.20 * fall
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
            if (v.Z > 350)
            {
                // The controlled double jumps stayed airborne for about 1.3 s after launch.
                _impulseUntil = current.Timestamp + 1.5;
            }

            if (_lastVelocity is { } last)
            {
                var change = v - last;
                jump |= change.Length > 55 + 1200 * (current.Timestamp - _lastVelocityTime);
                if (change.Horizontal.Length > 130)
                {
                    _impulseUntil = Math.Max(_impulseUntil, current.Timestamp + 1);
                }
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
