using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Windows.Capture;

/// <summary>One explicitly armed practice session. Access to game pixels never leaves the capture thread.</summary>
internal sealed class PracticeMonitor : IDisposable
{
    private readonly WindowCapture _capture = new();
    private readonly nint _window;
    private readonly string? _recordPath;
    private SessionRecorder? _recorder;
    private MovementSample? _previous;
    private volatile string? _failure;
    private volatile Snapshot _latest = new(0, 0, null, 0, MovementKeys.None, 0);

    internal sealed record Snapshot(int Frames, int Accepted, MovementSample? Sample,
        double Confidence, MovementKeys Keys, double InputTime);

    internal Snapshot Latest => _latest;
    internal string? Failure => _failure;
    internal bool IsForeground => GetForegroundWindow() == _window;

    internal PracticeMonitor(nint window, string? recordPath)
    {
        _window = window;
        _recordPath = recordPath;
        _capture.Failed += message => _failure = message;
        _capture.Frame += Read;
    }

    internal void Start() => _capture.Start(_window);

    internal static nint ForegroundGame()
    {
        var window = GetForegroundWindow();
        if (window == 0 || GetWindowThreadProcessId(window, out var pid) == 0)
        {
            return 0;
        }

        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName.Equals("deadlock", StringComparison.OrdinalIgnoreCase)
                && process.MainWindowHandle == window ? window : 0;
        }
        catch (ArgumentException)
        {
            // The foreground process exited before we could identify its window.
            return 0;
        }
    }

    private void Read(double time, ReadOnlySpan<byte> pixels)
    {
        if (!IsForeground || _failure is not null)
        {
            _previous = null;
            return;
        }

        var last = _latest;
        if (!GlyphReader.TryRead(pixels, time, _previous, out var sample, out var confidence))
        {
            _latest = new(last.Frames + 1, last.Accepted, null, 0, MovementKeys.None, 0);
            return;
        }

        if (!IsForeground)
        {
            _previous = null;
            return;
        }

        static MovementKeys Held(int key, MovementKeys direction) =>
            GetAsyncKeyState(key) < 0 ? direction : MovementKeys.None;
        var keys = Held('W', MovementKeys.Forward) | Held('S', MovementKeys.Back)
            | Held('A', MovementKeys.Left) | Held('D', MovementKeys.Right);
        var inputTime = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        if (_recordPath is not null)
        {
            try
            {
                _recorder ??= new SessionRecorder(_recordPath);
                _recorder.Append(new SessionFrame(last.Frames + 1, time, sample.Position.X, sample.Position.Y,
                    sample.Position.Z, sample.ViewYawDegrees, sample.Speed!.Value,
                    sample.ParenthesizedSpeed!.Value, confidence, keys, inputTime));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                _failure = $"Could not record readings: {ex.Message}";
                return;
            }
        }

        _previous = sample;
        _latest = new(last.Frames + 1, last.Accepted + 1, sample, confidence, keys, inputTime);
    }

    /// <summary>Stops capture and movement sampling.</summary>
    public void Dispose()
    {
        try
        {
            _capture.Dispose();
        }
        finally
        {
            _recorder?.Dispose();
        }
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
}
