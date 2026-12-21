namespace StrafeTrainer.Core.Telemetry;

/// <summary>What the most recent movement history supports, not a game movement flag.</summary>
public enum MovementState
{
    /// <summary>Missing, discontinuous or inconclusive movement evidence.</summary>
    NoData,

    /// <summary>Height is flat, including standing still, walking and sliding.</summary>
    GroundedOrSliding,

    /// <summary>A sudden velocity change or an unusually strong launch interrupted the arc.</summary>
    Impulse,

    /// <summary>Vertical motion is consistent with the selected profile's gravity.</summary>
    Airborne,
}
