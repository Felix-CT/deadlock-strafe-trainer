using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using StrafeTrainer.Windows.Capture;

namespace StrafeTrainer.Windows;

/// <summary>
/// Arms the practice-only capture diagnostic and presents the latest readings.
/// </summary>
public partial class MainWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private PracticeMonitor? _monitor;

    /// <summary>Creates the window and loads its XAML layout.</summary>
    public MainWindow()
    {
        InitializeComponent();
        _timer.Tick += Refresh;
        Closed += (_, _) => Stop("Stopped");
    }

    private void ToggleCapture(object sender, RoutedEventArgs args)
    {
        if (_timer.IsEnabled)
        {
            Stop("Stopped");
            return;
        }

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

            _monitor = new PracticeMonitor(game);
            try
            {
                _monitor.Start();
            }
            catch (Exception ex) when (ex is NotSupportedException or COMException or UnauthorizedAccessException
                or SharpGen.Runtime.SharpGenException or ArgumentException or InvalidOperationException)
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
            Details.Text = $"XYZ   {s.Position.X:F2}  {s.Position.Y:F2}  {s.Position.Z:F2}\n"
                + $"Yaw   {s.ViewYawDegrees:F2}    3D speed   {s.Speed:F2} u/s\n"
                + $"Keys  {snapshot.Keys}    Match   {snapshot.Confidence:F2}";
        }
        else
        {
            Details.Text = "No readable HUD. Check cl_showpos 2 and resolution.";
        }

        if (!_monitor.IsForeground)
        {
            _monitor.Dispose();
            _monitor = null;
            Status.Text = "Paused - last run shown. Switch back to start a new run.";
            return;
        }

        Status.Text = snapshot.Sample is null ? "Waiting for HUD" : "Reading practice HUD";
    }

    private void Stop(string status)
    {
        _timer.Stop();
        _monitor?.Dispose();
        _monitor = null;
        Status.Text = status;
        Toggle.Content = "Start practice capture";
    }
}
