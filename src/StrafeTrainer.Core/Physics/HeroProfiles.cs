namespace StrafeTrainer.Core.Physics;

/// <summary>Built-in hero profiles.</summary>
/// <remarks>
/// Violet supplies the provisional ordinary-speed estimate. Celeste applies community multipliers;
/// all other heroes use the default extrapolation.
/// </remarks>
public static class HeroProfiles
{
    /// <summary>
    /// Reported temporary air-control multiplier after a dash-jump (unverified). Apply it with
    /// <see cref="HeroProfile.WithAirControlBoost"/>.
    /// </summary>
    public const double DashJumpAirControlBoost = 1.3;

    /// <summary>
    /// Provisional estimate for heroes without special air movement. The acceleration was
    /// measured only on Violet at ordinary speeds, not across the fast-cap transition.
    /// </summary>
    public static HeroProfile Default { get; } = new()
    {
        Hero = "Default",
        AirAcceleration = 800,
        Source = "Provisional for untested heroes. Violet practice logs at 200-430 u/s support "
            + "12.5 u/s per tick at 64 Hz and a slow cap of 80. Fast cap and transition unverified.",
        Confidence = ProfileConfidence.Hypothesis,
    };

    /// <summary>Measured hero and patch for the default estimate; not a full-speed calibration.</summary>
    public static HeroProfile Violet { get; } = Default with
    {
        Hero = "Violet",
        GameBuild = "Street Brawl Hotfix - 12-19-2026",
        CheckedOn = new DateOnly(2026, 12, 20),
        Source = "Two normal-settings practice runs without items. Ordinary-speed estimate only; "
            + "high speeds, temporary boosts and drag remain provisional.",
    };

    /// <summary>
    /// Celeste: ×1.44 air control, ×1.10 air acceleration and ×0.75 gravity (deadlock.wiki).
    /// Assumes the air-control multiplier scales both caps but not the threshold speed.
    /// </summary>
    public static HeroProfile Celeste { get; } = Default with
    {
        Hero = "Celeste",
        Source = "Provisional Violet baseline with untested deadlock.wiki multipliers: air control ×1.44, air acceleration ×1.10, gravity ×0.75.",
        AirControlMultiplier = 1.44,
        AirAccelerationMultiplier = 1.10,
        GravityScale = 0.75,
    };

    /// <summary>Gets the built-in profile for a hero name (case-insensitive).</summary>
    /// <param name="hero">The hero name.</param>
    /// <returns>The named profile when available, otherwise <see cref="Default"/>.</returns>
    public static HeroProfile ForHero(string hero)
    {
        var name = hero?.Trim();
        if (string.Equals(name, Violet.Hero, StringComparison.OrdinalIgnoreCase))
        {
            return Violet;
        }

        return string.Equals(name, Celeste.Hero, StringComparison.OrdinalIgnoreCase) ? Celeste : Default;
    }
}
