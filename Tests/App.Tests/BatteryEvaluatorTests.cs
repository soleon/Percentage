using System.Globalization;
using System.Windows;

namespace Percentage.App.Tests;

public sealed class BatteryEvaluatorTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private readonly IReadOnlyList<BatteryLevel> _levels = BatteryLevelSettings.CreateDefault().Levels;

    private static BatteryReadings Readings(
        BatteryChargeStatus status = BatteryChargeStatus.High,
        PowerLineStatus line = PowerLineStatus.Offline,
        float percent = 0.5f,
        int seconds = 3600,
        int? rateMilliwatts = null,
        int? fullMwh = null,
        int? remainingMwh = null,
        int? designMwh = null) =>
        new(status, line, percent, seconds, rateMilliwatts, fullMwh, remainingMwh, designMwh);

    [Fact]
    public void Charging_at_high_level_returns_High()
    {
        var d = BatteryEvaluator.Evaluate(
            Readings(BatteryChargeStatus.Charging, PowerLineStatus.Online, 0.80f,
                rateMilliwatts: 5000, fullMwh: 50000, remainingMwh: 40000),
            _levels, Invariant);

        Assert.Equal(BatterySituation.Charging, d.Situation);
        Assert.True(d.IsCharging);
        Assert.Equal(BatteryLevel.HighId, d.Level?.Id);
        Assert.Equal("80", d.TrayIconText);
    }

    [Fact]
    public void Charging_when_rate_is_negative_falls_back_to_no_eta_body()
    {
        var d = BatteryEvaluator.Evaluate(
            Readings(BatteryChargeStatus.Charging, PowerLineStatus.Online,
                rateMilliwatts: -100, fullMwh: 50000, remainingMwh: 25000),
            _levels, Invariant);

        Assert.Equal(BatterySituation.Charging, d.Situation);
        Assert.Null(d.TooltipTitle);
    }

    [Theory]
    [InlineData(PowerLineStatus.Offline, 50, null)]
    [InlineData(PowerLineStatus.Offline, 90, null)] // "Charges to" ends when the PC is unplugged.
    [InlineData(PowerLineStatus.Online, 80, BatteryLevel.HighId)] // Resting at a charge limit.
    [InlineData(PowerLineStatus.Online, 15, BatteryLevel.LowId)] // A weak charger.
    public void Without_charging_the_power_line_decides(PowerLineStatus line, int percent, string? expected)
    {
        var d = BatteryEvaluator.Evaluate(Readings(BatteryChargeStatus.High, line, percent / 100f), _levels, Invariant);

        Assert.Equal(expected, d.Level?.Id);
        Assert.False(d.IsCharging);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(79)]
    public void Charging_ignores_the_drop_levels(int percent)
    {
        var d = BatteryEvaluator.Evaluate(
            Readings(BatteryChargeStatus.Charging, PowerLineStatus.Online, percent / 100f),
            _levels, Invariant);

        Assert.Null(d.Level);
    }

    [Fact]
    public void Discharging_below_critical_level_returns_Critical()
    {
        var d = BatteryEvaluator.Evaluate(
            Readings(BatteryChargeStatus.Critical, PowerLineStatus.Offline, 0.05f),
            _levels, Invariant);

        Assert.Equal(BatterySituation.Discharging, d.Situation);
        Assert.Equal(5, d.Percent);
        Assert.Equal(BatteryLevel.CriticalId, d.Level?.Id);
        Assert.Equal("5", d.TrayIconText);
    }

    [Fact]
    public void Discharging_below_low_level_returns_Low()
    {
        var d = BatteryEvaluator.Evaluate(
            Readings(BatteryChargeStatus.Low, PowerLineStatus.Offline, 0.15f),
            _levels, Invariant);

        Assert.Equal(BatteryLevel.LowId, d.Level?.Id);
    }

    [Fact]
    public void Discharging_with_zero_remaining_seconds_returns_only_body_no_eta()
    {
        var d = BatteryEvaluator.Evaluate(
            Readings(BatteryChargeStatus.High, PowerLineStatus.Offline, 0.50f, 0),
            _levels, Invariant);

        Assert.Null(d.TooltipTitle);
        Assert.NotEmpty(d.TooltipBody);
    }

    [Fact]
    public void Hundred_percent_returns_the_symbol_without_any_level()
    {
        var d = BatteryEvaluator.Evaluate(Readings(percent: 1f), [], Invariant);

        Assert.Equal(BatterySituation.Full, d.Situation);
        Assert.Equal(100, d.Percent);
        Assert.Null(d.TrayIconText);
        Assert.Null(d.Level);
    }

    [Fact]
    public void Hundred_percent_plugged_in_returns_Full()
    {
        var d = BatteryEvaluator.Evaluate(
            Readings(BatteryChargeStatus.High, PowerLineStatus.Online, 1f), _levels, Invariant);

        Assert.Equal(BatteryLevel.FullId, d.Level?.Id);
    }

    [Fact]
    public void NoSystemBattery_returns_NoBattery_situation_with_red_X_glyph()
    {
        var d = BatteryEvaluator.Evaluate(
            Readings(BatteryChargeStatus.NoSystemBattery),
            _levels, Invariant);

        Assert.Equal(BatterySituation.NoBattery, d.Situation);
        Assert.Equal("❌", d.TrayIconText);
        Assert.Null(d.Level);
    }

    [Fact]
    public void Unknown_charge_status_returns_question_mark_glyph()
    {
        var d = BatteryEvaluator.Evaluate(
            Readings(BatteryChargeStatus.Unknown),
            _levels, Invariant);

        Assert.Equal(BatterySituation.Unknown, d.Situation);
        Assert.Equal("❓", d.TrayIconText);
    }

    [Theory]
    [InlineData(true, 1f, "100%")]
    [InlineData(true, 0.87f, "87%")]
    [InlineData(false, 1f, "❌")]
    public void Floating_window_always_shows_a_number_with_a_percent_sign(bool hasBattery, float percent,
        string expected)
    {
        var status = hasBattery ? BatteryChargeStatus.High : BatteryChargeStatus.NoSystemBattery;
        var d = BatteryEvaluator.Evaluate(Readings(status, percent: percent), _levels, Invariant);

        Assert.Equal(expected, d.FloatingWindowText);
    }
}
