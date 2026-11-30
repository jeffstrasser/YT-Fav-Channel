using Xunit;

namespace CnbcTv.Tests;

public class WindowPlacementTests
{
    [Fact]
    public void DisconnectedMonitorClampsEntireWindowIntoWorkArea()
    {
        var saved = new PixelBounds(-2400, -500, 1200, 800, 144);
        var work = new PixelBounds(0, 0, 1920, 1040, 96);
        var restored = saved.Fit(work, 96);
        Assert.Equal(new PixelBounds(0, 0, 800, 533, 96), restored);
    }

    [Fact]
    public void NegativeMonitorCoordinatesAndDpiScaleArePreserved()
    {
        var saved = new PixelBounds(-1700, 100, 800, 450, 96);
        var work = new PixelBounds(-2560, 0, 2560, 1400, 144);
        var restored = saved.Fit(work, 144);
        Assert.Equal(new PixelBounds(-1700, 100, 1200, 675, 144), restored);
    }

    [Fact]
    public void TinyWorkAreaStillKeepsControlsReachable()
    {
        var restored = new PixelBounds(900, 900, 1800, 1200, 96)
            .Fit(new PixelBounds(0, 0, 400, 240, 96), 96);
        Assert.Equal(new PixelBounds(0, 0, 400, 240, 96), restored);
    }
}
