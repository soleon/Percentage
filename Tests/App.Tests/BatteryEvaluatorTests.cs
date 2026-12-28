using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using Percentage.App.Extensions;

namespace Percentage.App.Tests;

public sealed class BatteryEvaluatorTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private readonly ObservableCollection<BatteryLevel> _levels = BatteryLevelSettings.CreateDefault().Levels;

    // The texts follow the language of the PC.
    public BatteryEvaluatorTests() => CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = Invariant;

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

    [Theory]
    [InlineData(false, 0.5f, 9300, null, 0, "2:35")]
    [InlineData(false, 0.5f, 59, null, 0, "0:00")]
    [InlineData(false, 0.5f, 90000, null, 0, "25:00")]
    [InlineData(false, 0.5f, -1, null, 0, null)] // Neither Windows nor the battery gives a hint.
    [InlineData(false, 0.5f, -1, -10000, 25000, "2:30")] // Windows has no estimate.
    [InlineData(false, 1f, 18000, null, 0, "5:00")]
    [InlineData(true, 0.8f, -1, 8000, 40000, "1:15")]
    [InlineData(true, 0.99f, -1, 8000, 52000, "0:00")] // Over its reported capacity.
    [InlineData(true, 0.8f, -1, 0, 40000, null)]
    [InlineData(true, 1f, -1, 8000, 49900, null)]
    public void The_floating_window_shows_the_remaining_time(bool isCharging, float percent, int seconds,
        int? rate, int remaining, string? expected) =>
        Assert.Equal(expected, BatteryEvaluator.Evaluate(
            Readings(isCharging ? BatteryChargeStatus.Charging : BatteryChargeStatus.High, percent: percent,
                seconds: seconds, rateMilliwatts: rate, fullMwh: 50000, remainingMwh: remaining),
            _levels, Invariant).FloatingWindowTime);

    [Theory]
    [InlineData(0.5f, -8000, 50000, "50% on battery|1 hour remaining|Charge Rate: \u200E-8000 mW|Battery Health: \u200E{0}")]
    [InlineData(0.5f, 0, null, "50% on battery|1 hour remaining")]
    [InlineData(0.5f, null, 0, "50% on battery|1 hour remaining")]
    [InlineData(1f, null, 50000, "Your battery is fully charged|Battery Health: \u200E{0}")]
    public void The_tooltip_adds_the_charge_rate_and_the_health(float percent, int? rate, int? design, string expected)
    {
        var readings = Readings(percent: percent, rateMilliwatts: rate, fullMwh: 40000, designMwh: design);

        Assert.Equal(
            string.Format(Invariant, expected, ReadableExtensions.GetReadablePercent(0.8)).Replace("|", Environment.NewLine),
            BatteryEvaluator.GetTooltip(readings, BatteryEvaluator.Evaluate(readings, _levels, Invariant)));
    }

    [Fact]
    public void The_tooltip_leaves_out_lines_that_Windows_would_cut_off()
    {
        var readings = Readings(rateMilliwatts: -8000, fullMwh: 40000, designMwh: 50000);
        var decision = BatteryEvaluator.Evaluate(readings, _levels, Invariant) with { TooltipBody = new string('a', 87) };

        var tooltip = BatteryEvaluator.GetTooltip(readings, decision);

        Assert.EndsWith("mW", tooltip);
        Assert.Equal(127, tooltip.Length);
    }

    [Theory]
    [InlineData(false, 3600, "1 hour remaining \u00B7 Empty at 00:30")]
    [InlineData(true, 0, "2 hours until fully charged \u00B7 Full at 01:30")]
    [InlineData(false, 86400, "24 hours remaining")]
    [InlineData(false, -1, "50% on battery")]
    public void The_end_time_follows_the_remaining_time(bool isCharging, int seconds, string expected) =>
        Assert.Equal(expected, BatteryEvaluator.Evaluate(
            Readings(isCharging ? BatteryChargeStatus.Charging : BatteryChargeStatus.High, seconds: seconds,
                rateMilliwatts: isCharging ? 10000 : null, fullMwh: 40000, remainingMwh: 20000),
            _levels, Invariant).WithEndTime(new DateTime(2026, 1, 1, 23, 30, 0), Invariant).TooltipBody);

    [Theory]
    [InlineData(PowerLineStatus.Offline, 25, null)]
    [InlineData(PowerLineStatus.Offline, 20, "low")]
    [InlineData(PowerLineStatus.Offline, 5, "low")] // "Critical" has no power mode of its own.
    [InlineData(PowerLineStatus.Online, 90, "high")]
    [InlineData(PowerLineStatus.Online, 100, "high")]
    [InlineData(PowerLineStatus.Offline, 90, null)]
    public void A_level_without_a_power_mode_keeps_the_one_before(PowerLineStatus line, int percent, string? expected)
    {
        _levels[1].PowerMode = PowerMode.BestEfficiency;
        _levels[2].PowerMode = PowerMode.BestPerformance;
        var decision = BatteryEvaluator.Evaluate(Readings(line: line, percent: percent / 100f), _levels, Invariant);

        Assert.Equal(expected switch
        {
            "low" => PowerMode.BestEfficiency, "high" => PowerMode.BestPerformance, _ => (Guid?)null
        }, BatteryEvaluator.FindPowerMode(_levels, decision, line == PowerLineStatus.Online));
    }

    [Fact]
    public void A_level_with_a_time_does_not_count_as_a_percentage()
    {
        _levels[1].Kind = BatteryLevelKind.TimeLeft;

        Assert.Null(BatteryEvaluator.Evaluate(Readings(percent: 0.15f), _levels, Invariant).Level);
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
