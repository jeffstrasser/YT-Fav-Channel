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
        policy.UpdateZoomBrowser(ActivityState.Inactive);
        policy.UpdateMeet(ActivityState.Inactive);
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
    public void LeavingCallDoesNotUnmuteAnUnavailableBrowser()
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
    public void OverlappingCallsAndUnknownDetectorsRemainLockedUntilAllClear()
    {
        var policy = Ready();
        policy.UpdateTeams(ActivityState.Active);
        policy.UpdateZoomDesktop(ActivityState.Active);
        policy.UpdateZoomBrowser(ActivityState.Unknown);
        policy.UpdateMeet(ActivityState.Active);
        policy.UpdateTeams(ActivityState.Inactive);
        policy.UpdateZoomDesktop(ActivityState.Inactive);
        policy.UpdateMeet(ActivityState.Inactive);
        Assert.True(policy.EffectiveMuted);
        Assert.False(policy.TryToggleManual());
        policy.UpdateZoomBrowser(ActivityState.Inactive);
        Assert.False(policy.EffectiveMuted);
    }

    [Fact]
    public void NewDetectorsStartUnknownAndPreserveManualMute()
    {
        var policy = new MutePolicy(true);
        policy.SetPlaybackReady(true);
        policy.UpdateTeams(ActivityState.Inactive);
        Assert.True(policy.Enforced);
        policy.UpdateZoomDesktop(ActivityState.Inactive);
        policy.UpdateZoomBrowser(ActivityState.Inactive);
        policy.UpdateMeet(ActivityState.Active);
        policy.UpdateMeet(ActivityState.Inactive);
        Assert.False(policy.Enforced);
        Assert.True(policy.EffectiveMuted);
    }
}
