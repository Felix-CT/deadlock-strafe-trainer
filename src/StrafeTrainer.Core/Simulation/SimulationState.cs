using StrafeTrainer.Core.Geometry;

namespace StrafeTrainer.Core.Simulation;

/// <summary>Snapshot of the simulated player at a tick boundary.</summary>
/// <param name="Tick">Number of ticks simulated so far.</param>
/// <param name="Time">Simulation time in seconds (<c>Tick × tick interval</c>).</param>
/// <param name="Position">Player origin.</param>
/// <param name="Velocity">Horizontal velocity.</param>
/// <param name="VerticalVelocity">Vertical velocity (positive is up).</param>
/// <param name="ViewYawDegrees">View yaw of the most recent input.</param>
public readonly record struct SimulationState(
    int Tick,
    double Time,
    Vector3D Position,
    Vector2D Velocity,
    double VerticalVelocity,
    double ViewYawDegrees)
{
    /// <summary>Horizontal speed.</summary>
    public double Speed => Velocity.Length;

    /// <summary>Full 3D velocity.</summary>
    public Vector3D Velocity3D => Vector3D.FromHorizontal(Velocity, VerticalVelocity);
}
