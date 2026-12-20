using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using StrafeTrainer.Core.Input;

namespace StrafeTrainer.Windows.Capture;

/// <summary>Polls only the four practice movement controls while the game and HUD are active.</summary>
internal sealed class MovementSampler : IDisposable
{
    private readonly InputTimeline _history = new();
    private readonly Func<bool> _focused;
    private readonly string _bindings;
    private readonly Thread _worker;
    private readonly TickTimer _clock = new();
    private long _until;
    private volatile bool _stopping;
    private volatile string? _failure;

    internal string? Failure => _failure;

    internal MovementSampler(Func<bool> focused, string bindings)
    {
        _focused = focused;
        _bindings = bindings;
        _worker = new Thread(Poll) { IsBackground = true, Name = "Practice movement" };
        _worker.Start();
    }

    internal void Pause() => Interlocked.Exchange(ref _until, 0);

    internal bool TrySample(double frameTime, out InputSample input)
    {
        input = default;
        if (!_focused())
        {
            Pause();
            return false;
        }

        var now = Stopwatch.GetTimestamp();
        Interlocked.Exchange(ref _until, now + Stopwatch.Frequency / 20);
        if (!_history.TryGetAt(frameTime, out input))
        {
            // Preserve a separately timestamped observation, but never grade it as aligned.
            input = new InputSample(now / (double)Stopwatch.Frequency, ReadControls(), true);
        }

        return true;
    }

    private void Poll()
    {
        var active = false;
        while (!_stopping)
        {
            try
            {
                _clock.WaitForTick();
            }
            catch (Win32Exception ex)
            {
                _failure = $"Movement timer failed: {ex.Message}";
                return;
            }

            var now = Stopwatch.GetTimestamp();
            if (now >= Interlocked.Read(ref _until) || !_focused())
            {
                if (active)
                {
                    _history.Clear();
                    active = false;
                }

                continue;
            }

            _history.Add(now / (double)Stopwatch.Frequency, ReadControls());
            active = true;
        }
    }

    private MovementKeys ReadControls()
    {
        MovementKeys Held(int index, MovementKeys direction) =>
            GetAsyncKeyState(_bindings[index]) < 0 ? direction : MovementKeys.None;
        return Held(0, MovementKeys.Forward) | Held(1, MovementKeys.Left)
            | Held(2, MovementKeys.Back) | Held(3, MovementKeys.Right);
    }

    /// <summary>Stops observation before the capture resources are released.</summary>
    public void Dispose()
    {
        _stopping = true;
        _worker.Join();
        _clock.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    private sealed class TickTimer : WaitHandle
    {
        private long _deadline;

        internal TickTimer()
        {
            const uint highResolution = 2, synchronizeAndModify = 0x100002;
            SafeWaitHandle = CreateWaitableTimerExW(0, 0, highResolution, synchronizeAndModify);
            if (SafeWaitHandle.IsInvalid)
            {
                var error = new Win32Exception(Marshal.GetLastWin32Error());
                Dispose();
                throw error;
            }
        }

        internal void WaitForTick()
        {
            // A periodic Windows timer can drift. Target the next QPC deadline, skipping missed polls.
            var now = Stopwatch.GetTimestamp();
            var interval = Stopwatch.Frequency / 1000;
            _deadline += interval;
            if (_deadline <= now)
            {
                _deadline = now + interval;
            }

            var dueTime = -Math.Max(1, (_deadline - now) * TimeSpan.TicksPerSecond / Stopwatch.Frequency);
            if (!SetWaitableTimer(SafeWaitHandle, ref dueTime, 0, 0, 0, false))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            WaitOne();
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern SafeWaitHandle CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long dueTime, int period,
            nint callback, nint state, bool resume);
    }
}
