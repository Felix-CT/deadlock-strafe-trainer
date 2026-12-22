namespace StrafeTrainer.Core.Physics;

/// <summary>
/// Deadlock's air-control cap: the most speed that air acceleration can build up along the wish
/// direction, as a function of current horizontal speed.
/// </summary>
/// <remarks>
/// The game exposes the two caps as <c>citadel_aircontrol_speed_slow</c> (80) and
/// <c>citadel_aircontrol_speed_fast</c> (50). Violet practice turns support a blend from 600 to
/// 800 horizontal u/s. Built-in profiles opt into it; zero <see cref="BlendWidth"/> keeps a step.
/// </remarks>
public sealed record AirControlCurve
{
    /// <summary>Cap in u/s at low horizontal speed (<c>citadel_aircontrol_speed_slow</c>).</summary>
    public double SlowCap { get; init; } = 80.0;

    /// <summary>Cap in u/s at high horizontal speed (<c>citadel_aircontrol_speed_fast</c>).</summary>
    public double FastCap { get; init; } = 50.0;

    /// <summary>Horizontal speed in u/s where the cap switches from slow to fast (centre of any blend).</summary>
    public double ThresholdSpeed { get; init; } = 700.0;

    /// <summary>
    /// Width in u/s of a linear blend centred on <see cref="ThresholdSpeed"/>.
    /// 0 means a hard step: speeds below the threshold use the slow cap, others the fast cap.
    /// </summary>
    public double BlendWidth { get; init; }

    /// <summary>Gets the cap for a horizontal speed.</summary>
    /// <param name="horizontalSpeed">Horizontal speed in u/s before the tick's acceleration.</param>
    /// <returns>The cap in u/s.</returns>
    public double CapAt(double horizontalSpeed)
    {
        if (BlendWidth <= 0.0)
        {
            return horizontalSpeed < ThresholdSpeed ? SlowCap : FastCap;
        }

        var start = ThresholdSpeed - (BlendWidth / 2.0);
        var t = Math.Clamp((horizontalSpeed - start) / BlendWidth, 0.0, 1.0);
        return SlowCap + ((FastCap - SlowCap) * t);
    }
}
