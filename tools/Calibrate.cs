#:project ..\src\StrafeTrainer.Core\StrafeTrainer.Core.csproj
#:property PublishAot=false

using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Telemetry;

var mode = args.ElementAtOrDefault(1);
if (args.Length is < 1 or > 2 || mode is not (null or "--single-jumps" or "--speed-sweep" or "--dash-jumps"))
{
    Console.Error.WriteLine(@"Usage: dotnet run --file .\tools\Calibrate.cs -- <recording.session.jsonl> [--single-jumps | --speed-sweep | --dash-jumps]");
    return 1;
}

var frames = SessionRecorder.Replay(args[0]).ToArray();
var duration = frames[^1].Time - frames[0].Time;
var midpoint = frames[0].Time + duration / 2;
Console.WriteLine($"{frames.Length} readings in {duration:F2} s; {frames[^1].Sequence - frames.Length} missing capture indices.");
if (mode == "--dash-jumps")
{
    ReportDashJumps(frames);
    return 0;
}

var observations = StrafeObservation.Measure(frames).ToArray();
if (mode == "--speed-sweep")
{
    ReportSpeedSweep(observations);
    return 0;
}

if (mode == "--single-jumps")
{
    var jumps = PracticeJump.Find(frames).ToArray();
    Console.WriteLine($"{jumps.Length} near-level single-jump candidates.");
    foreach (var jump in jumps.Where(j => j.FixedKeys.HasValue))
    {
        var measurement = jump.FixedKeys == MovementKeys.None
            ? $"coast loss {jump.ForwardLoss:F2} u/s²"
            : $"{jump.FixedKeys} median side speed {jump.SideSpeed:F2} u/s";
        Console.WriteLine($"  Apex {jump.ApexTime - frames[0].Time:F2} s: {measurement}");
    }

    observations = observations.Where(x => jumps.Any(j => Math.Abs(x.Time - j.ApexTime) <= 0.22)).ToArray();
}

var slow = observations.Where(x => x.Speed is >= 200 and <= 430).ToArray();
Console.WriteLine($"{observations.Length} overlapping candidate windows; {slow.Length} at 200-430 u/s. Exploratory only.");
Report("All", slow);
Report("First half", slow.Where(x => x.Time < midpoint).ToArray());
Report("Second half", slow.Where(x => x.Time >= midpoint).ToArray());
return 0;

static void ReportSpeedSweep(StrafeObservation[] rows)
{
    var profile = HeroProfiles.Default;
    var step450 = new AirControlCurve { ThresholdSpeed = 450 };
    var step700 = new AirControlCurve { ThresholdSpeed = 700 };
    var eligible = rows.Where(x => x.Speed >= 200);

    // Exclude full-budget turns from the cap estimate. Keep the earlier Violet phase fixed
    // rather than using the same fast turns to infer both timing and the speed curve.
    var caps = Spaced(eligible.Where(x => x.Projection > 40 && x.HeadingRate > 10
        && Math.Abs(x.HeadingRate - x.YawRate) < 8 && x.Acceleration < 7 * profile.TickRate))
        .Select(x => (x.Speed, Measured: x.Projection - 0.027 * ProjectionRate(x))).ToArray();
    // With negative projection the key can apply its full budget, well away from lockout.
    var budgets = Spaced(eligible.Where(x => x.Projection is > -200 and < -5 && x.YawRate > 5))
        .Select(x => (x.Speed, Measured: x.Acceleration / profile.TickRate)).ToArray();

    Console.WriteLine("Exploratory estimates, spaced 170 ms per measure. MAE = mean absolute error against the estimates.");
    foreach (var (low, high) in new[] { (200, 430.0), (430, 600.0), (600, 800.0), (800, double.PositiveInfinity) })
    {
        Console.WriteLine(double.IsInfinity(high) ? $"XY >= {low} u/s" : $"{low} <= XY < {high} u/s");
        var turns = caps.Where(x => x.Speed >= low && x.Speed < high).ToArray();
        Describe("Cap (u/s)", turns.Select(x => x.Measured));
        if (turns.Length >= 3)
        {
            double Error(Func<double, double> cap) => turns.Average(x => Math.Abs(x.Measured - cap(x.Speed)));
            Console.WriteLine($"    MAE: step 450 {Error(step450.CapAt):F2}, step 700 {Error(step700.CapAt):F2}, Default {Error(profile.CapAt):F2}");
        }

        var pushes = budgets.Where(x => x.Speed >= low && x.Speed < high).ToArray();
        Describe("Budget (u/s per tick)", pushes.Select(x => x.Measured));
        if (pushes.Length >= 3)
        {
            var fixedError = pushes.Average(x => Math.Abs(x.Measured - 12.5));
            var modelError = pushes.Average(x => Math.Abs(x.Measured - profile.AccelPerTickAt(x.Speed)));
            Console.WriteLine($"    MAE: fixed 12.5 {fixedError:F2}, Default {modelError:F2}");
        }
    }
}

