using System.Text.Json.Serialization;

namespace StrafeTrainer.Core.Physics;

/// <summary>
/// Movement constants for one hero (or the default for all heroes), versioned so that
/// profiles can be re-validated after game patches.
/// </summary>
/// <remarks>
/// See <c>docs/mechanics.md</c> for the meaning and sources of every constant. Profiles are
/// stored as JSON with <see cref="HeroProfileJson"/>.
/// </remarks>
public sealed record HeroProfile
{
    /// <summary>The JSON schema version written by this build.</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>Schema version of the serialized profile.</summary>
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>Hero name, or <c>"Default"</c> for the profile shared by most heroes.</summary>
    public required string Hero { get; init; }

    /// <summary>Game build the constants were taken from or measured on, if known.</summary>
    public string? GameBuild { get; init; }

    /// <summary>Date the constants were measured or last checked, if known.</summary>
    public DateOnly? CheckedOn { get; init; }

    /// <summary>Free-text description of where the constants come from.</summary>
    public string Source { get; init; } = string.Empty;

    /// <summary>How much the constants can be trusted.</summary>
    public ProfileConfidence Confidence { get; init; } = ProfileConfidence.Hypothesis;

    /// <summary>Server simulation rate in ticks per second (64 since the 2025-02-25 patch).</summary>
    public double TickRate { get; init; } = 64.0;

    /// <summary>Base air-control cap curve, before <see cref="AirControlMultiplier"/>.</summary>
    public AirControlCurve AirControl { get; init; } = new();

    /// <summary>Multiplier applied to the cap values (for example Celeste ×1.44).</summary>
    public double AirControlMultiplier { get; init; } = 1.0;

    /// <summary>
    /// Slow-speed air-acceleration budget in u/s² (Source: <c>sv_airaccelerate × wishspeed</c>), before
    /// <see cref="AirAccelerationMultiplier"/>. The initializer preserves the schema v1 fallback
    /// for files omitting this field; <see cref="HeroProfiles.Default"/> sets the current estimate.
    /// </summary>
    public double AirAcceleration { get; init; } = 3000.0;

    /// <summary>
    /// Scale the budget with the base cap relative to its slow value. Omitted in older profiles,
    /// which use constant acceleration even when their cap varies.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ScaleAccelerationWithCap { get; init; }

    /// <summary>Multiplier applied to <see cref="AirAcceleration"/> (for example Celeste ×1.10).</summary>
    public double AirAccelerationMultiplier { get; init; } = 1.0;

    /// <summary>
    /// Whether <see cref="AirAcceleration"/> was fitted from calibration data. When
    /// <see langword="false"/>, outputs that depend on it (optimal angle, speed-loss edge,
    /// yaw-rate hints) must be shown as uncalibrated. Zone edges between lockout and the sweet
    /// spot do not depend on it.
    /// </summary>
    public bool IsAccelerationCalibrated { get; init; }

    /// <summary>
    /// Placeholder proportional air drag per second (speed is multiplied by <c>1 − drag·dt</c>
    /// each tick). The real form of <c>citadel_air_drag_min</c> is unknown, so the default is 0.
    /// </summary>
    public double AirDragPerSecond { get; init; }

    /// <summary>World gravity in u/s² (<c>sv_gravity</c>).</summary>
    public double Gravity { get; init; } = 800.0;

    /// <summary>Hero gravity multiplier (for example Celeste ×0.75).</summary>
    public double GravityScale { get; init; } = 1.0;

    /// <summary>Duration of one tick in seconds.</summary>
    [JsonIgnore]
    public double TickInterval => 1.0 / TickRate;

    /// <summary>Slow-speed budget in u/s per tick, including the acceleration multiplier.</summary>
    [JsonIgnore]
    public double AccelPerTick => AirAcceleration * AirAccelerationMultiplier / TickRate;

    /// <summary>Effective downward acceleration in u/s² while airborne.</summary>
    [JsonIgnore]
    public double EffectiveGravity => Gravity * GravityScale;

