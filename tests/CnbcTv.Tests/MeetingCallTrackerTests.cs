using Xunit;

namespace CnbcTv.Tests;

public class MeetingCallTrackerTests
{
    private static readonly MeetingWindow First = new(7, new IntPtr(101));
    private static readonly MeetingWindow Second = new(7, new IntPtr(102));
    private static readonly MeetingObservation Idle = new(true, true, false, false, false, []);

    [Theory]
    [InlineData("Teams", false)]
    [InlineData("Teams", true)]
    [InlineData("Zoom", false)]
    [InlineData("Zoom", true)]
    public void SubmenusKeepTrackingTheMeetingWithoutOverridingManualUnmute(string application, bool manuallyMuted)
    {
        var tracker = new MeetingCallTracker(application);
        var policy = new MutePolicy(manuallyMuted);
        policy.UpdateTeams(ActivityState.Inactive);
        policy.UpdateZoomDesktop(ActivityState.Inactive);
        Action<ActivityState> update = application == "Teams" ? policy.UpdateTeams : policy.UpdateZoomDesktop;
        var open = new HashSet<MeetingWindow> { First };

        update(tracker.Evaluate(Idle with { CallWindows = [First] }, open.Contains).State);
        Assert.True(policy.EffectiveMuted);
        policy.ToggleManual();
        Assert.False(policy.EffectiveMuted);
        foreach (var observation in new[] { Idle, Idle with { Partial = true }, Idle with { Accessible = false }, Idle })
        {
            var snapshot = tracker.Evaluate(observation, open.Contains);
            Assert.Equal(ActivityState.Active, snapshot.State);
            Assert.Contains("Retaining meeting detection", snapshot.Detail);
            update(snapshot.State);
            Assert.True(policy.HasActiveCall);
            Assert.False(policy.EffectiveMuted);
        }

        update(tracker.Evaluate(Idle with { CallWindows = [First] }, open.Contains).State);
        Assert.False(policy.EffectiveMuted);
        open.Clear();
        update(tracker.Evaluate(Idle, open.Contains).State);
        Assert.False(policy.HasActiveCall);
        Assert.Equal(manuallyMuted, policy.EffectiveMuted);
        policy.ToggleManual();
        Assert.Equal(!manuallyMuted, policy.EffectiveMuted);
    }

    [Theory]
    [InlineData("Teams")]
    [InlineData("Zoom")]
    public void UnrecognizedSettingsOrMenusDoNotEstablishACall(string application)
    {
        var tracker = new MeetingCallTracker(application);
        Assert.Equal(ActivityState.Inactive, tracker.Evaluate(Idle, _ => true).State);
        Assert.Equal(ActivityState.Unknown, tracker.Evaluate(Idle with { Partial = true }, _ => true).State);
        Assert.Equal(ActivityState.Unknown, tracker.Evaluate(Idle with { Accessible = false }, _ => true).State);
        Assert.Equal(ActivityState.Unknown, tracker.Unavailable("Scan failed.", _ => true).State);
        Assert.Equal(ActivityState.Inactive, tracker.Evaluate(Idle, _ => true).State);
    }

    [Theory]
    [InlineData("Teams")]
    [InlineData("Zoom")]
    public void TimeoutAndFailureFallbacksKeepTrackingAndReleaseClosedWindows(string application)
    {
        var tracker = new MeetingCallTracker(application);
        var open = new HashSet<MeetingWindow> { First };
        var slot = new MainWindow.DetectorSlot(application,
            () => tracker.Evaluate(Idle, open.Contains),
            detail => tracker.Unavailable(detail, open.Contains));
        slot.Set(tracker.Evaluate(Idle with { CallWindows = [First] }, open.Contains));

        foreach (var detail in new[] { "Scan timed out.", "Scan completed too late.", "Scan failed." })
        {
            slot.SetUnavailable(detail);
            Assert.Equal(ActivityState.Active, slot.Snapshot.State);
            Assert.Contains(detail, slot.Snapshot.Detail);
        }

        open.Clear();
        slot.SetUnavailable("Still timed out.");
        Assert.Equal(ActivityState.Unknown, slot.Snapshot.State);
        Assert.Contains("Still timed out.", slot.Snapshot.Detail);
        Assert.Equal(ActivityState.Inactive, tracker.Evaluate(Idle, open.Contains).State);
    }

