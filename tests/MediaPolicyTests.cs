using Xunit;

namespace SeeMe.Tests;

public sealed class MediaPolicyTests
{
    readonly MediaPolicy policy = new();

    [Fact]
    public void EmptyRoomAtStartupNeverPauses()
    {
        Assert.Equal(MediaAction.None, policy.Observe(9000, true, false, 9, 9000, true));
    }

    [Theory]
    [InlineData(2, 3100, true, false)]
    [InlineData(3, 2999, true, false)]
    [InlineData(4, 4000, false, false)]
    [InlineData(3, 3000, true, true)]
    public void PauseRequiresBothThresholdsAndActivePlayback(int misses, int elapsed, bool playing, bool pause)
    {
        policy.Observe(0, true, true, 0, 0, playing);
        Assert.Equal(pause ? MediaAction.Pause : MediaAction.None,
            policy.Observe(elapsed, true, false, misses, elapsed, playing));
        Assert.Equal(pause, policy.Paused);
        Assert.Equal(MediaAction.None, policy.Observe(elapsed + 1000, true, false, misses, elapsed, playing));
    }

    [Fact]
    public void OnlyResumeAfterTwoContinuousSeconds()
    {
        policy.MarkPaused();
        Assert.Equal(MediaAction.None, policy.Observe(0, true, true, 0, 0, false));
        Assert.Equal(MediaAction.None, policy.Observe(1800, true, false, 1, 1800, false));
        Assert.Equal(MediaAction.None, policy.Observe(2000, true, true, 0, 0, false));
        Assert.Equal(MediaAction.None, policy.Observe(3999, true, true, 0, 0, false));
        Assert.Equal(MediaAction.Resume, policy.Observe(4000, true, true, 0, 0, false));
        Assert.Equal(MediaAction.None, policy.Observe(7000, true, true, 0, 0, false));
    }

    [Fact]
    public void DisconnectedCameraResetsReturnTimer()
    {
        policy.MarkPaused();
        policy.Observe(0, true, true, 0, 0, false);
        policy.Observe(1000, false, true, 0, 0, false);
        Assert.Equal(MediaAction.None, policy.Observe(5000, true, true, 0, 0, false));
        Assert.True(policy.Paused);
    }

    [Fact]
    public void ManualPlaybackDoesNotGetToggledOnReturn()
    {
        policy.MarkPaused();
        policy.Observe(0, true, true, 0, 0, true);
        Assert.Equal(MediaAction.None, policy.Observe(3000, true, true, 0, 0, true));
        Assert.False(policy.Paused);
    }

    [Fact]
    public void ManualResumeWhileAwayIsNotImmediatelyPausedAgain()
    {
        policy.Observe(0, true, true, 0, 0, true);
        Assert.Equal(MediaAction.Pause, policy.Observe(3000, true, false, 4, 3000, true));
        Assert.Equal(MediaAction.None, policy.Observe(4000, true, false, 5, 4000, true));
        Assert.Equal(MediaAction.None, policy.Observe(8000, true, false, 8, 8000, true));
        Assert.False(policy.Paused);
    }

    [Fact]
    public void CameraSwitchCannotCarryForwardStalePresence()
    {
        policy.Observe(0, true, true, 0, 0, true);
        policy.ResetCamera();
        Assert.Equal(MediaAction.None, policy.Observe(9000, true, false, 8, 9000, true));
    }
}
