namespace Percentage.App.Services;

/// <summary>
///     Where the battery percentage is shown. One setting instead of two switches, so that it is always shown
///     somewhere.
/// </summary>
/// <remarks>The names are stored in the user's settings, so do not rename them.</remarks>
internal enum BatteryDisplay
{
    TrayIcon,
    FloatingWindow,
    Both
}
