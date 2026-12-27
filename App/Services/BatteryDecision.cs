using System.Globalization;
using Percentage.App.Extensions;

namespace Percentage.App.Services;

/// <summary>
///     Pure data describing the next tray-icon refresh: what to draw, what tooltip to show, and which
///     level applies. Produced by <see cref="BatteryEvaluator.Evaluate" />.
/// </summary>
/// <param name="Situation">High-level situation classification.</param>
/// <param name="Percent">Battery percentage 0-100; -1 when not applicable (NoBattery / Unknown).</param>
/// <param name="IsCharging">Whether the look while charging applies.</param>
/// <param name="Level">The level that applies, or <c>null</c> for none.</param>
/// <param name="TooltipTitle">First line of the tooltip (maybe null when the body is the only line).</param>
/// <param name="TooltipBody">Second line of the tooltip / body of the notification.</param>
/// <param name="TrayIconText">Text to render in the tray icon. Null for a full battery.</param>
/// <param name="RemainingTime">Until the battery is empty, or full while charging. Null when not known.</param>
internal readonly record struct BatteryDecision(
    BatterySituation Situation,
    int Percent,
    bool IsCharging,
    BatteryLevel? Level,
    string? TooltipTitle,
    string TooltipBody,
    string? TrayIconText,
    TimeSpan? RemainingTime = null)
{
    /// <summary>
    ///     Text to show in the floating window. It has room for the % sign and for 100%, so the settings for those
    ///     apply only to the tray icon.
    /// </summary>
    public string? FloatingWindowText =>
        Percent < 0 ? TrayIconText : Percent.ToString(CultureInfo.InvariantCulture) + "%";

    /// <summary>The remaining time for the floating window as hours and minutes, or <c>null</c> when not known.</summary>
    public string? FloatingWindowTime =>
        RemainingTime is { } time ? $"{(int)time.TotalHours}:{time.Minutes:00}" : null;

    /// <summary>Adds the time of day when the battery is full or empty to <see cref="TooltipBody" />.</summary>
    public BatteryDecision WithEndTime(DateTime now, CultureInfo clockCulture) => RemainingTime is { } time
        ? this with { TooltipBody = ReadableExtensions.AddEndTime(TooltipBody, now, time, IsCharging, clockCulture) }
        : this;
}
