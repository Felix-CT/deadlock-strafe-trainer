using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Tests.Telemetry;

public sealed class SessionRecorderTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.session.jsonl");
    private readonly SessionFrame _first = new(1, 10, 0, 0, 0, 89.66, 500, 600, 0.9, MovementKeys.Left, 10.01);

    [Fact]
    public void ReplayPreservesTimeKeysAndGapsAndCannotOverwrite()
    {
        var next = _first with { Sequence = 3, Time = 10.02, Keys = MovementKeys.Right, X = 4, InputUncertain = true };
        using (var recorder = new SessionRecorder(_path))
        {
            recorder.Append(_first);
            recorder.Append(next);
        }

        Assert.Throws<IOException>(() => new SessionRecorder(_path));
        var frames = SessionRecorder.Replay(_path).ToArray();
        Assert.Equal([_first, next], frames);
        Assert.False(frames[1].TryGetMotion(frames[0], out _));
        Assert.Equal(600, frames[0].ToSample().ParenthesizedSpeed);
    }

    [Fact]
    public void ProjectsCurrentSpeedNotHeldSpeedAndRejectsDuplicatePositions()
    {
        var next = _first with { Sequence = 2, Time = 10.01, X = -3, Z = 4 };
        Assert.True(next.TryGetMotion(_first, out var velocity));
        Assert.Equal(-300, velocity.X, 6);
        Assert.Equal(180, velocity.HeadingDegrees);
        Assert.False((next with { X = 0 }).TryGetMotion(_first, out _));
        Assert.False((next with { Time = 10.2 }).TryGetMotion(_first, out _));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("truncated")]
    public void ReplayIdentifiesBadLineInsteadOfSkippingIt(string invalid)
    {
        using (var recorder = new SessionRecorder(_path))
        {
            recorder.Append(_first);
            Assert.Throws<InvalidDataException>(() => recorder.Append(_first));
        }

        File.AppendAllText(_path, invalid);
        var error = Assert.Throws<InvalidDataException>(() => SessionRecorder.Replay(_path).ToArray());
        Assert.Contains("line 2", error.Message);
    }

    public void Dispose() => File.Delete(_path);
}
