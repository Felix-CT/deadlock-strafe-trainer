using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Telemetry;
using StrafeTrainer.Windows.Capture;

namespace StrafeTrainer.Windows;

/// <summary>
/// Arms practice capture and reviews recorded motion with provisional turn feedback.
/// </summary>
public partial class MainWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private static readonly string Recordings = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StrafeTrainer", "Recordings");
    private PracticeMonitor? _monitor;
    private string? _recordPath;
    private SessionFrame[] _replay = [];
    private StrafeAssessment[] _assessments = [];
    private int[] _cueStarts = [];

    /// <summary>Creates the window and loads its XAML layout.</summary>
    public MainWindow()
    {
        InitializeComponent();
        _timer.Tick += Refresh;
        Closing += (_, e) =>
        {
            if (_timer.IsEnabled && !Stop("Stopped"))
            {
                e.Cancel = true;
            }
        };
    }

    private void ToggleCapture(object sender, RoutedEventArgs args)
    {
        if (_timer.IsEnabled)
        {
            Stop("Stopped");
            return;
        }

        if (Bindings.Text.Length != 4 || !Bindings.Text.All(char.IsAsciiLetterUpper)
            || Bindings.Text.Distinct().Count() != 4)
        {
            Status.Text = "Enter four different letters in forward, left, back, right order.";
            return;
        }

        _recordPath = null;
        if (Record.IsChecked == true)
        {
            try
            {
                Directory.CreateDirectory(Recordings);
                _recordPath = Path.Combine(Recordings, $"practice-{DateTime.Now:yyyyMMdd-HHmmss-fff}.session.jsonl");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Status.Text = $"Cannot create recording directory: {ex.Message}";
                return;
            }
        }

        Preview.IsEnabled = Bindings.IsEnabled = Record.IsEnabled = Open.IsEnabled = false;
        ClearReplay();
        Counts.Text = "No frames captured";
        Details.Text = "Waiting for movement data";
        Status.Text = "Armed - switch to Deadlock";
        Toggle.Content = "Stop practice capture";
        _timer.Start();
    }

    private void Refresh(object? sender, EventArgs args)
    {
        if (_monitor is null)
        {
            var game = PracticeMonitor.ForegroundGame();
            if (game == 0)
            {
                return;
            }

            _monitor = new PracticeMonitor(game, _recordPath);
            try
            {
                _monitor.Start(Bindings.Text);
            }
            catch (Exception ex) when (ex is NotSupportedException or COMException or UnauthorizedAccessException
                or SharpGen.Runtime.SharpGenException or ArgumentException or InvalidOperationException or Win32Exception)
            {
                Stop($"Capture failed: {ex.Message}");
                return;
            }
        }

        if (_monitor.Failure is { } failure)
        {
            Stop($"Capture failed: {failure}");
            return;
        }

        var snapshot = _monitor.Latest;
        Counts.Text = $"{snapshot.Accepted:N0} accepted   /   {snapshot.Frames - snapshot.Accepted:N0} rejected";
        if (snapshot.Sample is { } s)
        {
            ShowReading(s, snapshot.Keys, snapshot.Confidence);
        }
        else
        {
            Details.Text = "No readable HUD. Check cl_showpos 2 and resolution.";
        }

        if (!_monitor.IsForeground)
        {
            Stop("Run ended - Deadlock lost focus");
            return;
        }

        Status.Text = snapshot.Sample is null ? "Waiting for HUD" : "Reading practice HUD";
    }

    private bool Stop(string status)
    {
        _timer.Stop();
        var monitor = _monitor;
        _monitor = null;
        Preview.IsEnabled = Bindings.IsEnabled = Record.IsEnabled = Open.IsEnabled = true;
        Toggle.Content = "Start practice capture";
        try
        {
            monitor?.Dispose();
        }
        catch (IOException ex)
        {
            Status.Text = $"Recording may be incomplete: {ex.Message}";
            return false;
        }

        if (monitor?.Failure is { } error)
        {
            Status.Text = $"Capture failed: {error}";
            return false;
        }

        Status.Text = status;
        if (_recordPath is not null && monitor?.Latest.Accepted > 0)
        {
            FileLocation.Text = _recordPath;
            FileLocation.Visibility = Visibility.Visible;
        }

        return true;
    }

    private void ShowReading(MovementSample s, MovementKeys keys, double confidence)
    {
        Details.Text = $"XYZ   {s.Position.X:F2}  {s.Position.Y:F2}  {s.Position.Z:F2}\n"
            + $"Yaw   {s.ViewYawDegrees:F2}    3D speed   {s.Speed:F2} u/s\n"
            + $"Keys  {keys}    Match   {confidence:F2}";
    }

    private void OpenPreview(object sender, RoutedEventArgs args) => new AngleLab { Owner = this }.ShowDialog();

    private async void OpenReplay(object sender, RoutedEventArgs args)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Practice recordings|*.session.jsonl",
            InitialDirectory = Directory.Exists(Recordings) ? Recordings : string.Empty,
        };
        if (dialog.ShowDialog(this) == true)
        {
            await LoadReplayAsync(dialog.FileName);
        }
    }

    private void ClearReplay()
    {
        ReplayPanel.Visibility = FileLocation.Visibility = Visibility.Collapsed;
        _replay = [];
        _assessments = [];
        _cueStarts = [];
        Seek.Value = 0;
    }

    private async Task LoadReplayAsync(string path)
    {
        Toggle.IsEnabled = Open.IsEnabled = false;
        Status.Text = "Loading recording...";
        ClearReplay();
        Counts.Text = Details.Text = string.Empty;
        try
        {
            (_replay, _assessments, _cueStarts) = await Task.Run(() =>
            {
                var frames = SessionRecorder.Replay(path).ToArray();
                var review = StrafeAssessor.Review(frames, HeroProfiles.Default);
                var starts = Enumerable.Range(0, review.Length)
                    .Where(i => review[i].Zone.HasValue && (i == 0 || review[i].Zone != review[i - 1].Zone))
                    .ToArray();
                return (frames, review, starts);
            });
            FileLocation.Text = path;
            FileLocation.Visibility = ReplayPanel.Visibility = Visibility.Visible;
            Seek.Maximum = _replay.Length - 1;
            ShowFrame(0);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status.Text = $"Cannot load recording: {ex.Message}";
        }
        finally
        {
            Toggle.IsEnabled = Open.IsEnabled = true;
        }
    }

    private void Scrub(object sender, RoutedPropertyChangedEventArgs<double> args)
    {
        if (_replay.Length > 0)
        {
            ShowFrame((int)args.NewValue);
        }
    }

    private void JumpToCue(object sender, RoutedEventArgs args) =>
        Seek.Value = sender == NextCue
            ? _cueStarts.First(i => i > Seek.Value)
            : _cueStarts.Last(i => i < Seek.Value);

    private void ShowFrame(int index)
    {
        var frame = _replay[index];
        Status.Text = $"Review  /  {frame.Time - _replay[0].Time:F3} s  /  Cues: {_cueStarts.Length:N0}";
        Counts.Text = $"Reading {index + 1:N0} of {_replay.Length:N0}   /   Capture frame {frame.Sequence:N0}";
        ShowReading(frame.ToSample(), frame.Keys, frame.Confidence);
        PreviousCue.IsEnabled = _cueStarts.Length > 0 && index > _cueStarts[0];
        NextCue.IsEnabled = _cueStarts.Length > 0 && index < _cueStarts[^1];
        ShowAssessment(_assessments[index]);

        Motion.Text = "Raw estimate   /   Not enough recent motion";
        if (SessionFrame.TryGetReplayMotion(_replay.AsSpan(0, index + 1), out var velocity))
        {
            Motion.Text = $"Raw estimate   /   XY {velocity.Length:F1} u/s   /   Heading {velocity.HeadingDegrees:F1}°";
            if (frame.InputUncertain || frame.Keys != _replay[index - 1].Keys)
            {
                Motion.Text += "\nInput timing uncertain";
            }
            else if (WishDirection.TryGetWishYaw(frame.Yaw, frame.Keys, out var wish))
            {
                Motion.Text += $"\nObserved input angle {Angles.Difference(velocity.HeadingDegrees, wish):F1}° (uncalibrated)";
            }
        }
    }

    private void ShowAssessment(StrafeAssessment assessment)
    {
        var motion = assessment.Motion;
        var label = assessment.Feedback switch
        {
            StrafeFeedback.TurnFaster => "Turn faster   /   Under-strafing",
            StrafeFeedback.Maintain => "Maintain this turn   /   Sweet spot",
            StrafeFeedback.TurnSlower when assessment.Zone == StrafeZone.SpeedLoss =>
                "Turn slower   /   Over-strafing, predicted speed loss",
            StrafeFeedback.TurnSlower => "Turn slower   /   Over-strafing",
            StrafeFeedback.NoFlight when motion.State == MovementState.GroundedOrSliding => "Grounded or sliding",
            StrafeFeedback.NoFlight when motion.State == MovementState.Impulse => "Movement impulse",
            StrafeFeedback.NoFlight => "No clear flight data",
            StrafeFeedback.NoHeading => "No horizontal heading",
            StrafeFeedback.NoLockout => "No lockout at this speed",
            StrafeFeedback.OutsideRange => "Speed not clearly within 200-430 u/s",
            StrafeFeedback.InputUncertain => "Input timing uncertain",
            StrafeFeedback.SideKeyRequired => "Requires left or right alone",
            StrafeFeedback.NotTurning => "No steady turn toward the held key",
            StrafeFeedback.UncertainAngle => "Angle or zone boundary uncertain",
            StrafeFeedback.Settling => "Checking turn consistency",
            _ => throw new ArgumentOutOfRangeException(nameof(assessment)),
        };
        Feedback.Text = assessment.Zone.HasValue ? label : $"Neutral   /   {label}";
        Estimate.Text = motion.PreStepVelocity is { } velocity
            ? $"Pre-step XY {velocity.Length:F1} u/s" : "Pre-step estimate unavailable";
        if (motion.ThetaDegrees is { } theta)
        {
            Estimate.Text += $"   /   Angle {theta:+0.0;-0.0;0.0}° ± {motion.AngleErrorDegrees:F1}°";
        }

        if (assessment.Efficiency is { } efficiency)
        {
            Estimate.Text += $"   /   Model efficiency {efficiency:P0}";
        }
    }
}
