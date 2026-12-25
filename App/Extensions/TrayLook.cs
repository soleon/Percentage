using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Percentage.App.Services;
using static Percentage.App.Properties.Settings;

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

    /// <summary>
    ///     Shows <paramref name="text" /> in this look. <c>null</c> is a full battery: the full-battery symbol,
    ///     or 100 if the user prefers the number.
    /// </summary>
    internal void ApplyTo(TextBlock textBlock, string? text)
    {
        var isWide = text is null && Default.ShowFullAsNumber;
        text ??= isWide ? "100" : null;
        textBlock.Text = text ?? "\uf5fc";
        textBlock.Foreground = Foreground;
        textBlock.FontSize = text is null ? 16 : Font.FontSize;
        textBlock.FontWeight = text is not null && Font.IsFontBold ? FontWeights.Bold : FontWeights.Normal;
        textBlock.FontFamily = text is null
            ? SymbolFont
            : new FontFamily(Font.FontFamily).OrDefault(textBlock.FontWeight);
        textBlock.TextDecorations = text is not null && Font.IsFontUnderlined ? TextDecorations.Underline : null;
        textBlock.LayoutTransform = Transform.Identity;
        if (!isWide)
        {
            return;
        }

        // Narrower instead of smaller, so that the number stays as tall as the others.
        textBlock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        textBlock.LayoutTransform =
            new ScaleTransform(Math.Min(1, NotifyIconExtensions.IconSize / textBlock.DesiredSize.Width), 1);
    }
}
