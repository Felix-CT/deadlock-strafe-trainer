using System.Text.Json;
using System.Text.Json.Serialization;
using StrafeTrainer.Core.Input;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>Writes local numeric practice data and streams it back in capture order.</summary>
public sealed class SessionRecorder : IDisposable
{
    private static readonly JsonSerializerOptions Options = new()
    {
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private readonly StreamWriter _writer;
    private SessionFrame? _previous;

    /// <summary>Creates a new JSON Lines file. An existing session is never overwritten.</summary>
    public SessionRecorder(string path)
    {
        _writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
    }

    /// <summary>Appends a validated reading. Only call from the capture thread.</summary>
    public void Append(SessionFrame frame)
    {
        Validate(frame, _previous);
        _writer.WriteLine(JsonSerializer.Serialize(frame, Options));
        _previous = frame;
    }

    /// <summary>Reads a session without skipping corrupt, missing or out-of-order fields.</summary>
    public static IEnumerable<SessionFrame> Replay(string path)
    {
        SessionFrame? previous = null;
        var number = 0;
        foreach (var line in File.ReadLines(path))
        {
            number++;
            SessionFrame frame;
            try
            {
                frame = JsonSerializer.Deserialize<SessionFrame>(line, Options)
                    ?? throw new JsonException("Expected a frame.");
                Validate(frame, previous);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            {
                throw new InvalidDataException($"Invalid session line {number}: {ex.Message}", ex);
            }

            previous = frame;
            yield return frame;
        }

        if (previous is null)
        {
            throw new InvalidDataException("No accepted frames in this session.");
        }
    }

    private static void Validate(SessionFrame frame, SessionFrame? previous)
    {
        const MovementKeys allowed = MovementKeys.Forward | MovementKeys.Back | MovementKeys.Left | MovementKeys.Right;
        if (frame.Sequence < 1 || !double.IsFinite(frame.Time) || frame.Time < 0
            || !double.IsFinite(frame.InputTime) || frame.InputTime < 0
            || !(Math.Abs(frame.X) < 100000 && Math.Abs(frame.Y) < 100000 && Math.Abs(frame.Z) < 100000)
            || !(frame.Yaw is > -180 and <= 180 && frame.Speed is >= 0 and < 10000
                && frame.HeldSpeed is >= 0 and < 10000 && frame.Confidence is >= 0 and <= 1)
            || (frame.Keys & ~allowed) != 0)
        {
            throw new InvalidDataException("Reading outside the supported showpos or input range.");
        }

        if (previous is not null && (frame.Sequence <= previous.Sequence || frame.Time <= previous.Time))
        {
            throw new InvalidDataException("Frame sequence and capture time must both increase.");
        }
    }

    /// <summary>Flushes pending readings and closes the file.</summary>
    public void Dispose() => _writer.Dispose();
}
