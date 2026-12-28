using System.ComponentModel;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Wpf.Ui.Tray.Controls;

namespace Percentage.App.Controls;

/// <summary>
///     A version of <see cref="NotifyIcon" /> that ensures icons are properly destroyed to prevent memory leaks.
/// </summary>
/// <remarks>
///     WPF-UI.Tray 4.3.0 never destroys the previous HICON when the icon changes. Fixed upstream in
///     lepoco/wpfui#1717 (unreleased as of 4.3.0); once a release includes it, delete this class and use
///     <see cref="NotifyIcon" /> directly.
/// </remarks>
public partial class SafeNotifyIcon : NotifyIcon
{
    /// <summary>
    ///     Reflection field for the internal notification icon manager in Wpf.Ui.
    /// </summary>
    private static readonly FieldInfo InternalNotifyIconManagerField;

    /// <summary>
    ///     Reflection field for the hIcon field in Shell32.NOTIFYICONDATA.
    /// </summary>
    private static readonly FieldInfo Shell32NotifyIconDataHIconField;

    /// <summary>
    ///     Reflection method for Shell32.Shell_NotifyIcon.
    /// </summary>
    private static readonly MethodInfo Shell32NotifyIconMethod;

    /// <summary>
    ///     Reflection property for ShellIconData in INotifyIcon.
    /// </summary>
    private static readonly PropertyInfo ShellIconDataProperty;

    /// <summary>
    ///     Initialises static members of the <see cref="SafeNotifyIcon" /> class.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown if reflection fails to find required members.</exception>
    static SafeNotifyIcon()
    {
        var notifyIconType = typeof(NotifyIcon);

        var wpfUiTrayAssembly = notifyIconType.Assembly;

        InternalNotifyIconManagerField =
            notifyIconType.GetField("internalNotifyIconManager", BindingFlags.NonPublic | BindingFlags.Instance) ??
            throw new InvalidOperationException(
                "Unable to get Wpf.Ui.Tray.Controls.NotifyIcon.internalNotifyIconManager field.");

        ShellIconDataProperty =
            wpfUiTrayAssembly.GetType("Wpf.Ui.Tray.INotifyIcon")
                ?.GetProperty("ShellIconData", BindingFlags.Public | BindingFlags.Instance) ??
            throw new InvalidOperationException("Unable to get Wpf.Ui.Tray.INotifyIcon.ShellIconData property.");

        var shell32Type = wpfUiTrayAssembly.GetType("Wpf.Ui.Tray.Interop.Shell32") ??
                          throw new InvalidOperationException("Unable to get Wpf.Ui.Tray.Interop.Shell32 type.");

        var shell32NotifyIconDataType =
            shell32Type.GetNestedType("NOTIFYICONDATA", BindingFlags.Public | BindingFlags.NonPublic) ??
            throw new InvalidOperationException(
                "Unable to get Wpf.Ui.Tray.Interop.Shell32.NOTIFYICONDATA nested type.");

        Shell32NotifyIconDataHIconField =
            shell32NotifyIconDataType.GetField("hIcon", BindingFlags.Public | BindingFlags.Instance) ??
            throw new InvalidOperationException(
                "Unable to get Wpf.Ui.Tray.Interop.Shell32.NOTIFYICONDATA.hIcon field.");

        Shell32NotifyIconMethod =
            shell32Type.GetMethod("Shell_NotifyIcon", BindingFlags.Public | BindingFlags.Static) ??
            throw new InvalidOperationException("Unable to get Wpf.Ui.Tray.Interop.Shell32.Shell_NotifyIcon method.");
    }

    // Never destroyed, because every blink uses it.
    private static readonly IntPtr BlankIcon = CreateBlankIcon();

    private readonly DispatcherTimer _blinkTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _isBlank;

    /// <summary>Wires the timer that makes the icon blink.</summary>
    public SafeNotifyIcon() => _blinkTimer.Tick += (_, _) => ShowBlankIcon(!_isBlank);

    /// <summary>Raised with <c>true</c> when the icon disappears, and with <c>false</c> when it is back.</summary>
    public event Action<bool>? Blinked;

