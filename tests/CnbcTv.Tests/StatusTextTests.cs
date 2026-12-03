using Xunit;

namespace CnbcTv.Tests;

public class StatusTextTests
{
    [Theory]
    [InlineData("Update failed: GitHub update information is unavailable (HTTP 404). The repository may be private.",
        "Update failed.")]
    [InlineData("TV mute could not be applied: A very long exception.\r\nProtection is not confirmed.",
        "TV mute could not be applied.")]
    [InlineData("CNBC live link was not found. No alternate stream was substituted.",
        "CNBC live link was not found.")]
    [InlineData("Browser process failed (BrowserProcessExited); mute cannot be confirmed. Restart CNBC TV.",
        "Browser process failed (BrowserProcessExited).")]
    public void ErrorsShowTheirSummaryInsteadOfTechnicalDetails(string detail, string summary) =>
        Assert.Equal(summary, StatusText.SummarizeError(detail));

    [Fact]
    public void UnstructuredErrorsStillFitACompactStatus()
    {
        var summary = StatusText.SummarizeError(new string('x', 500));
        Assert.NotNull(summary);
        Assert.Equal(100, summary.Length);
        Assert.EndsWith("...", summary);
    }
}
