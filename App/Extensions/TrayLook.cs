using System.Globalization;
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
    ///     Takes each part from the <paramref name="levels" />, then from the look while charging, then from
    ///     the global look: the first that has its own.
    /// </summary>
    internal static TrayLook Resolve(BatteryLevelSettings settings, bool isCharging,
        params IEnumerable<BatteryLook?> levels)
    {
        List<BatteryLook> looks = [.. levels.OfType<BatteryLook>()];
        if (isCharging)
        {
            looks.Add(settings.Charging);
        }

        var foreground = Find(look => look.UsesGlobalForeground);
        var background = Find(look => look.UsesGlobalBackground);
        return new TrayLook(
            Find(look => look.UsesGlobalFont),
            BrushExtensions.GetForegroundBrush(foreground.IsForegroundAuto, foreground.Foreground),
            BrushExtensions.GetBackgroundBrush(background.IsBackgroundAuto, background.Background));

        BatteryLook Find(Func<BatteryLook, bool> usesGlobal) =>
            looks.FirstOrDefault(look => !usesGlobal(look)) ?? settings.Global;
    }

    /// <summary>
    ///     Shows <paramref name="text" /> in this look. <c>null</c> is a full battery: the full-battery symbol,
    ///     or 100 if the user prefers the number. A number can have a % sign.
    /// </summary>
    internal void ApplyTo(TextBlock textBlock, string? text)
    {
        var isWide = text is null && Default.ShowFullAsNumber;
        text ??= isWide ? "100" : null;
        if (Default.ShowPercentSign && text is [>= '0' and <= '9', ..])
        {
            text += "%";
            isWide = true;
        }

        SetText(textBlock, text);
        if (!isWide)
        {
            textBlock.LayoutTransform = Transform.Identity;
            return;
        }

        // Narrower instead of smaller, so that the number stays as tall as the others. The text block cannot
        // measure itself: WPF skips that while it has no parent, as the tray icon between two updates.
        var width = new FormattedText(textBlock.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(textBlock.FontFamily, FontStyles.Normal, textBlock.FontWeight, FontStretches.Normal),
            textBlock.FontSize, Foreground, 1).Width;
        textBlock.LayoutTransform = new ScaleTransform(Math.Min(1, NotifyIconExtensions.IconSize / width), 1);
    }

    /// <summary>Shows <paramref name="text" /> at its full width, or the full-battery symbol for <c>null</c>.</summary>
    internal void SetText(TextBlock textBlock, string? text)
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