    /// <summary>Whether the icon disappears every other second.</summary>
    public bool Blinks
    {
        get => _blinkTimer.IsEnabled;
        set
        {
            if (value == _blinkTimer.IsEnabled)
            {
                return;
            }

            _blinkTimer.IsEnabled = value;
            ShowBlankIcon(false);
        }
    }

    // A transparent picture: the first mask keeps every pixel of the taskbar, and the second one changes none.
    private static IntPtr CreateBlankIcon()
    {
        const int size = 32;
        Span<byte> keep = stackalloc byte[size * size / 8];
        keep.Fill(0xFF);
        return CreateIcon(IntPtr.Zero, size, size, 1, 1, keep, stackalloc byte[size * size / 8]);
    }

    [LibraryImport("user32.dll")]
    private static partial IntPtr CreateIcon(IntPtr instance, int width, int height, byte planes, byte bitsPerPixel,
        ReadOnlySpan<byte> andMask, ReadOnlySpan<byte> xorMask);

    /// <summary>
    ///     Destroys an icon and frees any memory the icon occupied.
    /// </summary>
    /// <param name="hIcon">A handle to the icon to be destroyed. The icon must not be in use.</param>
    /// <returns>If the function succeeds, the return value is nonzero. If the function fails, the return value is zero.</returns>
    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(IntPtr hIcon);

    /// <inheritdoc />
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        // Until the first icon is set, WPF-UI shows a placeholder whose handle belongs to a
        // System.Drawing.Icon. Its finalizer destroys that handle, so it must not be destroyed here.
        if (e.Property == IconProperty && e.OldValue is not null)
        {
            var shellIconDataHIcon = (IntPtr)Shell32NotifyIconDataHIconField.GetValue(GetShellIconData())!;

            if (shellIconDataHIcon != IntPtr.Zero && !DestroyIcon(shellIconDataHIcon))
            {
                // The whole point of this class is to plug WPF-UI's HICON leak; if DestroyIcon
                // ever fails, we want the failure to surface (as an error report) rather than
                // resume leaking handles silently.
                // The text is always the same, so that a repeated failure counts as one error, and
                // the service only accepts errors with a stack trace.
                App.SetAppError(ExceptionDispatchInfo.SetCurrentStackTrace(
                    new Win32Exception(Marshal.GetLastPInvokeError(), "DestroyIcon failed.")));
            }
        }

        base.OnPropertyChanged(e);
    }

    /// <summary>
    ///     Adds the icon to the taskbar again if it is missing, because Explorer has restarted or was too
    ///     busy to accept it. Windows ignores this when the icon is present. WPF-UI's own
    ///     <see cref="NotifyIcon.Register" /> would leave an icon handle and a hidden window behind each time.
    /// </summary>
    public void EnsureInTaskbar() => SendToTaskbar(0);

    /// <summary>
    ///     Removes the icon until the next <see cref="EnsureInTaskbar" />. Windows ignores this when it is missing.
    /// </summary>
    public void RemoveFromTaskbar() => SendToTaskbar(2);

    private void ShowBlankIcon(bool isBlank)
    {
        _isBlank = isBlank;
        Blinked?.Invoke(isBlank);

        // Only for this call: WPF-UI and the code above keep using the real icon.
        var data = GetShellIconData();
        var icon = Shell32NotifyIconDataHIconField.GetValue(data);
        try
        {
            if (isBlank)
            {
                Shell32NotifyIconDataHIconField.SetValue(data, BlankIcon);
            }

            SendToTaskbar(1);
        }
        finally
        {
            Shell32NotifyIconDataHIconField.SetValue(data, icon);
        }
    }

    /// <param name="message">NIM_ADD (0), NIM_MODIFY (1) or NIM_DELETE (2).</param>
    private void SendToTaskbar(int message) =>
        Shell32NotifyIconMethod.Invoke(null,
            [Enum.ToObject(Shell32NotifyIconMethod.GetParameters()[0].ParameterType, message), GetShellIconData()]);

    private object? GetShellIconData() =>
        ShellIconDataProperty.GetValue(InternalNotifyIconManagerField.GetValue(this));
}
