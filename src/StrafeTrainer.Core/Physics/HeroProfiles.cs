namespace StrafeTrainer.Core.Physics;

/// <summary>Built-in hero profiles.</summary>
/// <remarks>
/// Violet supplies the provisional speed curve. Celeste applies community multipliers;
/// all other heroes use the default extrapolation.
/// </remarks>
public static class HeroProfiles
{
    /// <summary>
    /// Temporary air-movement multiplier after a dash-jump. Violet fixed-view trials settled at about
    /// 1.32 times the unboosted cap, and the early rise suggested a similar acceleration gain. Apply it
    /// with <see cref="HeroProfile.WithAirMovementBoost"/>.
    /// </summary>
    public const double DashJumpAirControlBoost = 1.3;

    /// <summary>Seconds after a dash-jump takeoff during which the boost was still observed.</summary>
    public const double DashJumpBoostSeconds = 0.25;

    /// <summary>Seconds after a dash-jump takeoff by which the boost had always ended.</summary>
    public const double DashJumpBoostMaxSeconds = 0.30;

    /// <summary>
    /// Provisional estimate for heroes without special air movement. Both the cap and budget
    /// fall as horizontal speed rises from 600 to 800 u/s.
    /// </summary>
    public static HeroProfile Default { get; } = new()
    {
        Hero = "Default",
        AirControl = new AirControlCurve { BlendWidth = 200 },
        AirAcceleration = 800,
        ScaleAccelerationWithCap = true,
        Source = "Provisional Violet estimate: base cap 80 to 50 across 600-800 horizontal u/s, "
            + "with acceleration of 10 times the base cap per second. Other heroes untested.",
        Confidence = ProfileConfidence.Hypothesis,
    };

    /// <summary>Measured hero and patch for the default estimate; not a full-speed calibration.</summary>
    public static HeroProfile Violet { get; } = Default with
    {
        Hero = "Violet",
        GameBuild = "Street Brawl Hotfix - 12-19-2026",
        CheckedOn = new DateOnly(2026, 12, 22),
        Source = "Normal-settings jumps and vent launches without items support a 600-800 u/s "
            + "cap blend and proportional acceleration. Fixed-view dash-jumps support a temporary "
            + "×1.3 boost for about 0.25-0.30 s after takeoff. Drag not modeled.",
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
