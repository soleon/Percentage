using System.IO;
using System.Windows;
using System.Windows.Media;

namespace Percentage.App.Extensions;

/// <summary>Font helpers.</summary>
internal static class FontExtensions
{
    private static readonly FontFamily DefaultFont = new(App.DefaultTrayIconFontFamily);

    /// <summary>
    ///     Returns <paramref name="family" />, or the default tray font when it is null or cannot be
    ///     loaded. Windows can list a font whose file is gone or damaged, and drawing text with it throws.
    /// </summary>
    internal static FontFamily OrDefault(this FontFamily? family, FontWeight weight)
    {
        if (family is null)
        {
            return DefaultFont;
        }

        try
        {
            _ = new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal).TryGetGlyphTypeface(out _);
            return family;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
        {
            return DefaultFont;
        }
    }
}
