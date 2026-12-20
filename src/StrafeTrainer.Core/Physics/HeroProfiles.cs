namespace StrafeTrainer.Core.Physics;

/// <summary>Built-in hero profiles.</summary>
/// <remarks>
/// Every hero uses <see cref="Default"/> except Celeste, whose air control, air acceleration and
/// gravity differ (deadlock.wiki). Calibrated profiles loaded from JSON should replace these.
/// </remarks>
public static class HeroProfiles
{
    /// <summary>
    /// Reported temporary air-control multiplier after a dash-jump (unverified). Apply it with
    /// <see cref="HeroProfile.WithAirControlBoost"/>.
    /// </summary>
    public const double DashJumpAirControlBoost = 1.3;

    /// <summary>
    /// Profile shared by all heroes without special air movement. The caps come from the convar
    /// dump; the threshold speed and the acceleration budget are unverified.
    /// </summary>
    public static HeroProfile Default { get; } = new()
    {
        Hero = "Default",
        Source = "Convars citadel_aircontrol_speed_slow/fast, sv_airaccelerate, sv_gravity; "
            + "threshold speed from community videos; acceleration budget assumes sv_airaccelerate 10 × wishspeed 300.",
        Confidence = ProfileConfidence.Hypothesis,
    };

    /// <summary>
    /// Celeste: ×1.44 air control, ×1.10 air acceleration and ×0.75 gravity (deadlock.wiki).
    /// Assumes the air-control multiplier scales both caps but not the threshold speed.
    /// </summary>
    public static HeroProfile Celeste { get; } = Default with
    {
        Hero = "Celeste",
        Source = "Default profile with deadlock.wiki multipliers: air control ×1.44, air acceleration ×1.10, gravity ×0.75.",
        AirControlMultiplier = 1.44,
        AirAccelerationMultiplier = 1.10,
        GravityScale = 0.75,
    };

    /// <summary>Gets the built-in profile for a hero name (case-insensitive).</summary>
    /// <param name="hero">The hero name.</param>
    /// <returns><see cref="Celeste"/> for Celeste, otherwise <see cref="Default"/>.</returns>
    public static HeroProfile ForHero(string hero) =>
        string.Equals(hero?.Trim(), Celeste.Hero, StringComparison.OrdinalIgnoreCase) ? Celeste : Default;
}
