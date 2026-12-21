using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Overlay;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Simulation;
using StrafeTrainer.Core.Telemetry;
using StrafeTrainer.Windows.Capture;
using StrafeTrainer.Windows.Overlay;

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
    private OverlayWindow? _liveOverlay;
    private string? _recordPath;
    private readonly Stopwatch _playClock = new();
    private SessionFrame[] _replay = [];
    private OverlayFrame[] _overlay = [];
    private int[] _cueStarts = [];
    private string _replayName = "Review";
    private int _playFrom;
    private double _playAge;
    private bool _advancing;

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

        Preview.IsEnabled = Bindings.IsEnabled = Record.IsEnabled = ShowOverlay.IsEnabled = Open.IsEnabled = Demo.IsEnabled = false;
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

            var monitor = _monitor = new PracticeMonitor(game, _recordPath, ShowOverlay.IsChecked == true);
            try
            {
                monitor.Start(Bindings.Text);
                if (ShowOverlay.IsChecked == true)
                {
                    _liveOverlay = new OverlayWindow(game, () => monitor.Overlay);
                    _liveOverlay.Show();
                }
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
        _liveOverlay?.Close();
        _liveOverlay = null;
        var monitor = _monitor;
        _monitor = null;
        Preview.IsEnabled = Bindings.IsEnabled = Record.IsEnabled = ShowOverlay.IsEnabled = Open.IsEnabled = Demo.IsEnabled = true;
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
            var path = dialog.FileName;
            await LoadReplayAsync(() => SessionRecorder.Replay(path).ToArray(), "Review", "REPLAY", path);
        }
    }

    private async void OpenDemo(object sender, RoutedEventArgs args) =>
        await LoadReplayAsync(() => PracticeDemo.Generate(), "Simulated demo", "SIMULATED   /   NOT GAME DATA", null);

    private void ClearReplay()
    {
        Pause();
        ReplayPanel.Visibility = FileLocation.Visibility = Visibility.Collapsed;
        _replay = [];
        _overlay = [];
        _cueStarts = [];
        Seek.Value = 0;
    }

    /// <summary>
    /// Loads frames off the UI thread and runs them through the same pipeline as live capture, so
    /// each replayed frame shows what the overlay would have shown at that moment. Playback also
    /// applies the live freshness rule across gaps between recorded readings.
    /// </summary>
    private async Task LoadReplayAsync(Func<SessionFrame[]> load, string name, string source, string? path)
    {
        Toggle.IsEnabled = Open.IsEnabled = Demo.IsEnabled = false;
        Status.Text = "Loading...";
        ClearReplay();
        Counts.Text = Details.Text = string.Empty;
        try
        {
            (_replay, _overlay, _cueStarts) = await Task.Run(() =>
            {
                var frames = load();
                var overlay = OverlayPipeline.Review(frames, HeroProfiles.Default);
                var starts = Enumerable.Range(0, overlay.Length)
                    .Where(i => overlay[i].Assessment.Zone is { } zone
                        && (i == 0 || overlay[i - 1].Assessment.Zone != zone))
                    .ToArray();
                return (frames, overlay, starts);
            });
            if (_replay.Length == 0)
            {
                Status.Text = "The recording has no readings";
                return;
            }

            _replayName = name;
            Coach.SourceLabel = source;
            FileLocation.Text = path ?? string.Empty;
            FileLocation.Visibility = path is null ? Visibility.Collapsed : Visibility.Visible;
            ReplayPanel.Visibility = Visibility.Visible;
            Seek.Maximum = _replay.Length - 1;
            ShowFrame(0, 0);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status.Text = $"Cannot load recording: {ex.Message}";
        }
        finally
        {
            Toggle.IsEnabled = Open.IsEnabled = Demo.IsEnabled = true;
        }
    }

    private void Scrub(object sender, RoutedPropertyChangedEventArgs<double> args)
    {
        if (!_advancing)
        {
            Pause();
        }

        if (_replay.Length > 0)
        {
            ShowFrame((int)args.NewValue, _advancing ? _playAge : 0);
        }
    }

    private void JumpToCue(object sender, RoutedEventArgs args) =>
        Seek.Value = sender == NextCue
            ? _cueStarts.First(i => i > Seek.Value)
            : _cueStarts.Last(i => i < Seek.Value);

    private void TogglePlayback(object sender, RoutedEventArgs args)
    {
        if (_playClock.IsRunning)
        {
            Pause();
            return;
        }

        if (_replay.Length == 0)
        {
            return;
        }

        _playFrom = (int)Seek.Value >= _replay.Length - 1 ? 0 : (int)Seek.Value;
        _playClock.Restart();
        PlayPause.Content = "Pause";
        CompositionTarget.Rendering += Advance;
        Advance(this, EventArgs.Empty);
    }

    private void Pause()
    {
        if (_playClock.IsRunning)
        {
            CompositionTarget.Rendering -= Advance;
            _playClock.Reset();
            PlayPause.Content = "Play";
        }
    }

    /// <summary>
    /// Moves to the last reading captured at or before the elapsed playback time and ages its
    /// coaching by the time since that reading, as the live overlay would.
    /// </summary>
    private void Advance(object? sender, EventArgs args)
    {
        var target = _replay[_playFrom].Time + _playClock.Elapsed.TotalSeconds;
        var index = _playFrom;
        while (index + 1 < _replay.Length && _replay[index + 1].Time <= target)
        {
            index++;
        }

        _playAge = target - _replay[index].Time;
        if (index != (int)Seek.Value)
        {
            _advancing = true;
            try
            {
                Seek.Value = index;
            }
            finally
            {
                _advancing = false;
            }
        }
        else
        {
            ShowCoaching(index, _playAge);
        }

        if (index == _replay.Length - 1)
        {
            Pause();
        }
    }

    /// <summary>Shows one reading; <paramref name="age"/> is the playback time elapsed since it was captured.</summary>
    private void ShowFrame(int index, double age)
    {
        var frame = _replay[index];
        Status.Text = $"{_replayName}  /  {frame.Time - _replay[0].Time:F3} s  /  Cues: {_cueStarts.Length:N0}";
        Counts.Text = $"Reading {index + 1:N0} of {_replay.Length:N0}   /   Capture frame {frame.Sequence:N0}";
        ShowReading(frame.ToSample(), frame.Keys, frame.Confidence);
        PreviousCue.IsEnabled = _cueStarts.Length > 0 && index > _cueStarts[0];
        NextCue.IsEnabled = _cueStarts.Length > 0 && index < _cueStarts[^1];
        ShowCoaching(index, age);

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

    /// <summary>
    /// Shows a reading's coaching as the live overlay would after <paramref name="age"/> seconds
    /// without a newer accepted reading: the cue is withdrawn after 50 ms and cleared after 250 ms.
    /// </summary>
    private void ShowCoaching(int index, double age)
    {
        var frame = OverlayFreshness.Apply(_overlay[index], age);
        var unchanged = ReferenceEquals(frame, Coach.Frame)
            || (frame is { Expired: true } && Coach.Frame is { Expired: true } shown && shown.Sequence == frame.Sequence);
        if (!unchanged)
        {
            Coach.Show(frame);
            ShowAssessment(frame);
        }
    }

    private void ShowAssessment(OverlayFrame? frame)
    {
        if (frame is null)
        {
            Feedback.Text = "Neutral   /   No accepted HUD reading for 250 ms; the live overlay hides";
            Estimate.Text = string.Empty;
            return;
        }

        var text = frame.Text;
        Feedback.Text = frame.IsGraded ? $"{text.Headline}   /   {text.Detail}" : $"Neutral   /   {text.Headline}";
        var motion = frame.Assessment.Motion;
        Estimate.Text = motion.PreStepVelocity is { } velocity
            ? $"Pre-step XY {velocity.Length:F1} u/s" : "Pre-step estimate unavailable";
        if (motion.ThetaDegrees is { } theta)
        {
            Estimate.Text += $"   /   Angle {theta:+0.0;-0.0;0.0}° ± {motion.AngleErrorDegrees:F1}°";
        }

        if (frame.Assessment.Efficiency is { } efficiency)
        {
            Estimate.Text += $"   /   Model efficiency {efficiency:P0}";
        }
    }
}
