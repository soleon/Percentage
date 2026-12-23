namespace Percentage.App.Tests;

public sealed class SystemBatterySourceTests
{
    [Theory]
    [InlineData(0, 0f)]
    [InlineData(80, 0.8f)]
    [InlineData(100, 1f)]
    [InlineData(255, 1f)]
    public void ToLifeFraction_caps_the_unknown_marker_at_full(byte percent, float expected) =>
        Assert.Equal(expected, SystemBatterySource.ToLifeFraction(percent));
}
