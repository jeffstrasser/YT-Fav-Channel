using Xunit;

namespace CnbcTv.Tests;

public class MutePolicyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CallAndRecoveryRestoreManualPreference(bool previouslyMuted)
    {
        var policy = new MutePolicy(previouslyMuted);
        policy.SetPlaybackReady(true);
        policy.UpdateTeams(ActivityState.Inactive);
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
        var policy = new MutePolicy(false);
        policy.SetPlaybackReady(true);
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
        var policy = new MutePolicy(false);
        policy.SetPlaybackReady(true);
        policy.UpdateTeams(ActivityState.Inactive);
        Assert.True(policy.TryToggleManual());
        policy.UpdateTeams(ActivityState.Active);
        policy.UpdateTeams(ActivityState.Unknown);
        policy.UpdateTeams(ActivityState.Inactive);
        Assert.True(policy.EffectiveMuted);
        Assert.True(policy.TryToggleManual());
        Assert.False(policy.EffectiveMuted);
    }
}
