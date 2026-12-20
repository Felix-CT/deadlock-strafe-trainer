using StrafeTrainer.Core.Input;

namespace StrafeTrainer.Core.Tests.Input;

public class InputTimelineTests
{
    [Fact]
    public void DelayedFrameUsesItsOwnSideNotLaterReversal()
    {
        var history = new InputTimeline();
        for (var i = 0; i <= 400; i++)
        {
            history.Add(i * 0.001, i < 390 ? MovementKeys.Left : MovementKeys.Right);
        }

        Assert.True(history.TryGetAt(0.3895, out var before));
        Assert.Equal(MovementKeys.Left, before.Keys);
        Assert.False(before.Uncertain);
        Assert.True(history.TryGetAt(0.3935, out var after));
        Assert.Equal(MovementKeys.Right, after.Keys);
        Assert.True(after.Uncertain);
        Assert.False(history.TryGetAt(0.001, out _));
    }

    [Fact]
    public void NeverExtrapolatesAcrossGapsOrFocusChanges()
    {
        var history = new InputTimeline();
        history.Add(1, MovementKeys.Forward);
        history.Add(1.1, MovementKeys.Forward);
        Assert.False(history.TryGetAt(1.05, out _));
        Assert.True(history.TryGetAt(1.101, out var sample));
        Assert.True(sample.Uncertain);
        history.Clear();
        Assert.False(history.TryGetAt(1.101, out _));
        history.Add(2, MovementKeys.None);
        Assert.Throws<ArgumentException>(() => history.Add(1.9, MovementKeys.Left));
    }
}
