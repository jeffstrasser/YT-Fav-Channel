using Xunit;

namespace CnbcTv.Tests;

public class MutePolicyTests
{
    private static MutePolicy Idle(bool muted = false)
    {
        var policy = new MutePolicy(muted);
        policy.UpdateTeams(ActivityState.Inactive);
        policy.UpdateZoomDesktop(ActivityState.Inactive);
        return policy;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CallAllowsManualUnmuteAndRestoresThePreCallPreference(bool previouslyMuted)
    {
        var policy = Idle(previouslyMuted);
        policy.UpdateTeams(ActivityState.Active);
        Assert.True(policy.EffectiveMuted);
        policy.ToggleManual();
        Assert.False(policy.EffectiveMuted);
        Assert.Equal(previouslyMuted, policy.UserMuted);
        policy.UpdateTeams(ActivityState.Active);
        Assert.False(policy.EffectiveMuted);
        policy.UpdateTeams(ActivityState.Unknown);
        Assert.False(policy.HasActiveCall);
        Assert.Equal(previouslyMuted, policy.EffectiveMuted);
        policy.UpdateTeams(ActivityState.Inactive);
        Assert.Equal(previouslyMuted, policy.EffectiveMuted);
        Assert.Equal(previouslyMuted, policy.UserMuted);
    }

    [Fact]
    public void ANewCallMutesAgainAfterThePreviousCallWasOverridden()
    {
        var policy = Idle();
        policy.UpdateTeams(ActivityState.Active);
        policy.ToggleManual();
        Assert.False(policy.EffectiveMuted);
        policy.UpdateTeams(ActivityState.Inactive);
        Assert.False(policy.EffectiveMuted);
        policy.UpdateZoomDesktop(ActivityState.Active);
        Assert.True(policy.EffectiveMuted);
        policy.ToggleManual();
        Assert.False(policy.EffectiveMuted);
    }

    [Fact]
    public void ManualMuteSurvivesCallAndDetectorFailure()
    {
        var policy = Idle();
        policy.ToggleManual();
        policy.UpdateTeams(ActivityState.Active);
        policy.UpdateTeams(ActivityState.Unknown);
        policy.UpdateTeams(ActivityState.Inactive);
        Assert.True(policy.EffectiveMuted);
        policy.ToggleManual();
        Assert.False(policy.EffectiveMuted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OverlappingCallsAndRepeatedScansDoNotCancelManualUnmute(bool previouslyMuted)
    {
        var policy = Idle(previouslyMuted);
        policy.UpdateTeams(ActivityState.Active);
        policy.ToggleManual();
        Assert.False(policy.EffectiveMuted);
        policy.UpdateZoomDesktop(ActivityState.Active);
        policy.UpdateTeams(ActivityState.Inactive);
        Assert.True(policy.HasActiveCall);
        Assert.False(policy.EffectiveMuted);
        policy.UpdateZoomDesktop(ActivityState.Active);
        Assert.False(policy.EffectiveMuted);
        policy.UpdateZoomDesktop(ActivityState.Unknown);
        Assert.False(policy.HasActiveCall);
        Assert.Equal(previouslyMuted, policy.EffectiveMuted);
        policy.UpdateZoomDesktop(ActivityState.Inactive);
        Assert.Equal(previouslyMuted, policy.EffectiveMuted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnknownDetectorsNeverChangeMuteAndManualControlWorksBeforePlayback(bool previouslyMuted)
    {
        var policy = new MutePolicy(previouslyMuted);
        Assert.False(policy.HasActiveCall);
        Assert.Equal(previouslyMuted, policy.EffectiveMuted);
        policy.ToggleManual();
        Assert.Equal(!previouslyMuted, policy.EffectiveMuted);
        policy.UpdateTeams(ActivityState.Unknown);
        policy.UpdateZoomDesktop(ActivityState.Unknown);
        Assert.Equal(!previouslyMuted, policy.EffectiveMuted);
        policy.UpdateTeams(ActivityState.Inactive);
        Assert.False(policy.HasActiveCall);
        policy.UpdateZoomDesktop(ActivityState.Inactive);
        Assert.False(policy.HasActiveCall);
        Assert.Equal(!previouslyMuted, policy.EffectiveMuted);
    }

    [Theory]
    [InlineData(ActivityState.Active, ActivityState.Unknown)]
    [InlineData(ActivityState.Unknown, ActivityState.Active)]
    public void DetectedCallTurnsMuteOnButNeverLocksIt(ActivityState teams, ActivityState zoom)
    {
        var policy = Idle();
        policy.UpdateTeams(teams);
        policy.UpdateZoomDesktop(zoom);
        Assert.True(policy.HasActiveCall);
        Assert.True(policy.EffectiveMuted);
        policy.ToggleManual();
        Assert.False(policy.EffectiveMuted);
        policy.UpdateTeams(teams);
        policy.UpdateZoomDesktop(zoom);
        Assert.False(policy.EffectiveMuted);
        policy.ToggleManual();
        Assert.True(policy.EffectiveMuted);
    }

    [Fact]
    public void SwitchingActiveClientsInOneScanDoesNotCancelTheManualOverride()
    {
        var policy = Idle();
        policy.UpdateCalls(ActivityState.Active, ActivityState.Inactive);
        policy.ToggleManual();
        policy.UpdateCalls(ActivityState.Inactive, ActivityState.Active);
        Assert.True(policy.HasActiveCall);
        Assert.False(policy.EffectiveMuted);
        policy.UpdateCalls(ActivityState.Active, ActivityState.Inactive);
        Assert.False(policy.EffectiveMuted);
        policy.UpdateCalls(ActivityState.Inactive, ActivityState.Inactive);
        Assert.False(policy.EffectiveMuted);
        policy.UpdateCalls(ActivityState.Inactive, ActivityState.Active);
        Assert.True(policy.EffectiveMuted);
    }

    [Fact]
    public void ManualChangesDuringACallDoNotOverwriteTheSavedOutsideCallPreference()
    {
        var policy = new MutePolicy(false);
        policy.UpdateTeams(ActivityState.Active);
        policy.ToggleManual();
        policy.ToggleManual();
        Assert.True(policy.EffectiveMuted);
        Assert.False(policy.UserMuted);
        policy.UpdateTeams(ActivityState.Inactive);
        Assert.False(policy.EffectiveMuted);
        policy.ToggleManual();
        Assert.True(policy.UserMuted);
    }
}
