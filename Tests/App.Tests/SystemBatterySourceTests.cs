namespace Percentage.App.Tests;

public sealed class SystemBatterySourceTests
{
    [Theory]
    [InlineData(1, 80, BatteryChargeStatus.High)]
    [InlineData(1, 255, BatteryChargeStatus.Unknown)]
    [InlineData(255, 255, BatteryChargeStatus.Unknown)]
    [InlineData(128, 255, BatteryChargeStatus.NoSystemBattery)]
    internal void ToChargeStatus_is_unknown_when_a_battery_has_no_percentage(byte flag, byte percent,
        BatteryChargeStatus expected) => Assert.Equal(expected, SystemBatterySource.ToChargeStatus(flag, percent));
}
