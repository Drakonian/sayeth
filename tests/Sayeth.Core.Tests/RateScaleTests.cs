using Sayeth.Core.TTS;

namespace Sayeth.Core.Tests;

public class RateScaleTests
{
    [Fact]
    public void RateZero_IsNormalSpeed()
    {
        Assert.Equal(1.0, RateScale.ToLengthScale(0));
        Assert.Equal(1.0, RateScale.ToSpeedMultiplier(0));
    }

    [Fact]
    public void PositiveRate_IsFaster_OnBothScales()
    {
        // Faster = shorter duration = lower length scale, higher speed factor
        Assert.True(RateScale.ToLengthScale(5) < 1.0);
        Assert.True(RateScale.ToSpeedMultiplier(5) > 1.0);
    }

    [Fact]
    public void NegativeRate_IsSlower_OnBothScales()
    {
        Assert.True(RateScale.ToLengthScale(-5) > 1.0);
        Assert.True(RateScale.ToSpeedMultiplier(-5) < 1.0);
    }

    [Fact]
    public void Extremes_AreClampedAndReciprocal()
    {
        Assert.Equal(0.5, RateScale.ToLengthScale(10));
        Assert.Equal(2.0, RateScale.ToSpeedMultiplier(10));
        Assert.Equal(1.5, RateScale.ToLengthScale(-10));
        Assert.Equal(1.0 / 1.5, RateScale.ToSpeedMultiplier(-10), precision: 10);
    }
}
