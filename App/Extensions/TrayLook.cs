using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Percentage.App.Services;

namespace Percentage.App.Extensions;

/// <summary>The font and brushes that a battery level results in, after following the global look.</summary>
internal readonly record struct TrayLook(BatteryLook Font, Brush Foreground, Brush? Background)
{
    private static readonly FontFamily SymbolFont = new("Segoe Fluent Icons");

    /// <summary>
    ///     Takes each part from <paramref name="level" />, then from the look while charging, then from
    ///     the global look: the first that has its own.
    /// </summary>
    internal static TrayLook Resolve(BatteryLevelSettings settings, BatteryLook? level, bool isCharging)
    {
        var charging = isCharging ? settings.Charging : null;
        var foreground = Find(look => look.UsesGlobalForeground);
        var background = Find(look => look.UsesGlobalBackground);
        return new TrayLook(
            Find(look => look.UsesGlobalFont),
            BrushExtensions.GetForegroundBrush(foreground.IsForegroundAuto, foreground.Foreground),
            BrushExtensions.GetBackgroundBrush(background.IsBackgroundAuto, background.Background));

        BatteryLook Find(Func<BatteryLook, bool> usesGlobal) =>
            level is not null && !usesGlobal(level) ? level
            : charging is not null && !usesGlobal(charging) ? charging
            : settings.Global;
    }

    /// <summary>Shows <paramref name="text" /> in this look, or the full-battery symbol for <c>null</c>.</summary>
    internal void ApplyTo(TextBlock textBlock, string? text)
    {
        textBlock.Text = text ?? "\uf5fc";
        textBlock.Foreground = Foreground;
        textBlock.FontSize = text is null ? 16 : Font.FontSize;
        textBlock.FontWeight = text is not null && Font.IsFontBold ? FontWeights.Bold : FontWeights.Normal;
        textBlock.FontFamily = text is null
            ? SymbolFont
            : new FontFamily(Font.FontFamily).OrDefault(textBlock.FontWeight);
        textBlock.TextDecorations = text is not null && Font.IsFontUnderlined ? TextDecorations.Underline : null;
    }
}
