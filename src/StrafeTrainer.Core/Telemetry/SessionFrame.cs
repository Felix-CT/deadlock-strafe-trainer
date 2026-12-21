using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>One accepted practice frame. Sequence gaps preserve rejected reads.</summary>
/// <param name="Sequence">One-based capture index.</param>
/// <param name="Time">Windows frame timestamp in seconds.</param>
/// <param name="X">Player X coordinate.</param>
/// <param name="Y">Player Y coordinate.</param>
/// <param name="Z">Player height.</param>
/// <param name="Yaw">Wrapped reported yaw in degrees.</param>
/// <param name="Speed">First speed field, including vertical motion.</param>
/// <param name="HeldSpeed">Parenthesized speed field.</param>
/// <param name="Confidence">Weakest glyph match, not a probability.</param>
/// <param name="Keys">Active movement directions.</param>
/// <param name="InputTime">Performance-counter time of the input sample, in seconds.</param>
public sealed record SessionFrame(int Sequence, double Time, double X, double Y, double Z, double Yaw,
    double Speed, double HeldSpeed, double Confidence, MovementKeys Keys, double InputTime)
{
    /// <summary>Input timing was unstable or no aligned historical observation was available.</summary>
    public bool InputUncertain { get; init; }

    /// <summary>Reconstructs the captured scalar reading without inventing a velocity vector.</summary>
    public MovementSample ToSample() => new(Time, new Vector3D(X, Y, Z), Yaw, null, Speed)
    {
        ParenthesizedSpeed = HeldSpeed,
    };

    /// <summary>Estimates horizontal motion from adjacent readings, not a pre-tick strafe verdict.</summary>
    public bool TryGetMotion(SessionFrame previous, out Vector2D velocity)
    {
        if (Sequence != previous.Sequence + 1 || Time <= previous.Time || Time - previous.Time > 0.05)
        {
            velocity = default;
            return false;
        }

        return TryProject(previous, out velocity);
    }

    /// <summary>
    /// Estimates motion at the last replay frame. If one frame moves too little, extend the
    /// baseline up to 20 ms through consecutive readings with stable controls.
    /// </summary>
    public static bool TryGetReplayMotion(ReadOnlySpan<SessionFrame> history, out Vector2D velocity)
    {
        velocity = default;
        if (history.Length < 2)
        {
            return false;
        }

        var current = history[^1];
        var previous = history[^2];
        if (current.TryGetMotion(previous, out velocity))
        {
            return true;
        }

        // A repeated HUD position isn't a new direction, even if older frames moved.
        if (current.InputUncertain || current.Speed <= 0 || (current.X == previous.X && current.Y == previous.Y))
        {
            return false;
        }

        for (var i = history.Length - 2; i >= 0; i--)
        {
            var start = history[i];
            var next = history[i + 1];
            if (start.Sequence + 1 != next.Sequence || start.Time >= next.Time || current.Time - start.Time > 0.020
                || start.InputUncertain || start.Keys != current.Keys || start.Speed <= 0)
            {
                return false;
            }

            if (current.TryProject(start, out velocity))
            {
                return true;
            }
        }

        return false;
    }

    private bool TryProject(SessionFrame previous, out Vector2D velocity)
    {
        var delta = new Vector3D(X - previous.X, Y - previous.Y, Z - previous.Z);
        if (delta.Horizontal.Length < 2 || Speed <= 0)
        {
            velocity = default;
            return false;
        }

        velocity = delta.Horizontal * (Speed / delta.Length);
        return true;
    }
}
