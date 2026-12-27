using Windows.System.Power;

namespace Percentage.App.Tests;

public sealed class ChargerMonitorTests
{
    private readonly ChargerMonitor _monitor = new();
    private DateTime _now = new(2026, 1, 1);

    private ChargerChange Update(PowerSupplyStatus supply, int? rate = null, double minutes = 1,
        bool reportsWeak = true) =>
        _monitor.Update(supply, rate, reportsWeak, _now = _now.AddMinutes(minutes));

    [Fact]
    public void Connecting_and_disconnecting_are_reported_but_not_the_state_at_the_start()
    {
        Assert.Equal(ChargerChange.None, Update(PowerSupplyStatus.Adequate));
        Assert.Equal(ChargerChange.Disconnected, Update(PowerSupplyStatus.NotPresent));
        Assert.Equal(ChargerChange.None, Update(PowerSupplyStatus.NotPresent, -9000));
        Assert.Equal(ChargerChange.Connected, Update(PowerSupplyStatus.Adequate));
    }

    [Theory]
    [InlineData(PowerSupplyStatus.Inadequate, 5000)]
    [InlineData(PowerSupplyStatus.Adequate, -5000)]
    public void A_weak_charger_is_reported_once_after_a_steady_minute(PowerSupplyStatus supply, int rate)
    {
        Update(PowerSupplyStatus.NotPresent);
        Assert.Equal(ChargerChange.Connected, Update(supply, rate));
        Assert.Equal(ChargerChange.None, Update(supply, rate, 0.5));
        Assert.Equal(ChargerChange.TooWeak, Update(supply, rate));
        Assert.Equal(ChargerChange.None, Update(supply, rate));

        Update(PowerSupplyStatus.NotPresent);
        Update(supply, rate);
        Assert.Equal(ChargerChange.TooWeak, Update(supply, rate));
    }

    [Fact]
    public void Turning_the_notification_on_also_reports_the_charger_that_is_connected()
    {
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(ChargerChange.None, Update(PowerSupplyStatus.Inadequate, reportsWeak: false));
        }

        Assert.Equal(ChargerChange.TooWeak, Update(PowerSupplyStatus.Inadequate));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-20)]
    [InlineData(5000)]
    public void A_good_charger_and_short_peaks_are_not_reported(int? rate)
    {
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(ChargerChange.None, Update(PowerSupplyStatus.Adequate, rate));
            Assert.Equal(ChargerChange.None, Update(PowerSupplyStatus.Adequate, -9000));
            Assert.Equal(ChargerChange.None, Update(PowerSupplyStatus.Adequate, -9000, 0.5));
        }
    }
}
