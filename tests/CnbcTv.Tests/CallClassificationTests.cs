using Xunit;

namespace CnbcTv.Tests;

public class CallClassificationTests
{
    [Theory]
    [InlineData(false, false, ActivityState.Inactive)]
    [InlineData(false, true, ActivityState.Inactive)]
    [InlineData(true, false, ActivityState.Unknown)]
    [InlineData(true, true, ActivityState.Active)]
    public void RequiresLeaveAndCallControls(bool leave, bool control, ActivityState expected) =>
        Assert.Equal(expected, CallClassification.Classify(leave, control));

    [Theory]
    [InlineData(CallService.Meet, "meet.google.com/abc-defg-hij", true)]
    [InlineData(CallService.Meet, "https://meet.google.com.evil.example/", false)]
    [InlineData(CallService.Zoom, "https://us02web.zoom.us/wc/join/123", true)]
    [InlineData(CallService.Zoom, "https://zoom.us.evil.example/", false)]
    [InlineData(CallService.Zoom, "https://meet.google.com/", false)]
    [InlineData(CallService.Meet, "not an address", false)]
    public void MatchesOnlyServiceHosts(CallService service, string address, bool expected) =>
        Assert.Equal(expected, CallClassification.MatchesHost(service, address));
}
