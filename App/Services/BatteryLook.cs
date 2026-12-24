using Codify.System.ComponentModel;

namespace Percentage.App.Services;

/// <summary>
///     The font and colours of the tray icon. Each of the three parts is either the look's own, or the
///     global one. The global look itself ignores the <c>UsesGlobal...</c> values.
/// </summary>
/// <remarks>The property names are stored in the user's settings, so do not rename them.</remarks>
internal class BatteryLook : NotificationObject
{
    private string? _background;
    private string? _foreground;
    private string _fontFamily = App.DefaultTrayIconFontFamily;
    private double _fontSize = App.DefaultTrayIconFontSize;
    private bool _isBackgroundAuto = true;
    private bool _isFontBold;
    private bool _isFontUnderlined;
    private bool _isForegroundAuto = true;
    private bool _usesGlobalBackground = true;
    private bool _usesGlobalFont = true;
    private bool _usesGlobalForeground = true;

    public bool UsesGlobalFont
    {
        get => _usesGlobalFont;
        set => SetValue(ref _usesGlobalFont, value);
    }

    public string FontFamily
    {
        get => _fontFamily;
        set
        {
            // The font list has no selection when the font is not installed.
            if (!string.IsNullOrEmpty(value))
            {
                SetValue(ref _fontFamily, value);
            }
        }
    }

    public double FontSize
    {
        get => _fontSize;
        // An unusable size from a damaged settings file would stop the tray icon from being drawn.
        set => SetValue(ref _fontSize, Math.Clamp(value, 4, 28));
    }

    public bool IsFontBold
    {
        get => _isFontBold;
        set => SetValue(ref _isFontBold, value);
    }

    public bool IsFontUnderlined
    {
        get => _isFontUnderlined;
        set => SetValue(ref _isFontUnderlined, value);
    }

    public bool UsesGlobalForeground
    {
        get => _usesGlobalForeground;
        set => SetValue(ref _usesGlobalForeground, value);
    }

    /// <summary>Whether the foreground follows the Windows theme instead of <see cref="Foreground" />.</summary>
    public bool IsForegroundAuto
    {
        get => _isForegroundAuto;
        set => SetValue(ref _isForegroundAuto, value);
    }

    public string? Foreground
    {
        get => _foreground;
        set => SetValue(ref _foreground, value);
    }

    public bool UsesGlobalBackground
    {
        get => _usesGlobalBackground;
        set => SetValue(ref _usesGlobalBackground, value);
    }

    /// <summary>Whether the background is transparent instead of <see cref="Background" />.</summary>
    public bool IsBackgroundAuto
    {
        get => _isBackgroundAuto;
        set => SetValue(ref _isBackgroundAuto, value);
    }

    public string? Background
    {
        get => _background;
        set => SetValue(ref _background, value);
    }
}
