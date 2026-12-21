using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Simulation;

namespace StrafeTrainer.Windows;

/// <summary>Interactive one-tick visualizer, independent of live capture and key polling.</summary>
public partial class AngleLab : Window
{
    private static readonly Brush Under = new SolidColorBrush(Color.FromRgb(232, 99, 95));
    private static readonly Brush Sweet = new SolidColorBrush(Color.FromRgb(86, 219, 169));
    private static readonly Brush Over = new SolidColorBrush(Color.FromRgb(100, 160, 245));
    private static readonly Brush Facing = new SolidColorBrush(Color.FromRgb(255, 205, 104));
    private static readonly Brush Wish = new SolidColorBrush(Color.FromRgb(133, 233, 255));
    private static readonly Point Center = new(130, 130);

    /// <summary>Starts with the default profile and a left strafe at 450 units per second.</summary>
    public AngleLab()
    {
        InitializeComponent();
        Speed.ValueChanged += (_, _) => Draw();
        Angle.ValueChanged += (_, _) => Draw();
        Hero.SelectionChanged += (_, _) => Draw();
        Side.SelectionChanged += (_, _) => Draw();
        Draw();
    }

    private HeroProfile Profile => Hero.SelectedItem is ComboBoxItem { Content: string hero }
        ? HeroProfiles.ForHero(hero) : HeroProfiles.Default;

    private void SetOptimal(object sender, RoutedEventArgs args) =>
        Angle.Value = new AirStrafeModel(Profile).EdgesAt(Speed.Value).OptimalDegrees;

    private void Draw()
    {
        var speed = Speed.Value;
        var theta = Angle.Value;
        var profile = Profile;
        var evidence = "Provisional: tested only on Violet at 200-430 u/s";
        if (profile == HeroProfiles.Violet)
        {
            evidence = speed is >= 200 and <= 430
                ? "Violet practice estimate" : "Provisional outside Violet's 200-430 u/s trials";
        }
        else if (profile == HeroProfiles.Celeste)
        {
            evidence = "Provisional: Celeste multipliers untested";
        }

        ModelNote.Text = $"{evidence}. One simulated tick, no drag. Not a live reading.";
        var sim = new AirStrafeSimulator(profile, AirStrafeSimulator.InitialState(speed));
        var edges = sim.Model.EdgesAt(speed);
        var keys = Side.SelectedIndex == 0 ? MovementKeys.Left : MovementKeys.Right;
        var tick = sim.Step(StrafeControllers.HoldAngle(theta, keys)(sim.State));
        var efficiency = Math.Clamp(tick.SpeedGain / StrafeMath.MaxSpeedGain(speed, edges.Cap, edges.AccelPerTick), 0, 1);
        var optimal = Math.Abs(theta - edges.OptimalDegrees) < 0.005;

        (Zone.Text, Zone.Foreground, Cue.Text, Hint.Text) = tick.Zone switch
        {
            StrafeZone.Lockout => ("UNDER-STRAFE", Under, "Turn faster",
                "Your input points too far forward. Turn toward the key you hold to leave lockout."),
            StrafeZone.SpeedLoss => ("OVER-STRAFE  /  SPEED LOSS", Over, "Turn slower",
                "Your input pulls against your travel direction. Ease the turn back toward green."),
            StrafeZone.OverStrafe => ("OVER-STRAFE", Over, "Turn slower",
                "You passed perpendicular. You can still gain speed, but less than at the target."),
            _ when optimal => ("PREDICTED OPTIMUM", Sweet, "On target",
                "As your velocity rotates, follow it with the camera to stay near this angle."),
            _ => ("SWEET SPOT", Sweet, "Gaining speed",
                "Green is the useful range. The gold mark is the predicted best angle inside it."),
        };
        Gain.Text = $"{tick.SpeedGain:+0.00;-0.00;0.00} u/s this tick";
        Efficiency.Text = $"{efficiency:P0} of predicted maximum gain";
        Meter.Value = efficiency * 100;
        SpeedLabel.Text = $"{speed:F0} u/s";
        AngleLabel.Text = $"{theta:F2}°";
        WindowRange.Text = $"Sweet spot  {edges.LockoutDegrees:F2}° to 90°";
        Target.Text = $"Target {edges.OptimalDegrees:F2}°    /    Loss past {edges.SpeedLossDegrees:F2}°";

        Compass.Children.Clear();
        Wedge(-edges.LockoutDegrees, edges.LockoutDegrees, Under);
        Wedge(edges.LockoutDegrees, 90, Sweet);
        Wedge(-90, -edges.LockoutDegrees, Sweet);
        Wedge(90, 270, Over);
        Arrow(0, 117, Brushes.White);
        Arrow(tick.Input.ViewYawDegrees, 78, Facing);
        Arrow(tick.ThetaDegrees!.Value, 111, Wish);
        DrawGauge(edges, theta);
    }

    private static Vector Direction(double angle)
    {
        var radians = Angles.ToRadians(angle);
        return new Vector(-Math.Sin(radians), -Math.Cos(radians));
    }

    private void Wedge(double start, double end, Brush color)
    {
        const int radius = 124;
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(Center, true, true);
            context.LineTo(Center + Direction(start) * radius, true, false);
            context.ArcTo(Center + Direction(end) * radius, new Size(radius, radius), 0,
                false, SweepDirection.Counterclockwise, true, false);
        }

        Compass.Children.Add(new Path { Data = geometry, Fill = color, Opacity = 0.45, Stroke = Background });
    }

    private void Arrow(double angle, double length, Brush color)
    {
        var direction = Direction(angle);
        var normal = new Vector(-direction.Y, direction.X);
        var tip = Center + length * direction;
        var neck = tip - 14 * direction;
        Compass.Children.Add(new Polygon
        {
            Fill = color,
            Stroke = Background,
            Points = [Center - 2.5 * normal, neck - 2.5 * normal, neck - 8 * normal, tip,
                neck + 8 * normal, neck + 2.5 * normal, Center + 2.5 * normal],
        });
    }

    private void DrawGauge(StrafeZoneEdges edges, double theta)
    {
        Gauge.Children.Clear();
        var low = Math.Min(75, Math.Min(theta - 2, edges.LockoutDegrees - 5));
        var high = Math.Max(105, theta + 2);
        double X(double value) => (value - low) / (high - low) * Gauge.Width;
        void Bar(double left, double right, double top, double height, Brush fill)
        {
            var shape = new Rectangle { Width = right - left, Height = height, Fill = fill };
            Canvas.SetLeft(shape, left);
            Canvas.SetTop(shape, top);
            Gauge.Children.Add(shape);
        }

        var edge = X(edges.LockoutDegrees);
        var perpendicular = X(90);
        Bar(0, edge, 15, 14, Under);
        Bar(edge, perpendicular, 15, 14, Sweet);
        Bar(perpendicular, Gauge.Width, 15, 14, Over);
        if (edges.SpeedLossDegrees is { } loss && loss < high)
        {
            Bar(X(loss), Gauge.Width, 15, 14, Brushes.SteelBlue);
        }
        var target = X(edges.OptimalDegrees);
        Bar(target - 2, target + 2, 5, 34, Facing);
        var needle = X(theta);
        Bar(needle - 3, needle + 3, 11, 22, Background);
        Bar(needle - 1, needle + 1, 11, 22, Brushes.White);
    }
}
