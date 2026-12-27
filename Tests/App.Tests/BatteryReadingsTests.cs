using System.Windows;

namespace Percentage.App.Tests;

public sealed class BatteryReadingsTests
{
    [Theory]
    [InlineData(14400, 80, 18000)] // 4 hours at 80% are exactly 5 hours at 100%.
    [InlineData(3600, 100, 3600)]
    [InlineData(-1, 80, null)] // Plugged in, or Windows does not know the time yet.
    [InlineData(600, 0, null)]
    [InlineData(3600, 255, null)] // Windows does not know the percentage.
    public void TimeWhenFull_scales_the_remaining_time_to_a_full_battery(int remainingSeconds, byte percent,
        int? expectedSeconds) =>
        Assert.Equal(expectedSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null,
            new BatteryReadings(BatteryChargeStatus.High, PowerLineStatus.Offline, percent / 100f, remainingSeconds,
                null, null, null, null).TimeWhenFull);
}
