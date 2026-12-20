using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Core.Simulation;

/// <summary>Ground truth for one simulated tick.</summary>
/// <param name="Before">State at the start of the tick.</param>
/// <param name="After">State at the end of the tick.</param>
/// <param name="Input">Input applied during the tick.</param>
/// <param name="ThetaDegrees">
/// Signed angle from the start-of-tick velocity heading to the wish direction;
/// <see langword="null"/> when there was no movement input.
/// </param>
/// <param name="Zone">Zone of <paramref name="ThetaDegrees"/>; <see langword="null"/> without input.</param>
/// <param name="Cap">Air-control cap used for the tick.</param>
/// <param name="AccelPerTick">Acceleration budget used for the tick.</param>
public sealed record SimulatedTick(
    SimulationState Before,
    SimulationState After,
    StrafeInput Input,
    double? ThetaDegrees,
    StrafeZone? Zone,
    double Cap,
    double AccelPerTick)
{
    /// <summary>Horizontal speed gained during the tick (negative when lost).</summary>
    public double SpeedGain => After.Speed - Before.Speed;
}
