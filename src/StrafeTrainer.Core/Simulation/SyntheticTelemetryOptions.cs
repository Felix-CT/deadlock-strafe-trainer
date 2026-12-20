namespace StrafeTrainer.Core.Simulation;

/// <summary>Real-world flaws to add when turning simulated ticks into telemetry readings.</summary>
public sealed record SyntheticTelemetryOptions
{
    /// <summary>Rendered frames per second; one reading per frame.</summary>
    public double FrameRate { get; init; } = 120.0;

    /// <summary>
    /// Maximum random shift of each frame time in seconds (uniform ±). Must be less than half a
    /// frame so timestamps stay in order.
    /// </summary>
    public double FrameJitterSeconds { get; init; }

    /// <summary>How far the displayed state lags behind the frame timestamp, in seconds.</summary>
    public double LatencySeconds { get; init; }

    /// <summary>
    /// How far the displayed view yaw runs ahead of the displayed position and velocity, in
    /// seconds. Models a yaw that updates every frame while movement updates per tick.
    /// </summary>
    public double YawLeadSeconds { get; init; }

    /// <summary>
    /// Whether the displayed state is interpolated between ticks (<see langword="true"/>) or held
    /// at the last completed tick.
    /// </summary>
    public bool InterpolateTicks { get; init; } = true;

    /// <summary>Decimal places to round displayed numbers to; <see langword="null"/> disables rounding.</summary>
    public int? DecimalPlaces { get; init; } = 2;

    /// <summary>How velocity is reported.</summary>
    public VelocityReadout Velocity { get; init; } = VelocityReadout.Vector;

    /// <summary>
    /// When set, the reported position is the third-person camera rather than the player origin.
    /// </summary>
    public CameraOffset? Camera { get; init; }

    /// <summary>Seed for the jitter random number generator, for reproducible output.</summary>
    public int Seed { get; init; } = 1;
}