    [Theory]
    [InlineData("Teams")]
    [InlineData("Zoom")]
    public void MultipleMeetingsRemainActiveUntilTheLastWindowCloses(string application)
    {
        var tracker = new MeetingCallTracker(application);
        var open = new HashSet<MeetingWindow> { First, Second };
        Assert.Equal(ActivityState.Active,
            tracker.Evaluate(Idle with { Partial = true, CallWindows = [First, Second] }, open.Contains).State);
        open.Remove(First);
        Assert.Equal(ActivityState.Active, tracker.Evaluate(Idle, open.Contains).State);
        open.Clear();
        Assert.Equal(ActivityState.Inactive, tracker.Evaluate(Idle, open.Contains).State);
    }

    [Theory]
    [InlineData("Teams")]
    [InlineData("Zoom")]
    public void ClosedOrReusedWindowAndStaleResultsCannotResurrectCall(string application)
    {
        var tracker = new MeetingCallTracker(application);
        var open = new HashSet<MeetingWindow> { First };
        tracker.Evaluate(Idle with { CallWindows = [First] }, open.Contains);
        open.Clear();
        open.Add(First with { ProcessId = 99 });
        Assert.Equal(ActivityState.Inactive,
            tracker.Evaluate(Idle with { CallWindows = [First] }, open.Contains).State);
        Assert.Equal(ActivityState.Unknown, tracker.Unavailable("Scan failed.", open.Contains).State);
    }

    [Theory]
    [InlineData("Teams")]
    [InlineData("Zoom")]
    public void ProcessExitClearsPreviouslyRecognizedMeeting(string application)
    {
        var tracker = new MeetingCallTracker(application);
        tracker.Evaluate(Idle with { CallWindows = [First] }, _ => true);
        Assert.Equal(ActivityState.Inactive, tracker.Evaluate(Idle with { Running = false }, _ => true).State);
        Assert.Equal(ActivityState.Inactive, tracker.Evaluate(Idle, _ => true).State);
    }

    [Fact]
    public void UntrackedSharingDoesNotBecomeInactiveWhenItsControlsDisappear()
    {
        var tracker = new MeetingCallTracker("Teams");
        Assert.Equal(ActivityState.Active, tracker.Evaluate(Idle with { Sharing = true }, _ => false).State);
        Assert.Equal(ActivityState.Unknown, tracker.Evaluate(Idle, _ => false).State);
        Assert.Equal(ActivityState.Inactive, tracker.Evaluate(Idle with { Running = false }, _ => false).State);
    }

    [Fact]
    public void SharingThatOutlivesTheMeetingWindowStaysUnknownWhenSharingStops()
    {
        var tracker = new MeetingCallTracker("Teams");
        var open = new HashSet<MeetingWindow> { First };
        tracker.Evaluate(Idle with { CallWindows = [First] }, open.Contains);
        open.Clear();
        Assert.Equal(ActivityState.Active, tracker.Evaluate(Idle with { Sharing = true }, open.Contains).State);
        Assert.Equal(ActivityState.Unknown, tracker.Evaluate(Idle, open.Contains).State);
    }

    [Theory]
    [InlineData("Teams")]
    [InlineData("Zoom")]
    public void RecognizedMeetingCanRecoverFromAnInitiallyUntrackedCall(string application)
    {
        var tracker = new MeetingCallTracker(application);
        var open = new HashSet<MeetingWindow> { First };
        Assert.Equal(ActivityState.Active, tracker.Evaluate(Idle with { UntrackedCall = true }, open.Contains).State);
        Assert.Equal(ActivityState.Unknown, tracker.Evaluate(Idle, open.Contains).State);
        Assert.Equal(ActivityState.Active, tracker.Evaluate(Idle with { CallWindows = [First] }, open.Contains).State);
        open.Clear();
        Assert.Equal(ActivityState.Inactive, tracker.Evaluate(Idle, open.Contains).State);
    }

    [Fact]
    public void UntrackedCallDoesNotClearWhenAnotherTrackedWindowCloses()
    {
        var tracker = new MeetingCallTracker("Teams");
        var open = new HashSet<MeetingWindow> { First };
        tracker.Evaluate(Idle with { CallWindows = [First], UntrackedCall = true }, open.Contains);
        open.Clear();
        Assert.Equal(ActivityState.Unknown, tracker.Evaluate(Idle, open.Contains).State);
    }
}
