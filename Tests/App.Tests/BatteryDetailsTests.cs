using System.Text;

namespace Percentage.App.Tests;

public sealed class BatteryDetailsTests
{
    // Asks the batteries of this PC, so a wrong declaration of a Windows function shows here.
    [Fact]
    public void ReadAll_reads_the_batteries_of_this_PC()
    {
        var batteries = BatteryDetails.ReadAll();

        Assert.True(batteries.Count > 0 || SystemBatterySource.Read().DesignCapacityInMilliwattHours is null);
        Assert.All(batteries, battery => Assert.InRange(battery.Volts!.Value, 1, 100));
        Assert.DoesNotContain(batteries, battery => battery.Manufacturer == "Unknown");
    }

    [Theory]
    [InlineData(0u, null)]
    [InlineData(uint.MaxValue, null)]
    [InlineData(312u, 312u)]
    public void GetNumber_is_null_when_the_battery_does_not_know(uint value, uint? expected) =>
        Assert.Equal(expected, BatteryDetails.GetNumber(value));

    [Fact]
    public void GetCelsius_converts_tenths_of_kelvin()
    {
        Assert.Equal(25, BatteryDetails.GetCelsius(2982)!.Value, 0.1);
        Assert.Null(BatteryDetails.GetCelsius(0));
    }

    [Theory]
    [InlineData("LION", "Li-ion")]
    [InlineData("Li-I", "Li-ion")]
    [InlineData("LiP\0", "Li-polymer")]
    [InlineData("NiMH", "NiMH")]
    [InlineData("\0\0\0\0", null)]
    public void GetChemistry_spells_out_lithium(string letters, string? expected) =>
        Assert.Equal(expected, BatteryDetails.GetChemistry(Encoding.ASCII.GetBytes(letters)));

    [Fact]
    public void GetDate_is_null_for_a_day_that_does_not_exist()
    {
        Assert.Equal(new DateOnly(2024, 2, 29), BatteryDetails.GetDate(29, 2, 2024));
        Assert.Null(BatteryDetails.GetDate(29, 2, 2023));
        Assert.Null(BatteryDetails.GetDate(0, 1, 2024));
        Assert.Null(BatteryDetails.GetDate(1, 0, 2024));
        Assert.Null(BatteryDetails.GetDate(1, 1, 1));
        Assert.Null(BatteryDetails.GetDate(1, 1, 2077));
    }
}
