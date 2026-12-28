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

    [Theory]
    [InlineData(3600, -9000, 34680, PowerLineStatus.Offline, 3600)] // The time from Windows comes first.
    [InlineData(-1, -9000, 34680, PowerLineStatus.Offline, 13872)] // The battery of GitHub issue 280: 3:51 hours.
    [InlineData(-1, -9000, 34680, PowerLineStatus.Online, null)] // The charger can be too weak only for a moment.
    [InlineData(-1, 0, 34680, PowerLineStatus.Offline, null)]
    [InlineData(-1, null, 34680, PowerLineStatus.Offline, null)]
    [InlineData(-1, -9000, null, PowerLineStatus.Offline, null)]
    [InlineData(-1, -9000, 0, PowerLineStatus.Offline, null)]
    [InlineData(-1, -100, 34680, PowerLineStatus.Offline, null)] // 14 days.
    public void TimeRemaining_is_calculated_when_Windows_does_not_know_it(int remainingSeconds, int? rate,
        int? remainingCapacity, PowerLineStatus line, int? expectedSeconds) =>
        Assert.Equal(expectedSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null,
            new BatteryReadings(BatteryChargeStatus.High, line, 0.87f, remainingSeconds, rate, null,
                remainingCapacity, null).TimeRemaining);
}
