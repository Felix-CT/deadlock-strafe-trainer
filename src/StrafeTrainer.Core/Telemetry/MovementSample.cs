using StrafeTrainer.Core.Geometry;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>
/// One reading of the player's movement telemetry, as shown on a single rendered frame
/// (for example the <c>cl_showpos</c> text).
/// </summary>
/// <remarks>
/// Deadlock's exact <c>cl_showpos</c> format is not known yet: it may print velocity as a vector
/// or only as a scalar speed, so both are optional.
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
    double? Speed);
