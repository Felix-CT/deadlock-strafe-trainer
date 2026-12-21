using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>Offline measurements from a possible normal-gravity, single-key airborne turn.</summary>
/// <param name="Time">Center frame time in seconds.</param>
/// <param name="Speed">Horizontal speed in u/s.</param>
/// <param name="Projection">Horizontal speed projected onto the displayed wish direction in u/s.</param>
/// <param name="HeadingRate">Velocity turn rate in degrees/s, positive toward the held side.</param>
/// <param name="YawRate">View turn rate in degrees/s, positive toward the held side.</param>
/// <param name="Acceleration">Estimated acceleration along the wish direction in u/s².</param>
/// <param name="SpeedRate">Rate of change of horizontal speed in u/s², including drag.</param>
public readonly record struct StrafeObservation(double Time, double Speed, double Projection,
    double HeadingRate, double YawRate, double Acceleration, double SpeedRate)
{
    /// <summary>
    /// Measures overlapping windows in a validated recording. Uses future samples; unsuitable
    /// for live verdicts. The gravity check selects candidates, not proof of ordinary flight.
    /// </summary>
    public static IEnumerable<StrafeObservation> Measure(IReadOnlyList<SessionFrame> frames)
    {
        for (var i = 0; i < frames.Count; i++)
        {
            var center = frames[i];
            if (center.Keys is not (MovementKeys.Left or MovementKeys.Right)
                || !WishDirection.TryGetWishYaw(center.Yaw, center.Keys, out var wish))
            {
                continue;
            }

            // Compare two short, centered displacement estimates roughly 86 ms apart.
            var before = Seek(frames, i, -0.043);
            var after = Seek(frames, i, 0.043);
            if (before < 0 || after >= frames.Count
                || !TryVelocity(frames, before, out var first, out var start, out _)
                || !TryVelocity(frames, after, out var last, out _, out var end)
                || !TryVelocity(frames, i, out var middle, out _, out _)
                || !IsContinuous(frames, start, end, center.Keys))
            {
                continue;
            }

            var dt = frames[after].Time - frames[before].Time;
            var gravity = (first.Z - last.Z) / dt;
            var horizontal = middle.Horizontal;
            var theta = Angles.Difference(horizontal.HeadingDegrees, wish);
            if (dt > 0.11 || gravity is < 675 or > 925 || Math.Abs((first.Z + last.Z) / 2 - middle.Z) > 12
                || horizontal.Length < 130 || Math.Abs(theta) is < 45 or > 120)
            {
                continue;
            }

            var turn = Angles.Difference(first.Horizontal.HeadingDegrees, last.Horizontal.HeadingDegrees) / dt;
            var yaw = Angles.Difference(frames[before].Yaw, frames[after].Yaw) / dt;
            var side = center.Keys == MovementKeys.Left ? 1 : -1;
            // The component perpendicular to velocity (speed * turn rate) excludes parallel drag.
            var acceleration = horizontal.Length * Angles.ToRadians(turn) / Math.Sin(Angles.ToRadians(theta));
            yield return new(center.Time, horizontal.Length, horizontal.Dot(Vector2D.FromYaw(wish)),
                side * turn, side * yaw, acceleration, (last.Horizontal.Length - first.Horizontal.Length) / dt);
        }
    }

    private static int Seek(IReadOnlyList<SessionFrame> frames, int i, double offset)
    {
        var target = frames[i].Time + offset;
        var step = Math.Sign(offset);
        while (i >= 0 && i < frames.Count && (target - frames[i].Time) * step > 0)
        {
            i += step;
        }

        return i;
    }

    internal static bool TryStableVelocity(IReadOnlyList<SessionFrame> frames, int i, out Vector3D velocity) =>
        TryVelocity(frames, i, out velocity, out var start, out var end)
        && IsContinuous(frames, start, end, frames[i].Keys);

    private static bool TryVelocity(IReadOnlyList<SessionFrame> frames, int i, out Vector3D velocity,
        out int start, out int end)
    {
        velocity = default;
        start = Seek(frames, i, -0.0135);
        end = Seek(frames, i, 0.0135);
        if (start < 0 || end >= frames.Count)
        {
            return false;
        }

        var a = frames[start];
        var b = frames[end];
        var dt = b.Time - a.Time;
        var delta = new Vector3D(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
        var speed = frames[i].Speed;
        if (dt > 0.049 || delta.Horizontal.Length < 2 || Math.Abs(delta.Length / dt - speed) > speed * 0.35)
        {
            return false;
        }

        velocity = delta * (speed / delta.Length);
        return true;
    }

    private static bool IsContinuous(IReadOnlyList<SessionFrame> frames, int start, int end, MovementKeys keys)
    {
        for (var i = start; i <= end; i++)
        {
            var frame = frames[i];
            if (frame.InputUncertain || frame.Keys != keys || frame.Confidence < 0.65 || frame.Speed <= 0)
            {
                return false;
            }

            if (i > start)
            {
                var previous = frames[i - 1];
                if (frame.Sequence != previous.Sequence + 1 || frame.Time - previous.Time > 0.022
                    || Math.Abs(frame.Speed - previous.Speed) > 50
                    || Math.Abs(Angles.Difference(previous.Yaw, frame.Yaw)) > 20)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
