using SpriteStudio.Core;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class AnimationTests
{
    [Fact]
    public void UsesElapsedMonotonicTimeWithVariableIntervalsAndLoop()
    {
        double now = 0;
        var clock = new AnimationClock(new[] { .125, .375, .5 }, () => now);
        clock.Play();
        now = .124; Assert.Equal(0, clock.FrameIndex);
        now = .125; Assert.Equal(1, clock.FrameIndex);
        now = .5; Assert.Equal(2, clock.FrameIndex);
        now = 3.125; Assert.Equal(1, clock.FrameIndex);
    }

    [Fact]
    public void PauseSpeedSeekAndNonLoopCompletionPreservePosition()
    {
        double now = 10;
        var clock = new AnimationClock(new[] { .25, .25, .5 }, () => now) { Loop = false };
        clock.Play(); now = 10.125; clock.Pause();
        now = 100; Assert.Equal(0, clock.FrameIndex); Assert.False(clock.IsPlaying);
        clock.Speed = 2; clock.Play(); now += .0625; Assert.Equal(1, clock.FrameIndex);
        clock.Seek(2); Assert.Equal(2, clock.FrameIndex);
        now += 1; Assert.Equal(2, clock.FrameIndex); Assert.False(clock.IsPlaying);
        clock.Play(); Assert.Equal(0, clock.FrameIndex);
    }

    [Fact]
    public void RejectsInvalidDurationsSpeedAndSeek()
    {
        foreach (var durations in new[] { Array.Empty<double>(), new[] { 0d }, new[] { double.NaN }, new[] { -1d } })
            Assert.Throws<ArgumentException>(() => new AnimationClock(durations));
        var clock = new AnimationClock(new[] { 1d });
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.Speed = double.NaN);
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.Seek(-1));
    }

    [Fact]
    public void HugeGroupDurationDoesNotEraseFollowingSingleFrameSelection()
    {
        double now = 0;
        var clock = new AnimationClock(new[] { 1e20, .125 }, () => now);
        clock.Seek(1); Assert.Equal(1, clock.FrameIndex);
        clock.Play(); now = .0625; Assert.Equal(1, clock.FrameIndex);
        now = .125; Assert.Equal(0, clock.FrameIndex);
    }
}