static double ProjectionRate(StrafeObservation x) =>
    Angles.ToRadians(x.YawRate) * Math.Sqrt(Math.Max(0, x.Speed * x.Speed - x.Projection * x.Projection));

// Replays the readings through the live estimator, so each row is a launch exactly as the trainer
// classified it. For fixed-view trials (one side key, yaw within 0.25 degrees from the first airborne
// reading with it until landing) the estimated velocity toward the held side rises to the cap that
// applies and then only decays slowly, so its peak measures the cap during the rise. Comparing it with
// the unboosted cap at the horizontal speed of that same reading avoids the later drag-lowered speed.
static void ReportDashJumps(SessionFrame[] frames)
{
    const double settledAfter = 0.30, settledUntil = 0.60;
    var profile = HeroProfiles.Default;
    var boosted = profile.WithAirMovementBoost(HeroProfiles.DashJumpAirControlBoost);
    var estimator = new MotionEstimator(profile);
    var flights = new List<(FlightLaunch Launch, List<(SessionFrame Frame, MotionEstimate Motion)> Readings)>();
    foreach (var frame in frames)
    {
        var motion = estimator.Update(frame);
        if (motion is not { State: MovementState.Airborne, Launch: { } launch })
        {
            continue;
        }

        if (flights.Count == 0 || flights[^1].Launch != launch || flights[^1].Readings[^1].Frame.Time < motion.Time - 0.5)
        {
            flights.Add((launch, []));
        }

        flights[^1].Readings.Add((frame, motion));
    }

    Console.WriteLine($"{flights.Count} airborne launch classifications. Times are from the first reading; side speeds are "
        + "estimated u/s toward the held key. Exploratory: peaks include estimate noise.");
    var ratios = new List<(LaunchKind Kind, double Ratio)>();
    foreach (var (launch, readings) in flights)
    {
        var takeoff = (launch.EarliestTakeoff + launch.LatestTakeoff) / 2;
        var row = $"  {readings[0].Motion.Time - frames[0].Time,7:F2} s {launch.Kind,-9} "
            + (double.IsNaN(takeoff) ? "takeoff unseen    " : $"takeoff {takeoff - frames[0].Time,7:F3} ±{(launch.LatestTakeoff - launch.EarliestTakeoff) * 500:F0} ms")
            + $"  v0 {launch.LaunchSpeed?.ToString("F1") ?? "-",5}  XY {launch.HorizontalSpeed,5:F1}"
            + $"  boost Active/Uncertain {readings.Count(r => r.Motion.DashBoost == DashBoost.Active)}/"
            + $"{readings.Count(r => r.Motion.DashBoost == DashBoost.Uncertain)}";
        var first = readings.FindIndex(r => r.Frame.Keys is MovementKeys.Left or MovementKeys.Right);
        if (double.IsNaN(takeoff) || first < 0)
        {
            Console.WriteLine(row);
            continue;
        }

        var (press, _) = readings[first];
        var forward = Vector2D.FromYaw(press.Yaw);
        var run = readings.Skip(first)
            .TakeWhile(r => r.Frame.Keys == press.Keys && Math.Abs(Angles.Difference(press.Yaw, r.Frame.Yaw)) <= 0.25)
            .Where(r => r.Motion.PreStepVelocity.HasValue)
            .Select(r => (After: r.Motion.Time - takeoff, Velocity: r.Motion.PreStepVelocity!.Value))
            .Select(r => (r.After, r.Velocity, Side: (press.Keys == MovementKeys.Left ? 1 : -1) * forward.Cross(r.Velocity)))
            .ToArray();
        row += $"\n            {press.Keys} by {1000 * (press.Time - takeoff):F0} ms";
        if (run.Length < 5 || run[^1].After < settledUntil)
        {
            Console.WriteLine(row + $", fixed view only until {1000 * (run.Length > 0 ? run[^1].After : 0):F0} ms: no plateau");
            continue;
        }

        var peak = run.MaxBy(r => r.Side);
        var cap = profile.CapAt(peak.Velocity.Length);
        var settled = Median(run.Where(r => r.After is >= settledAfter and <= settledUntil).Select(r => r.Side));
        Console.WriteLine(row + $": peak side {peak.Side:F1} at {1000 * peak.After:F0} ms, XY {peak.Velocity.Length:F1};"
            + $" cap {cap:F1} unboosted, {boosted.CapAt(peak.Velocity.Length):F1} boosted; ratio {peak.Side / cap:F3};"
            + $" {settled:F1} at {settledAfter:F2}-{settledUntil:F2} s");
        if (press.Time - takeoff <= 0.15)
        {
            ratios.Add((launch.Kind, peak.Side / cap));
        }
    }

    Console.WriteLine($"Peak side speed / unboosted cap, side key by 150 ms after takeoff (the boosted model predicts {HeroProfiles.DashJumpAirControlBoost:F2}):");
    foreach (var kind in Enum.GetValues<LaunchKind>())
    {
        var values = ratios.Where(r => r.Kind == kind).Select(r => r.Ratio).ToArray();
        Console.WriteLine($"  {kind}: " + (values.Length == 0 ? "no trials" : $"median {Median(values):F3} over {values.Length} trials"));
    }
}

