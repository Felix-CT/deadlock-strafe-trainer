namespace StrafeTrainer.Core.Input;

/// <summary>A movement-only observation on the performance-counter clock, in seconds.</summary>
/// <param name="Time">Time at which the movement keys were sampled.</param>
/// <param name="Keys">Held movement directions.</param>
/// <param name="Uncertain">True during startup, a sampling gap or a recent change of keys.</param>
public readonly record struct InputSample(double Time, MovementKeys Keys, bool Uncertain);

/// <summary>Bounded history for matching delayed HUD frames to earlier movement observations.</summary>
public sealed class InputTimeline
{
    private readonly InputSample[] _history = new InputSample[256];
    private int _next;
    private int _count;
    private double _changed;

    /// <summary>Records a new observation; the first 32 ms of each uninterrupted key state are uncertain.</summary>
    public void Add(double time, MovementKeys keys)
    {
        if (!double.IsFinite(time) || time < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(time));
        }

        lock (_history)
        {
            var last = _history[(_next + _history.Length - 1) % _history.Length];
            if (_count > 0 && time < last.Time)
            {
                throw new ArgumentException("Input time moved backwards.", nameof(time));
            }

            if (_count == 0 || last.Keys != keys || time - last.Time > 0.010)
            {
                _changed = time;
            }

            _history[_next] = new InputSample(time, keys, time - _changed < 0.032);
            _next = (_next + 1) % _history.Length;
            _count = Math.Min(_count + 1, _history.Length);
        }
    }

    /// <summary>Finds the last observation at or before frame time, never carrying input over a 10 ms gap.</summary>
    public bool TryGetAt(double frameTime, out InputSample sample)
    {
        lock (_history)
        {
            for (var i = 1; i <= _count; i++)
            {
                var candidate = _history[(_next + _history.Length - i) % _history.Length];
                if (candidate.Time <= frameTime)
                {
                    if (frameTime - candidate.Time > 0.010)
                    {
                        break;
                    }

                    sample = candidate;
                    return true;
                }
            }
        }

        sample = default;
        return false;
    }

    /// <summary>Discards history when capture or focus is lost.</summary>
    public void Clear()
    {
        lock (_history)
        {
            _count = 0;
        }
    }
}
