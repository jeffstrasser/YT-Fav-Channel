using Xunit;

namespace CnbcTv.Tests;

public class TeamsCallTrackerTests
{
    private static readonly TeamsWindow First = new(7, new IntPtr(101));
    private static readonly TeamsWindow Second = new(7, new IntPtr(102));
    private static readonly TeamsObservation Idle = new(true, true, false, false, false, []);

    [Fact]
    public void CameraEffectsInAKnownMeetingKeepTvMutedUntilMeetingCloses()
    {
        var tracker = new TeamsCallTracker();
        var policy = new MutePolicy(false);
        policy.SetPlaybackReady(true);
        policy.UpdateZoomDesktop(ActivityState.Inactive);
        var open = new HashSet<TeamsWindow> { First };
        policy.UpdateTeams(tracker.Evaluate(Idle with { CallWindows = [First] }, open.Contains).State);
        policy.UpdateTeams(tracker.Evaluate(Idle with { CameraEffectsWindows = [First], Partial = true }, open.Contains).State);
        Assert.Equal(ActivityState.Active, policy.Teams);
        Assert.True(policy.EffectiveMuted);
        Assert.False(policy.TryToggleManual());

        policy.UpdateTeams(tracker.Evaluate(Idle with { CallWindows = [First] }, open.Contains).State);
        Assert.True(policy.EffectiveMuted);
        open.Clear();
        policy.UpdateTeams(tracker.Evaluate(Idle with { CameraEffectsWindows = [First] }, open.Contains).State);
        Assert.Equal(ActivityState.Inactive, policy.Teams);
        Assert.False(policy.EffectiveMuted);
    }

    [Fact]
    public void CameraEffectsOutsideAKnownMeetingDoNotCountAsACall()
    {
        var tracker = new TeamsCallTracker();
        var open = new HashSet<TeamsWindow> { First, Second };
        Assert.Equal(ActivityState.Inactive,
            tracker.Evaluate(Idle with { CameraEffectsWindows = [First] }, open.Contains).State);
        tracker.Evaluate(Idle with { CallWindows = [First] }, open.Contains);
        Assert.Equal(ActivityState.Unknown,
            tracker.Evaluate(Idle with { CameraEffectsWindows = [Second] }, open.Contains).State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HiddenControlsReportUnknownButReleaseManualMute(bool manuallyMuted)
    {
        var tracker = new TeamsCallTracker();
        var policy = new MutePolicy(manuallyMuted);
        policy.SetPlaybackReady(true);
        policy.UpdateZoomDesktop(ActivityState.Inactive);
        var open = new HashSet<TeamsWindow> { First };

        policy.UpdateTeams(tracker.Evaluate(Idle with { CallWindows = [First] }, open.Contains).State);
        Assert.True(policy.EffectiveMuted);
        policy.UpdateTeams(tracker.Evaluate(Idle, open.Contains).State);
        Assert.Equal(ActivityState.Unknown, policy.Teams);
        Assert.False(policy.Enforced);
        Assert.Equal(manuallyMuted, policy.EffectiveMuted);
        Assert.True(policy.TryToggleManual());
        Assert.Equal(!manuallyMuted, policy.EffectiveMuted);
        open.Clear();
        policy.UpdateTeams(tracker.Evaluate(Idle, open.Contains).State);
        Assert.Equal(ActivityState.Inactive, policy.Teams);
        Assert.Equal(!manuallyMuted, policy.EffectiveMuted);
    }

    [Fact]
    public void UnknownScanDoesNotForgetTheMeetingWindow()
    {
        var tracker = new TeamsCallTracker();
        var open = new HashSet<TeamsWindow> { First };
        tracker.Evaluate(Idle with { CallWindows = [First] }, open.Contains);
        Assert.Equal(ActivityState.Unknown, tracker.Evaluate(Idle with { Accessible = false }, open.Contains).State);
        Assert.Equal(ActivityState.Unknown, tracker.Evaluate(Idle, open.Contains).State);
        open.Clear();
        Assert.Equal(ActivityState.Inactive, tracker.Evaluate(Idle, open.Contains).State);
    }

    [Fact]
    public void ActiveMeetingWinsOverPartialControlsAndTracksMultipleWindows()
    {
        var tracker = new TeamsCallTracker();
        var open = new HashSet<TeamsWindow> { First, Second };
        Assert.Equal(ActivityState.Active,
            tracker.Evaluate(Idle with { Partial = true, CallWindows = [First, Second] }, open.Contains).State);
        open.Remove(First);
        Assert.Equal(ActivityState.Unknown, tracker.Evaluate(Idle, open.Contains).State);
        open.Clear();
        Assert.Equal(ActivityState.Inactive, tracker.Evaluate(Idle, open.Contains).State);
    }

    [Fact]
    public void UntrackedSharingDoesNotBecomeInactiveWhenItsControlsDisappear()
    {
        var tracker = new TeamsCallTracker();
        Assert.Equal(ActivityState.Active, tracker.Evaluate(Idle with { Sharing = true }, _ => false).State);
        Assert.Equal(ActivityState.Unknown, tracker.Evaluate(Idle, _ => false).State);
        Assert.Equal(ActivityState.Inactive, tracker.Evaluate(Idle with { Running = false }, _ => false).State);
    }

    [Fact]
    public void SharingThatOutlivesTheMeetingWindowStaysUnknownWhenSharingStops()
    {
        var tracker = new TeamsCallTracker();
        var open = new HashSet<TeamsWindow> { First };
        tracker.Evaluate(Idle with { CallWindows = [First] }, open.Contains);
        open.Clear();
        Assert.Equal(ActivityState.Active, tracker.Evaluate(Idle with { Sharing = true }, open.Contains).State);
        Assert.Equal(ActivityState.Unknown, tracker.Evaluate(Idle, open.Contains).State);
    }

    [Fact]
    public void RecognizedMeetingCanRecoverFromAnInitiallyUntrackedCall()
    {
        var tracker = new TeamsCallTracker();
        var open = new HashSet<TeamsWindow> { First };
        Assert.Equal(ActivityState.Active, tracker.Evaluate(Idle with { UntrackedCall = true }, open.Contains).State);
        Assert.Equal(ActivityState.Unknown, tracker.Evaluate(Idle, open.Contains).State);
        Assert.Equal(ActivityState.Active, tracker.Evaluate(Idle with { CallWindows = [First] }, open.Contains).State);
        open.Clear();
        Assert.Equal(ActivityState.Inactive, tracker.Evaluate(Idle, open.Contains).State);
    }

    [Fact]
    public void UntrackedCallDoesNotClearWhenAnotherTrackedWindowCloses()
    {
        var tracker = new TeamsCallTracker();
        var open = new HashSet<TeamsWindow> { First };
        tracker.Evaluate(Idle with { CallWindows = [First], UntrackedCall = true }, open.Contains);
        open.Clear();
        Assert.Equal(ActivityState.Unknown, tracker.Evaluate(Idle, open.Contains).State);
    }
}
