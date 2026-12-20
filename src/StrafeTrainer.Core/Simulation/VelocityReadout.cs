namespace StrafeTrainer.Core.Simulation;

/// <summary>How a synthetic telemetry readout reports velocity.</summary>
public enum VelocityReadout
{
    /// <summary>No velocity is reported; only position and yaw.</summary>
    None,

    /// <summary>Only the 3D speed is reported, like Source 1 <c>cl_showpos</c>.</summary>
    Scalar,

    /// <summary>The full 3D velocity vector is reported, like CS2 <c>cl_showpos</c>.</summary>
    Vector,
}
