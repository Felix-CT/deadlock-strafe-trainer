namespace StrafeTrainer.Core.Physics;

/// <summary>How much a <see cref="HeroProfile"/>'s constants can be trusted.</summary>
public enum ProfileConfidence
{
    /// <summary>Some constants are educated guesses that have not been checked in game.</summary>
    Hypothesis,

    /// <summary>Constants come from community sources (wiki, videos, convar dumps) but were not measured.</summary>
    Community,

    /// <summary>Constants were fitted from in-game calibration logs for the stated game build.</summary>
    Calibrated,
}
