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
        var delta = new Vector3D(X - previous.X, Y - previous.Y, Z - previous.Z);
        if (Sequence != previous.Sequence + 1 || Time <= previous.Time || Time - previous.Time > 0.05
            || delta.Horizontal.Length < 2 || Speed <= 0)
        {
            velocity = default;
            return false;
        }

        velocity = delta.Horizontal * (Speed / delta.Length);
        return true;
    }
}
