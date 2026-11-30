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
}