    /// <summary>Gets the effective air-control cap <c>C</c> for a horizontal speed.</summary>
    /// <param name="horizontalSpeed">Horizontal speed in u/s before the tick's acceleration.</param>
    /// <returns>The cap in u/s, including the hero multiplier.</returns>
    public double CapAt(double horizontalSpeed) => AirControl.CapAt(horizontalSpeed) * AirControlMultiplier;

    /// <summary>Gets the acceleration budget <c>A</c> for the horizontal speed before this tick.</summary>
    /// <param name="horizontalSpeed">Pre-step XY speed in u/s.</param>
    /// <returns>Speed available along the wish direction in u/s, before the projection limit.</returns>
    public double AccelPerTickAt(double horizontalSpeed) => BudgetForBaseCap(AirControl.CapAt(horizontalSpeed));

    internal double MaxAccelPerTick => BudgetForBaseCap(Math.Max(AirControl.SlowCap, AirControl.FastCap));

    // Cap-only boosts and the hero's acceleration multiplier are independent.
    private double BudgetForBaseCap(double cap) =>
        ScaleAccelerationWithCap ? AccelPerTick * (cap / AirControl.SlowCap) : AccelPerTick;

    /// <summary>
    /// Returns a copy with the air-control cap multiplied, for temporary boosts such as the
    /// reported +30% after a dash-jump (<see cref="HeroProfiles.DashJumpAirControlBoost"/>).
    /// </summary>
    /// <param name="factor">Multiplier to apply on top of <see cref="AirControlMultiplier"/>.</param>
    /// <returns>The boosted profile.</returns>
    public HeroProfile WithAirControlBoost(double factor) =>
        this with { AirControlMultiplier = AirControlMultiplier * factor };

    /// <summary>
    /// Returns a copy with both the air-control cap and the air acceleration multiplied, as for the
    /// measured dash-jump boost (<see cref="HeroProfiles.DashJumpAirControlBoost"/>). In Source-style
    /// movement acceleration scales with the capped wish speed, so a raised cap also raises the budget.
    /// </summary>
    /// <param name="factor">Multiplier applied to both <see cref="AirControlMultiplier"/> and <see cref="AirAccelerationMultiplier"/>.</param>
    /// <returns>The boosted profile.</returns>
    public HeroProfile WithAirMovementBoost(double factor) => this with
    {
        AirControlMultiplier = AirControlMultiplier * factor,
        AirAccelerationMultiplier = AirAccelerationMultiplier * factor,
    };

    /// <summary>Checks that every constant is finite and in range.</summary>
    /// <exception cref="InvalidDataException">A constant is missing or out of range.</exception>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Hero))
        {
            throw new InvalidDataException("Hero name is required.");
        }

        RequirePositive(TickRate, nameof(TickRate));
        RequirePositive(AirControl.SlowCap, $"{nameof(AirControl)}.{nameof(AirControlCurve.SlowCap)}");
        RequirePositive(AirControl.FastCap, $"{nameof(AirControl)}.{nameof(AirControlCurve.FastCap)}");
        RequireNonNegative(AirControl.ThresholdSpeed, $"{nameof(AirControl)}.{nameof(AirControlCurve.ThresholdSpeed)}");
        RequireNonNegative(AirControl.BlendWidth, $"{nameof(AirControl)}.{nameof(AirControlCurve.BlendWidth)}");
        RequirePositive(AirControlMultiplier, nameof(AirControlMultiplier));
        RequireNonNegative(AirAcceleration, nameof(AirAcceleration));
        RequirePositive(AirAccelerationMultiplier, nameof(AirAccelerationMultiplier));
        RequireNonNegative(AirDragPerSecond, nameof(AirDragPerSecond));
        RequireNonNegative(Gravity, nameof(Gravity));
        RequireNonNegative(GravityScale, nameof(GravityScale));
    }

    private static void RequirePositive(double value, string name)
    {
        if (!double.IsFinite(value) || value <= 0.0)
        {
            throw new InvalidDataException($"{name} must be a finite number greater than 0 (was {value}).");
        }
    }

    private static void RequireNonNegative(double value, string name)
    {
        if (!double.IsFinite(value) || value < 0.0)
        {
            throw new InvalidDataException($"{name} must be a finite number of at least 0 (was {value}).");
        }
    }
}
