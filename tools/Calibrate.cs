#:project ..\src\StrafeTrainer.Core\StrafeTrainer.Core.csproj
#:property PublishAot=false

using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Telemetry;

if (args.Length is < 1 or > 2 || (args.Length == 2 && args[1] != "--single-jumps"))
{
    Console.Error.WriteLine(@"Usage: dotnet run --file .\tools\Calibrate.cs -- <recording.session.jsonl> [--single-jumps]");
    return 1;
}

var frames = SessionRecorder.Replay(args[0]).ToArray();
var duration = frames[^1].Time - frames[0].Time;
var midpoint = frames[0].Time + duration / 2;
Console.WriteLine($"{frames.Length} readings in {duration:F2} s; {frames[^1].Sequence - frames.Length} missing capture indices.");
var observations = StrafeObservation.Measure(frames).ToArray();
if (args.Length == 2)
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
    var points = turns.Select(x => (
        Rate: Angles.ToRadians(x.YawRate) * Math.Sqrt(Math.Max(0, x.Speed * x.Speed - x.Projection * x.Projection)),
        x.Projection)).ToArray();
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
