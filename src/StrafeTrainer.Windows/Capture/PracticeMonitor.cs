using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Overlay;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Windows.Capture;

/// <summary>One explicitly armed practice session. Access to game pixels never leaves the capture thread.</summary>
internal sealed class PracticeMonitor : IDisposable
{
    private readonly WindowCapture _capture = new();
    private readonly nint _window;
    private readonly string? _recordPath;
    private readonly OverlayPipeline? _coach;
    private SessionRecorder? _recorder;
    private MovementSampler? _input;
    private MovementSample? _previous;
    private volatile string? _failure;
    private volatile Snapshot _latest = new(0, 0, null, 0, MovementKeys.None, 0);
    private volatile Coaching? _coaching;

    internal sealed record Snapshot(int Frames, int Accepted, MovementSample? Sample,
        double Confidence, MovementKeys Keys, double InputTime);

    /// <summary>The overlay frame for the latest accepted reading and when it was published.</summary>
    private sealed record Coaching(OverlayFrame Frame, long Timestamp);

    internal Snapshot Latest => _latest;

    /// <summary>
    /// What the live overlay may draw now: null while unfocused, failed, without coaching or when
    /// no reading was accepted recently; the cue expires per <see cref="OverlayFreshness"/>.
    /// </summary>
    internal OverlayFrame? Overlay
    {
        get
        {
            if (_coaching is not { } coaching || Failure is not null || !IsForeground)
            {
                return null;
            }

            return OverlayFreshness.Apply(coaching.Frame, Stopwatch.GetElapsedTime(coaching.Timestamp).TotalSeconds);
        }
    }

    /// <summary>The captured game window.</summary>
    internal nint Window => _window;
    internal string? Failure => _failure ?? _input?.Failure;
    internal bool IsForeground => GetForegroundWindow() == _window;

    /// <param name="window">The focused Deadlock window.</param>
    /// <param name="recordPath">Where to save readings, or null to keep nothing.</param>
    /// <param name="coach">Whether to run the coaching pipeline for the live overlay (Default profile).</param>
    internal PracticeMonitor(nint window, string? recordPath, bool coach)
    {
        _window = window;
        _recordPath = recordPath;
        _coach = coach ? new OverlayPipeline(HeroProfiles.Default) : null;
        _capture.Failed += message => _failure = message;
        _capture.Frame += Read;
    }

    internal void Start(string bindings)
    {
        _input = new MovementSampler(() => IsForeground, bindings);
        _capture.Start(_window);
    }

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
        if (!IsForeground || Failure is not null)
        {
            _input!.Pause();
            _previous = null;
            _coaching = null;
            return;
        }

        var last = _latest;
        if (!GlyphReader.TryRead(pixels, time, _previous, out var sample, out var confidence))
        {
            // Keep sampling input: the estimator bridges short gaps, and the sampler stops by
            // itself once no reading has asked for input for 50 ms.
            _latest = new(last.Frames + 1, last.Accepted, null, 0, MovementKeys.None, 0);
            return;
        }

        if (!_input!.TrySample(time, out var input))
        {
            _previous = null;
            _coaching = null;
            return;
        }

        if (_recordPath is not null)
        {
            try
            {
                _recorder ??= new SessionRecorder(_recordPath);
                _recorder.Append(new SessionFrame(last.Frames + 1, time, sample.Position.X, sample.Position.Y,
                    sample.Position.Z, sample.ViewYawDegrees, sample.Speed!.Value,
                    sample.ParenthesizedSpeed!.Value, confidence, input.Keys, input.Time)
                {
                    InputUncertain = input.Uncertain,
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                _failure = $"Could not record readings: {ex.Message}";
                return;
            }
        }

        _previous = sample;
        if (_coach is not null)
        {
            // Rejected reads leave this untouched, so its age alone turns a live cue into a held one.
            _coaching = new(_coach.Update(last.Frames + 1, sample, input, confidence), Stopwatch.GetTimestamp());
        }

        _latest = new(last.Frames + 1, last.Accepted + 1, sample, confidence, input.Keys, input.Time);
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
            _input?.Dispose();
            _recorder?.Dispose();
        }
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
}
