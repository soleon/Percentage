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
/// <param name="TrayIconText">Text to render in the tray icon. Null for the full-battery symbol.</param>
internal readonly record struct BatteryDecision(
    BatterySituation Situation,
    int Percent,
    bool IsCharging,
    BatteryLevel? Level,
    string? TooltipTitle,
    string TooltipBody,
    string? TrayIconText);
