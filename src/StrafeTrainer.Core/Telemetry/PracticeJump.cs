using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>Offline calibration evidence from an ordinary, near-level jump candidate.</summary>
/// <param name="ApexTime">Time of the highest recorded position in seconds.</param>
/// <param name="FixedKeys">None, Left or Right for a fixed-view trial; null for other jumps.</param>
/// <param name="SideSpeed">Median speed toward the held side in u/s, if measured.</param>
/// <param name="ForwardLoss">Fitted forward speed loss in u/s², if measured.</param>
public readonly record struct PracticeJump(double ApexTime, MovementKeys? FixedKeys, double? SideSpeed, double? ForwardLoss)
{
    /// <summary>
    /// Selects complete jumps near the observed 54-unit height at normal gravity. Requires
    /// takeoff and landing evidence on both sides of the peak, not just a ballistic apex.
    /// </summary>
    public static IEnumerable<PracticeJump> Find(IReadOnlyList<SessionFrame> frames)
    {
        for (var i = 1; i < frames.Count - 1; i++)
        {
            var peak = frames[i];
            if (peak.Z <= frames[i - 1].Z || peak.Z < frames[i + 1].Z)
            {
                continue;
            }

            var start = i;
            var end = i;
            while (start > 0 && peak.Time - frames[start - 1].Time <= 0.45)
            {
                start--;
            }

            while (end + 1 < frames.Count && frames[end + 1].Time - peak.Time <= 0.45)
            {
                end++;
            }

            if (IsSingleArc(frames, start, i, end))
            {
                yield return Measure(frames, start, peak, end);
                i = end;
            }
        }
    }

    private static bool IsSingleArc(IReadOnlyList<SessionFrame> frames, int start, int apex, int end)
    {
        var peak = frames[apex];
        double rise = 0, fall = 0;
        for (var i = start; i <= end; i++)
        {
            var dt = frames[i].Time - peak.Time;
            var drop = peak.Z - frames[i].Z;
            if (drop < 0 || (i > start && frames[i].Time - frames[i - 1].Time > 0.05))
            {
                return false;
            }

            if (Math.Abs(dt) <= 0.30 && Math.Abs(drop - 400 * dt * dt) > 5)
            {
                return false;
            }

            if (i < apex)
            {
                rise = Math.Max(rise, drop);
            }
            else
            {
                fall = Math.Max(fall, drop);
            }
        }

        return rise is >= 50 and <= 61 && fall is >= 50 and <= 61;
    }

    private static PracticeJump Measure(IReadOnlyList<SessionFrame> frames, int start, SessionFrame peak, int end)
    {
        var unmeasured = new PracticeJump(peak.Time, null, null, null);
        if (peak.Keys is not (MovementKeys.None or MovementKeys.Left or MovementKeys.Right))
        {
            return unmeasured;
        }

        var forward = Vector2D.FromYaw(peak.Yaw);
        var samples = new List<(double Time, double Forward, double Side)>();
        for (var i = start; i <= end; i++)
        {
            var frame = frames[i];
            var dt = frame.Time - peak.Time;
            if (Math.Abs(dt) > 0.22)
            {
                continue;
            }

            if (frame.Keys != peak.Keys || Math.Abs(Angles.Difference(peak.Yaw, frame.Yaw)) > 0.25)
            {
                return unmeasured;
            }

            if (StrafeObservation.TryStableVelocity(frames, i, out var velocity))
            {
                var side = forward.Cross(velocity.Horizontal);
                samples.Add((dt, forward.Dot(velocity.Horizontal), peak.Keys == MovementKeys.Left ? side : -side));
            }
        }

        if (samples.Count < 10 || samples[0].Time > -0.12 || samples[^1].Time < 0.12)
        {
            return unmeasured;
        }

        var time = samples.Average(s => s.Time);
        var speed = samples.Average(s => s.Forward);
        var loss = -samples.Sum(s => (s.Time - time) * (s.Forward - speed)) / samples.Sum(s => Math.Pow(s.Time - time, 2));
        var sides = samples.Select(s => s.Side).Order().ToArray();
        var median = (sides[(sides.Length - 1) / 2] + sides[sides.Length / 2]) / 2;
        return new(peak.Time, peak.Keys, peak.Keys == MovementKeys.None ? null : median, loss);
    }
}
