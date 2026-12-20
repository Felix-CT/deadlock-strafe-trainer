using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Simulation;

/// <summary>A synthetic telemetry reading together with the ground truth it came from.</summary>
/// <param name="Reading">The reading as the trainer would see it.</param>
/// <param name="StateTime">Simulation time of the displayed movement state, in seconds.</param>
/// <param name="TrueTick">The simulated tick that contains <paramref name="StateTime"/>.</param>
public sealed record SyntheticSample(MovementSample Reading, double StateTime, SimulatedTick TrueTick);
