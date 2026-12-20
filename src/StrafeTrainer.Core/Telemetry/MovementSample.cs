using StrafeTrainer.Core.Geometry;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>
/// One reading of the player's movement telemetry, as shown on a single rendered frame
/// (for example the <c>cl_showpos</c> text).
/// </summary>
/// <remarks>
/// Deadlock reports two scalars, not vector components. Only the first follows current 3D speed.
/// </remarks>
/// <param name="Timestamp">Capture time in seconds on a monotonic clock.</param>
/// <param name="Position">Reported position (player origin, or the camera in third person).</param>
/// <param name="ViewYawDegrees">Reported view yaw in degrees.</param>
/// <param name="Velocity">Reported velocity vector, when the readout includes components.</param>
/// <param name="Speed">Reported scalar speed (3D length), when the readout includes it.</param>
public sealed record MovementSample(
    double Timestamp,
    Vector3D Position,
    double ViewYawDegrees,
    Vector3D? Velocity,
    double? Speed)
{
    /// <summary>Parenthesized HUD value. It can persist after stopping; never use it as current speed.</summary>
    public double? ParenthesizedSpeed { get; init; }
}
