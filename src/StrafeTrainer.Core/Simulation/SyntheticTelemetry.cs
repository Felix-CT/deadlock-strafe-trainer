using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Simulation;

/// <summary>
/// Turns simulated ticks into per-frame telemetry readings with realistic flaws (frame rate,
/// jitter, latency, rounding, scalar-only velocity, third-person camera position), so that the
/// estimator can be tested against known ground truth.
/// </summary>
public static class SyntheticTelemetry
{
    /// <summary>Generates one reading per rendered frame over the simulated time span.</summary>
    /// <param name="ticks">Consecutive simulated ticks, for example from <see cref="AirStrafeSimulator.Run"/>.</param>
    /// <param name="options">Flaws to add; defaults to <see cref="SyntheticTelemetryOptions"/> defaults.</param>
    /// <returns>Readings in timestamp order, each paired with its ground truth.</returns>
    public static IReadOnlyList<SyntheticSample> Generate(
        IReadOnlyList<SimulatedTick> ticks, SyntheticTelemetryOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(ticks);
        options ??= new SyntheticTelemetryOptions();
        Validate(options);
        if (ticks.Count == 0)
        {
            return [];
        }

        var start = ticks[0].Before.Time;
        var end = ticks[^1].After.Time;
        var frameInterval = 1.0 / options.FrameRate;
        var random = new Random(options.Seed);
        var samples = new List<SyntheticSample>();

        for (var frame = 0; frame * frameInterval <= end - start; frame++)
        {
            var jitter = options.FrameJitterSeconds * ((random.NextDouble() * 2.0) - 1.0);
            var timestamp = start + options.LatencySeconds + (frame * frameInterval) + jitter;
            var stateTime = Math.Clamp(timestamp - options.LatencySeconds, start, end);
            var yawTime = Math.Clamp(stateTime + options.YawLeadSeconds, start, end);

            var (trueTick, position, velocity) = StateAt(ticks, stateTime, options.InterpolateTicks);
            var yaw = YawAt(ticks, yawTime, options.InterpolateTicks);
            if (options.Camera is { } camera)
            {
                position += CameraDisplacement(yaw, camera);
            }

            var reading = new MovementSample(
                timestamp,
                Round(position, options.DecimalPlaces),
                Round(yaw, options.DecimalPlaces),
                options.Velocity == VelocityReadout.Vector ? Round(velocity, options.DecimalPlaces) : null,
                options.Velocity == VelocityReadout.Scalar ? Round(velocity.Length, options.DecimalPlaces) : null);
            samples.Add(new SyntheticSample(reading, stateTime, trueTick));
        }

        return samples;
    }

    private static (SimulatedTick Tick, Vector3D Position, Vector3D Velocity) StateAt(
        IReadOnlyList<SimulatedTick> ticks, double time, bool interpolate)
    {
        var tick = TickAt(ticks, time, out var fraction);
        if (!interpolate)
        {
            var held = fraction >= 1.0 ? tick.After : tick.Before;
            return (tick, held.Position, held.Velocity3D);
        }

        return (
            tick,
            Vector3D.Lerp(tick.Before.Position, tick.After.Position, fraction),
            Vector3D.Lerp(tick.Before.Velocity3D, tick.After.Velocity3D, fraction));
    }

    private static double YawAt(IReadOnlyList<SimulatedTick> ticks, double time, bool interpolate)
    {
        var tick = TickAt(ticks, time, out var fraction);
        if (!interpolate)
        {
            return fraction >= 1.0 ? tick.After.ViewYawDegrees : tick.Before.ViewYawDegrees;
        }

        return Angles.Lerp(tick.Before.ViewYawDegrees, tick.After.ViewYawDegrees, fraction);
    }

    private static SimulatedTick TickAt(IReadOnlyList<SimulatedTick> ticks, double time, out double fraction)
    {
        var start = ticks[0].Before.Time;
        var tickInterval = ticks[0].After.Time - ticks[0].Before.Time;
        var index = Math.Clamp((int)Math.Floor((time - start) / tickInterval), 0, ticks.Count - 1);
        var tick = ticks[index];
        fraction = Math.Clamp((time - tick.Before.Time) / tickInterval, 0.0, 1.0);
        return tick;
    }

    private static Vector3D CameraDisplacement(double yawDegrees, CameraOffset camera)
    {
        var forward = Vector2D.FromYaw(yawDegrees);
        var right = new Vector2D(forward.Y, -forward.X);
        var horizontal = (forward * camera.Forward) + (right * camera.Right);
        return Vector3D.FromHorizontal(horizontal, camera.Up);
    }

    private static double Round(double value, int? decimals) =>
        decimals is { } places ? Math.Round(value, places, MidpointRounding.AwayFromZero) : value;

    private static Vector3D Round(Vector3D value, int? decimals) =>
        new(Round(value.X, decimals), Round(value.Y, decimals), Round(value.Z, decimals));

    private static void Validate(SyntheticTelemetryOptions options)
    {
        if (!double.IsFinite(options.FrameRate) || options.FrameRate <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "FrameRate must be greater than 0.");
        }

        if (options.FrameJitterSeconds < 0.0 || options.FrameJitterSeconds >= 0.5 / options.FrameRate)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "FrameJitterSeconds must be in [0, half a frame).");
        }

        if (options.LatencySeconds < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "LatencySeconds must not be negative.");
        }

        if (options.DecimalPlaces is < 0 or > 15)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "DecimalPlaces must be between 0 and 15.");
        }
    }
}