static double Median(IEnumerable<double> values)
{
    var sorted = values.Order().ToArray();
    return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
}

static void Report(string name, StrafeObservation[] rows)
{
    Console.WriteLine(name);
    var accelerating = Spaced(rows.Where(x => x.Projection is > -60 and < 40));
    var locked = Spaced(rows.Where(x => x.Projection > 145 && Math.Abs(x.HeadingRate) < 6));
    Describe("Applied acceleration (u/s per tick)", accelerating.Select(x => x.Acceleration / HeroProfiles.Default.TickRate));
    Describe("Locked speed decay (1/s)", locked.Select(x => -x.SpeedRate / x.Speed));

    // For steady cap-limited turns, x_display ~= cap + (v * sin(theta) * yawRate) * phase.
    var turns = Spaced(rows.Where(x => x.Projection > 60 && x.HeadingRate > 15
        && Math.Abs(x.HeadingRate - x.YawRate) < 8 && x.Acceleration < 11 * HeroProfiles.Default.TickRate));
    var points = turns.Select(x => (Rate: ProjectionRate(x), x.Projection)).ToArray();
    Console.Write($"  Steady turns (n={points.Length}): ");
    if (points.Length < 5 || points.Max(p => p.Rate) - points.Min(p => p.Rate) < 150)
    {
        Console.WriteLine("insufficient turn-rate coverage");
        return;
    }

    var rate = points.Average(p => p.Rate);
    var mean = points.Average(p => p.Projection);
    var phase = points.Sum(p => (p.Rate - rate) * (p.Projection - mean))
        / points.Sum(p => Math.Pow(p.Rate - rate, 2));
    var cap = mean - phase * rate;
    var rms = Math.Sqrt(points.Average(p => Math.Pow(p.Projection - cap - phase * p.Rate, 2)));
    Console.WriteLine($"cap {cap:F2} u/s, apparent phase {1000 * phase:F2} ms, residual {rms:F2} u/s RMS");
}

static IEnumerable<StrafeObservation> Spaced(IEnumerable<StrafeObservation> rows)
{
    var next = double.NegativeInfinity;
    foreach (var row in rows)
    {
        if (row.Time >= next)
        {
            yield return row;
            next = row.Time + 0.17;
        }
    }
}

static void Describe(string label, IEnumerable<double> values)
{
    var sorted = values.Order().ToArray();
    Console.Write($"  {label} (n={sorted.Length}): ");
    if (sorted.Length < 3)
    {
        Console.WriteLine("insufficient samples");
        return;
    }

    var median = (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    Console.WriteLine($"median {median:F3}, mean {sorted.Average():F3}");
}
