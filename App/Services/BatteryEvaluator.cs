using System.Globalization;
using System.Windows;
using Percentage.App.Extensions;
using Percentage.App.Resources;

namespace Percentage.App.Services;

/// <summary>
///     Pure function that turns <see cref="BatteryReadings" /> plus the user's battery levels into a
///     <see cref="BatteryDecision" />. No Brush, no DispatcherTimer, no Toast - suitable for unit
///     testing without WPF or Win32 power APIs running.
/// </summary>
internal static class BatteryEvaluator
{
    /// <summary>
    ///     Maps <paramref name="readings" /> + the user's <paramref name="levels" /> to a
    ///     <see cref="BatteryDecision" />, formatted in <paramref name="culture" />. Pure function;
    ///     locked down by <c>BatteryEvaluatorTests</c>.
    /// </summary>
    public static BatteryDecision Evaluate(BatteryReadings readings, IReadOnlyList<BatteryLevel> levels,
        CultureInfo culture)
    {
        switch (readings.ChargeStatus)
        {
            case BatteryChargeStatus.NoSystemBattery:
                return new BatteryDecision(BatterySituation.NoBattery, -1, false, null, null, Strings.Tray_NoBattery,
                    "❌");

            case BatteryChargeStatus.Unknown:
                return new BatteryDecision(BatterySituation.Unknown, -1, false, null, null, string.Empty, "❓");
        }

        var percent = (int)Math.Round(readings.BatteryLifePercent * 100);
        var isPlugged = readings.LineStatus == PowerLineStatus.Online;
        var charging = readings.ChargeStatus.HasFlag(BatteryChargeStatus.Charging);
        var level = FindLevel(levels, percent, charging, isPlugged);

        if (percent == 100)
        {
            return new BatteryDecision(BatterySituation.Full, percent, charging, level,
                isPlugged ? Strings.Tray_FullyChargedAndPluggedTitle : Strings.Tray_FullyChargedTitle,
                isPlugged ? Strings.Tray_FullyChargedAndPluggedTooltip : Strings.Tray_FullyChargedTooltip,
                null);
        }

        string? title;
        string body;

        if (charging)
        {
            title = string.Format(culture, Strings.Tray_ChargingTitle, percent);

            if (readings.ChargeRateInMilliwatts is { } rate and > 0
                && readings is
                    { FullChargeCapacityInMilliwattHours: { } full, RemainingCapacityInMilliwattHours: { } remaining })
            {
                body = string.Format(culture, Strings.Tray_ChargingBodyEta,
                    ReadableExtensions.GetReadableTimeSpan(TimeSpan.FromHours((full - remaining) / (double)rate)));
            }
            else
            {
                title = null;
                body = string.Format(culture, Strings.Tray_ChargingTitle, percent);
            }
        }
        else
        {
            var dischargingTitleFormat = isPlugged
                ? Strings.Tray_DischargingTitlePlugged
                : Strings.Tray_DischargingTitleOnBattery;

            if (readings.BatteryLifeRemainingSeconds > 0)
            {
                title = string.Format(culture, dischargingTitleFormat, percent);
                body = string.Format(culture, Strings.Tray_DischargingBodyTimeRemaining,
                    ReadableExtensions.GetReadableTimeSpan(TimeSpan.FromSeconds(readings.BatteryLifeRemainingSeconds)));
            }
            else
            {
                title = null;
                body = string.Format(culture, dischargingTitleFormat, percent);
            }
        }

        return new BatteryDecision(
            charging ? BatterySituation.Charging : BatterySituation.Discharging,
            percent, charging, level, title, body,
            percent.ToString(CultureInfo.InvariantCulture));
    }

    // Plugged in without charging, a weak charger may still drain the battery, so "drops to" comes first.
    // Otherwise the PC rests at its charge limit, where "charges to" must not end.
    private static BatteryLevel? FindLevel(IReadOnlyList<BatteryLevel> levels, int percent, bool isCharging,
        bool isPlugged) =>
        (isCharging ? null : FindDropLevel(levels, percent)) ??
        (isCharging || isPlugged ? FindChargeLevel(levels, percent) : null);

    /// <summary>The "charges to" level with the highest percentage that <paramref name="percent" /> has reached.</summary>
    internal static BatteryLevel? FindChargeLevel(IReadOnlyList<BatteryLevel> levels, int percent)
    {
        BatteryLevel? found = null;
        foreach (var level in levels)
        {
            if (level.IsChargingLevel && percent >= level.Percent && level.Percent >= (found?.Percent ?? 0))
            {
                found = level;
            }
        }

        return found;
    }

    /// <summary>The "drops to" level with the lowest percentage that <paramref name="percent" /> has reached.</summary>
    internal static BatteryLevel? FindDropLevel(IReadOnlyList<BatteryLevel> levels, int percent)
    {
        BatteryLevel? found = null;
        foreach (var level in levels)
        {
            if (!level.IsChargingLevel && percent <= level.Percent && level.Percent <= (found?.Percent ?? 100))
            {
                found = level;
            }
        }

        return found;
    }
}
