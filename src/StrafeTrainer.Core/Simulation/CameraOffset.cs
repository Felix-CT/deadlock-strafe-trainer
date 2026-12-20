namespace StrafeTrainer.Core.Simulation;

/// <summary>
/// Third-person camera offset from the player origin, in the player's yaw frame.
/// </summary>
/// <param name="Forward">Offset along the view direction (negative is behind the hero).</param>
/// <param name="Right">Offset to the right of the view direction (negative is left).</param>
/// <param name="Up">Vertical offset.</param>
public readonly record struct CameraOffset(double Forward, double Right, double Up);
