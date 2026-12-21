using StrafeTrainer.Core.Geometry;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>Short, uninterrupted history indexed backwards from the latest HUD timestamp.</summary>
internal sealed class MotionHistory
{
    private readonly MovementSample[] _samples = new MovementSample[64];
    private int _next;

    internal int Count { get; private set; }
    internal MovementSample this[int back] => _samples[(_next - 1 - back + _samples.Length) % _samples.Length];
    internal double Duration => Count == 0 ? 0 : this[0].Timestamp - this[Count - 1].Timestamp;

    internal void Clear() => Count = 0;

    internal void Add(MovementSample sample)
    {
        _samples[_next] = sample;
        _next = (_next + 1) % _samples.Length;
        Count = Math.Min(Count + 1, _samples.Length);
    }

    internal (Vector3D Position, double Yaw, double? Speed, Vector3D? Velocity) At(double age)
    {
        // Compare ages just as Duration does: converting back to an absolute time can
        // round an exact window boundary to just before the oldest sample.
        var now = this[0].Timestamp;
        for (var i = 1; i < Count; i++)
        {
            var a = this[i];
            var olderAge = now - a.Timestamp;
            if (olderAge < age)
            {
                continue;
            }

            var b = this[i - 1];
            var newerAge = now - b.Timestamp;
            var fraction = (olderAge - age) / (olderAge - newerAge);
            return (Vector3D.Lerp(a.Position, b.Position, fraction),
                Angles.Lerp(a.ViewYawDegrees, b.ViewYawDegrees, fraction), a.Speed + fraction * (b.Speed - a.Speed),
                a.Velocity is { } va && b.Velocity is { } vb ? Vector3D.Lerp(va, vb, fraction) : null);
        }

        throw new ArgumentOutOfRangeException(nameof(age), "Cannot extrapolate outside the captured interval.");
    }

    internal Vector3D? VelocityAt(double age, double span)
    {
        var center = At(age);
        if (center.Velocity is { } velocity)
        {
            return velocity;
        }

        var delta = At(age - span / 2).Position - At(age + span / 2).Position;
        var distance = delta.Length;
        // Only use elapsed time as a plausibility check: capture jitter distorts distance / dt.
        if (center.Speed is not { } speed || distance < 0.1 || Math.Abs(distance / span - speed) > 0.5 * speed)
        {
            return null;
        }

        return delta * (speed / distance);
    }
}
