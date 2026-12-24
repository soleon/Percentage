using System.Collections.Concurrent;
using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Wpf.Ui.Markup;
using static Percentage.App.Properties.Settings;

namespace Percentage.App.Extensions;

/// <summary>
///     Brush factory used by <see cref="NotifyIconWindow" /> on every tray refresh. Resolves the
///     "auto vs custom" decision, parses hex colours through a bounded cache,
///     and freezes the resulting <see cref="SolidColorBrush" /> so WPF can skip change tracking.
/// </summary>
internal static class BrushExtensions
{
    // Bounded by the small set of hex strings users pick from AccentColourPicker plus the
    // DefaultBattery*Colour constants. Concurrent because tray refresh runs on the UI
    // dispatcher but theme-change callbacks may post from a worker; cheap to be safe.
    private static readonly ConcurrentDictionary<string, Color?> ParsedColours = new(StringComparer.OrdinalIgnoreCase);

    private static readonly SolidColorBrush LightTaskbarBrush =
        Freeze(new SolidColorBrush(Color.FromArgb(0xE4, 0, 0, 0)));

    private static readonly SolidColorBrush LightTaskbarBackgroundBrush =
        Freeze(new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE)));

    private static readonly SolidColorBrush DarkTaskbarBackgroundBrush =
        Freeze(new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20)));

    private static volatile bool _isTaskbarLight;

    /// <summary>Raised on a background thread when the taskbar became light or dark.</summary>
    internal static event Action? TaskbarThemeChanged;

    /// <summary>About the colour of the taskbar, so that a preview shows how readable an icon is there.</summary>
    internal static Brush TaskbarBrush => SystemParameters.HighContrast ? SystemColors.WindowBrush
        : _isTaskbarLight ? LightTaskbarBackgroundBrush : DarkTaskbarBackgroundBrush;

    private static SolidColorBrush Freeze(SolidColorBrush brush)
    {
        // Freezing transitions the brush to a thread-safe, immutable representation and
        // lets WPF skip change-tracking - material in a refresh hot path.
        if (brush.CanFreeze && !brush.IsFrozen)
        {
            brush.Freeze();
        }

        return brush;
    }

    /// <summary>The background brush of a look, or null for a transparent background.</summary>
    internal static Brush? GetBackgroundBrush(bool isAuto, string? colour) =>
        !isAuto && TryParseColour(colour) is { } parsed ? Freeze(new SolidColorBrush(parsed)) : null;

    /// <summary>The foreground brush of a look. An unusable colour falls back to the automatic one.</summary>
    internal static Brush GetForegroundBrush(bool isAuto, string? colour) =>
        !isAuto && TryParseColour(colour) is { } parsed ? Freeze(new SolidColorBrush(parsed)) : GetAutoBrush();

    // Windows can combine a dark taskbar with light apps, so WPF-UI's text colour, which follows the
    // app theme, may be unreadable on the taskbar. Both colours match TextFillColorPrimaryBrush.
    private static Brush GetAutoBrush()
    {
        if (SystemParameters.HighContrast)
        {
            return (Brush)Application.Current.FindResource(nameof(ThemeResource.TextFillColorPrimaryBrush))!;
        }

        return _isTaskbarLight ? LightTaskbarBrush : Brushes.White;
    }

    /// <summary>Reads whether the taskbar is light. Call it off the dispatcher, before the brushes are used.</summary>
    internal static void RefreshTaskbarTheme()
    {
        try
        {
            var isTaskbarLight = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "SystemUsesLightTheme", 1) is not 0;
            if (isTaskbarLight != _isTaskbarLight)
            {
                _isTaskbarLight = isTaskbarLight;
                TaskbarThemeChanged?.Invoke();
            }
        }
        catch (Exception e) when (e is IOException or SecurityException)
        {
            App.SetAppError(e);
        }
    }

    private static Color? TryParseColour(string? hex)
    {
        if (string.IsNullOrEmpty(hex))
        {
            return null;
        }

        return ParsedColours.GetOrAdd(hex, static value =>
        {
            try
            {
                return ColorConverter.ConvertFromString(value) is Color c ? c : null;
            }
            catch (Exception e) when (e is FormatException or InvalidOperationException)
            {
                return null;
            }
        });
    }
}
