#:project ..\src\StrafeTrainer.Core\StrafeTrainer.Core.csproj
#:property PublishAot=false

using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Telemetry;

var mode = args.ElementAtOrDefault(1);
if (args.Length is < 1 or > 2 || mode is not (null or "--single-jumps" or "--speed-sweep"))
{
    Console.Error.WriteLine(@"Usage: dotnet run --file .\tools\Calibrate.cs -- <recording.session.jsonl> [--single-jumps | --speed-sweep]");
    return 1;
}

var frames = SessionRecorder.Replay(args[0]).ToArray();
var duration = frames[^1].Time - frames[0].Time;
var midpoint = frames[0].Time + duration / 2;
Console.WriteLine($"{frames.Length} readings in {duration:F2} s; {frames[^1].Sequence - frames.Length} missing capture indices.");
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
