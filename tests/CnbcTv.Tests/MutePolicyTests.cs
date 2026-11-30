using Xunit;

namespace CnbcTv.Tests;

public class MutePolicyTests
{
    private static MutePolicy Ready(bool muted = false)
    {
        var policy = new MutePolicy(muted);
        policy.SetPlaybackReady(true);
        policy.UpdateTeams(ActivityState.Inactive);
        policy.UpdateZoomDesktop(ActivityState.Inactive);
        return policy;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CallAndRecoveryRestoreManualPreference(bool previouslyMuted)
    {
        var policy = Ready(previouslyMuted);
        policy.UpdateTeams(ActivityState.Active);
        Assert.True(policy.EffectiveMuted);
        Assert.False(policy.TryToggleManual());
        policy.UpdateTeams(ActivityState.Unknown);
        Assert.True(policy.EffectiveMuted);
        policy.UpdateTeams(ActivityState.Inactive);
        Assert.Equal(previouslyMuted, policy.EffectiveMuted);
        Assert.Equal(previouslyMuted, policy.UserMuted);
    }

    [Fact]
    public void LeavingCallDoesNotUnmuteUnavailablePlayback()
    {
        var policy = Ready();
        policy.UpdateTeams(ActivityState.Active);
        policy.SetPlaybackReady(false);
        policy.UpdateTeams(ActivityState.Inactive);
        Assert.True(policy.EffectiveMuted);
        Assert.False(policy.TryToggleManual());
        policy.SetPlaybackReady(true);
        Assert.False(policy.EffectiveMuted);
    }

    [Fact]
    public void ManualMuteSurvivesCallAndDetectorFailure()
    {
        var policy = Ready();
        Assert.True(policy.TryToggleManual());
        policy.UpdateTeams(ActivityState.Active);
        policy.UpdateTeams(ActivityState.Unknown);
        policy.UpdateTeams(ActivityState.Inactive);
        Assert.True(policy.EffectiveMuted);
        Assert.True(policy.TryToggleManual());
        Assert.False(policy.EffectiveMuted);
    }

    [Fact]
    public void AfterTeamsEndsAnActiveOrUnknownZoomCallKeepsMuteLocked()
    {
        var policy = Ready();
        policy.UpdateTeams(ActivityState.Active);
        policy.UpdateZoomDesktop(ActivityState.Active);
        policy.UpdateTeams(ActivityState.Inactive);
        Assert.True(policy.EffectiveMuted);
        policy.UpdateZoomDesktop(ActivityState.Unknown);
        Assert.True(policy.EffectiveMuted);
        Assert.False(policy.TryToggleManual());
        policy.UpdateZoomDesktop(ActivityState.Inactive);
        Assert.False(policy.EffectiveMuted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlaybackAndDesktopDetectorsAreEnoughToRestoreManualMute(bool previouslyMuted)
    {
        var policy = new MutePolicy(previouslyMuted);
        policy.SetPlaybackReady(true);
        policy.UpdateTeams(ActivityState.Inactive);
        Assert.True(policy.Enforced);
        policy.UpdateZoomDesktop(ActivityState.Inactive);
        Assert.False(policy.Enforced);
        Assert.Equal(previouslyMuted, policy.EffectiveMuted);
    }
}
