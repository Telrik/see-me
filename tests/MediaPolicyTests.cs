using Xunit;

namespace SeeMe.Tests;

public sealed class MediaPolicyTests
{
    readonly MediaPolicy policy = new();

    [Fact]
    public void EmptyRoomAtStartupNeverPauses()
    {
        Assert.Equal(MediaAction.None, policy.Observe(9000, true, false, true));
    }

    [Fact]
    public void FirstEmptyFramePausesOnceWithoutAGracePeriod()
    {
        policy.Observe(0, true, true, true);
        Assert.Equal(MediaAction.Pause, policy.Observe(50, true, false, true));
        Assert.True(policy.Paused);
        Assert.Equal(MediaAction.None, policy.Observe(300, true, false, false));
        Assert.True(policy.Paused);
    }

    [Fact]
    public void NeverResumeAPlayerPausedByTheUser()
    {
        policy.Observe(0, true, true, true);
        Assert.Equal(MediaAction.None, policy.Observe(250, true, false, false));
        for (int t = 500; t <= 5500; t += 250)
            Assert.Equal(MediaAction.None, policy.Observe(t, true, true, false));
        Assert.False(policy.Paused);
    }

    [Fact]
    public void OnlyResumeAfterFourContinuousSeconds()
    {
        policy.MarkPaused();
        for (int t = 0; t < 4000; t += 250)
            Assert.Equal(MediaAction.None, policy.Observe(t, true, true, false));
        Assert.True(policy.ConfirmingReturn);
        Assert.Equal(MediaAction.None, policy.Observe(3999, true, true, false));
        Assert.Equal(MediaAction.Resume, policy.Observe(4000, true, true, false));
        Assert.False(policy.ConfirmingReturn);
        Assert.Equal(MediaAction.None, policy.Observe(4250, true, true, false));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void MissOrFailedReadBreaksTheWholeStreak(bool available, bool present)
    {
        policy.MarkPaused();
        for (int t = 0; t < 3900; t += 250)
            Assert.Equal(MediaAction.None, policy.Observe(t, true, true, false));
        Assert.Equal(MediaAction.None, policy.Observe(3900, available, present, false));
        Assert.False(policy.ConfirmingReturn);
        for (int t = 4000; t < 8000; t += 250)
            Assert.Equal(MediaAction.None, policy.Observe(t, true, true, false));
        Assert.Equal(MediaAction.Resume, policy.Observe(8000, true, true, false));
    }

    [Fact]
    public void ElapsedTimeAloneDoesNotCountAsContinuedPresence()
    {
        policy.MarkPaused();
        policy.Observe(0, true, true, false);
        Assert.Equal(MediaAction.None, policy.Observe(5000, true, true, false));
        Assert.True(policy.Paused);
    }

    [Fact]
    public void NoPauseOnFailedRead()
    {
        policy.Observe(0, true, true, true);
        Assert.Equal(MediaAction.None, policy.Observe(250, false, false, true));
        Assert.False(policy.Paused);
    }

    [Fact]
    public void ManualPlaybackDoesNotGetToggledOnReturn()
    {
        policy.MarkPaused();
        policy.Observe(0, true, true, true);
        Assert.Equal(MediaAction.None, policy.Observe(3000, true, true, true));
        Assert.False(policy.Paused);
    }

    [Fact]
    public void ManualResumeWhileAwayIsNotImmediatelyPausedAgain()
    {
        policy.Observe(0, true, true, true);
        Assert.Equal(MediaAction.Pause, policy.Observe(250, true, false, true));
        Assert.Equal(MediaAction.None, policy.Observe(4000, true, false, true));
        Assert.Equal(MediaAction.None, policy.Observe(8000, true, false, true));
        Assert.False(policy.Paused);
    }

    [Fact]
    public void CameraSwitchCannotCarryForwardStalePresence()
    {
        policy.Observe(0, true, true, true);
        policy.ResetCamera();
        Assert.Equal(MediaAction.None, policy.Observe(9000, true, false, true));
    }

    [Fact]
    public void CameraSwitchRestartsConfirmationWithoutLosingPauseOwnership()
    {
        policy.MarkPaused();
        for (int t = 0; t < 4000; t += 250) policy.Observe(t, true, true, false);
        policy.ResetCamera();
        Assert.False(policy.ConfirmingReturn);
        Assert.Equal(MediaAction.None, policy.Observe(4000, true, true, false));
        Assert.True(policy.Paused);
    }
}
