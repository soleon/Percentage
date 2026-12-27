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
                null,
                isPlugged || readings.BatteryLifeRemainingSeconds <= 0
                    ? null
                    : TimeSpan.FromSeconds(readings.BatteryLifeRemainingSeconds));
        }

        string? title;
        string body;
        TimeSpan? remainingTime = null;

        if (charging)
        {
            title = string.Format(culture, Strings.Tray_ChargingTitle, percent);

            if (readings.ChargeRateInMilliwatts is { } rate and > 0
                && readings is
                    { FullChargeCapacityInMilliwattHours: { } full, RemainingCapacityInMilliwattHours: { } remaining })
            {
                remainingTime = TimeSpan.FromHours(Math.Max(0, full - remaining) / (double)rate);
                body = string.Format(culture, Strings.Tray_ChargingBodyEta,
                    ReadableExtensions.GetReadableTimeSpan(remainingTime.Value));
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
                remainingTime = TimeSpan.FromSeconds(readings.BatteryLifeRemainingSeconds);
                body = string.Format(culture, Strings.Tray_DischargingBodyTimeRemaining,
                    ReadableExtensions.GetReadableTimeSpan(remainingTime.Value));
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
            percent.ToString(CultureInfo.InvariantCulture), remainingTime);
    }

    /// <summary>
    ///     The tooltip of the tray icon and the floating window: the texts of <paramref name="decision" />, then the
    ///     charge rate and the battery health if Windows reports them.
    /// </summary>
    public static string GetTooltip(BatteryReadings readings, BatteryDecision decision)
    {
        // For a full battery, the body already says what the title says.
        var tooltip = decision.TooltipTitle is null || decision.Situation == BatterySituation.Full
            ? decision.TooltipBody
            : decision.TooltipTitle + Environment.NewLine + decision.TooltipBody;

        if (decision.Percent < 0)
        {
            return tooltip;
        }

        if (readings.ChargeRateInMilliwatts is { } rate and not 0)
        {
            AddLine(Strings.Battery_ChargeRate, ReadableExtensions.GetReadableChargeRate(rate));
        }

        if (readings.Health is { } health)
        {
            AddLine(Strings.Battery_Health, ReadableExtensions.GetReadablePercent(health));
        }

        return tooltip;

        void AddLine(string name, string value)
        {
            // After an Arabic or Hebrew name, the left-to-right mark keeps the number and its unit together.
            var line = $"{Environment.NewLine}{name}: \u200E{value}";

            // Windows cuts off the tooltip of a tray icon after 127 characters.
            if (tooltip.Length + line.Length <= 127)
            {
                tooltip += line;
            }
        }
    }

    /// <summary>
    ///     The power mode that the levels with a percentage ask for, or <c>null</c> for none. A level without one keeps
    ///     that of the level before it, so that "Critical" does not end what "Low" started.
    /// </summary>
    public static Guid? FindPowerMode(IReadOnlyList<BatteryLevel> levels, BatteryDecision decision, bool isPlugged) =>
        FindLevel([.. levels.Where(level => level.PowerMode is not null)], decision.Percent, decision.IsCharging,
            isPlugged)?.PowerMode;

    // Plugged in without charging, a weak charger may still drain the battery, so "drops to" comes first.
    // Otherwise the PC rests at its charge limit, where "charges to" must not end.
    private static BatteryLevel? FindLevel(IReadOnlyList<BatteryLevel> levels, int percent, bool isCharging,
        bool isPlugged) =>
        (isCharging ? null : FindDropLevel(levels, percent)) ??
        (isCharging || isPlugged ? FindChargeLevel(levels, percent) : null);

    /// <summary>The "charges to" level with the highest percentage that <paramref name="percent" /> has reached.</summary>
    private static BatteryLevel? FindChargeLevel(IReadOnlyList<BatteryLevel> levels, int percent)
    {
        BatteryLevel? found = null;
        foreach (var level in levels)
        {
            if (level.Kind == BatteryLevelKind.ChargesTo && percent >= level.Percent &&
                level.Percent >= (found?.Percent ?? 0))
            {
                found = level;
            }
        }

        return found;
    }

    /// <summary>The "drops to" level with the lowest percentage that <paramref name="percent" /> has reached.</summary>
    private static BatteryLevel? FindDropLevel(IReadOnlyList<BatteryLevel> levels, int percent)
    {
        BatteryLevel? found = null;
        foreach (var level in levels)
        {
            if (level.Kind == BatteryLevelKind.DropsTo && percent <= level.Percent &&
                level.Percent <= (found?.Percent ?? 100))
            {
                found = level;
            }
        }

        return found;
    }
}
