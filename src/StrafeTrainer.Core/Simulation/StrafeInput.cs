using StrafeTrainer.Core.Input;

namespace StrafeTrainer.Core.Simulation;

/// <summary>The player's input for one simulated tick.</summary>
/// <param name="ViewYawDegrees">View yaw in degrees during the tick.</param>
/// <param name="Keys">Movement keys held during the tick.</param>
public readonly record struct StrafeInput(double ViewYawDegrees, MovementKeys Keys);
