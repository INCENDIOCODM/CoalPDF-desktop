using Xunit;

namespace CoalPDF.Core.Tests;

public sealed class ScrollAndRotationTests
{
    [Fact]
    public void WheelAccumulatesFractionalDeltasOnBothAxesAndClamps()
    {
        Assert.Equal(54, ScrollPhysics.WheelTarget(0, -.5, 600));
        Assert.Equal(81, ScrollPhysics.WheelTarget(54, -.25, 600));
        Assert.Equal(0, ScrollPhysics.WheelTarget(54, 5, 600));
        Assert.Equal(600, ScrollPhysics.WheelTarget(580, -4, 600));
    }

    [Fact]
    public void DampingIsFrameRateIndependentAndSettlesExactly()
    {
        const double target = 108;
        var slow = 0d;
        var fast = 0d;
        for (var i = 0; i < 6; i++) slow = ScrollPhysics.Follow(slow, target, 1d / 60, 17);
        for (var i = 0; i < 12; i++) fast = ScrollPhysics.Follow(fast, target, 1d / 120, 17);
        Assert.Equal(slow, fast, 9);
        Assert.InRange(fast, 0.01, target - 0.01);
        Assert.Equal(target, ScrollPhysics.Follow(target - .3, target, 1d / 60, 17));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-90)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void RotatedPointerCoordinatesRoundTrip(int angle)
    {
        var original = new PagePoint(.2f, .7f);
        var restored = PageRotation.Transform(PageRotation.Transform(original, angle), -angle);
        Assert.Equal(original.X, restored.X, 5);
        Assert.Equal(original.Y, restored.Y, 5);
    }
}
