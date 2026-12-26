using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Percentage.App.Extensions;
using Percentage.App.Pages;
using Percentage.App.Services;
using static Percentage.App.Properties.Settings;

namespace Percentage.App;

/// <summary>
///     Shows the battery percentage on top of other windows, in the look of the tray icon but without its size
///     limit. Drag it to move it, turn the mouse wheel to resize it, click it like the tray icon for the details.
/// </summary>
internal sealed partial class FloatingWindow : Window
{
    private const double DefaultHeight = 40;
    private const double MinimumHeight = 16;
    private const double MaximumHeight = 240;
    private const double ScreenMargin = 12;

    // WM_APP. Windows sends it when a full-screen app opens or closes.
    private const int AppBarMessage = 0x8000;

    private readonly Border _background = new()
    {
        CornerRadius = NotifyIconExtensions.IconCornerRadius,
        Height = NotifyIconExtensions.IconSize,
        Padding = new Thickness(3, 0, 3, 0)
    };

    // A field, because Windows keeps calling it.
    private readonly WinEventHandler _onForegroundChanged;

    // The negative margin keeps a large font centred, so that every font size looks as it does in the tray icon.
    private readonly TextBlock _textBlock = new()
    {
        Margin = new Thickness(0, -16, 0, -16), VerticalAlignment = VerticalAlignment.Center
    };

    private IntPtr _foregroundHook;
    private IntPtr _handle;
    private bool _isBehindFullScreenApp;
    private bool _isDragged;

    internal FloatingWindow()
    {
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowActivated = false;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.Width;
        Title = "Battery Percentage Icon";
        Topmost = true;
        WindowStyle = WindowStyle.None;

        _onForegroundChanged = (_, _, _, _, _, _, _) => UpdateZOrder();

        _background.Child = _textBlock;
        Content = new Viewbox { Child = _background };
    }

    internal void Update(TrayLook look, BatteryDecision decision, string toolTip)
    {
        look.SetText(_textBlock, decision.FloatingWindowText);
        _background.Background = look.Background ?? BrushExtensions.TaskbarBrush;
        ToolTip = toolTip;

        var bounds = Default.FloatingWindowBounds;
        Height = bounds.IsEmpty ? DefaultHeight : Math.Clamp(bounds.Height, MinimumHeight, MaximumHeight);
        Show();

        // Windows can minimize it, for example with a screen that is disconnected.
        WindowState = WindowState.Normal;

        // Windows ignores this unless the window is new to it, or Explorer has restarted.
        const int abmNew = 0;
        if (SendAppBarMessage(abmNew))
        {
            _isBehindFullScreenApp = false;
            UpdateZOrder();
        }

        // Every time, because its screen may be connected again, or not any more.
        MoveToSavedPlace();
    }

    private void MoveToSavedPlace()
    {
        if (_isDragged)
        {
            return;
        }

        UpdateLayout();
        if (GetScreenArea(GetSavedArea()) is { } screen)
        {
            // Twice, because the size in pixels changes with the scale of the screen.
            for (var i = 0; i < 2; i++)
            {
                var position = KeepInside(GetSavedArea(), screen);
                MoveTo(position.X, position.Y);
                UpdateLayout();
            }
        }
        else
        {
            MoveToCorner();
        }
    }

    /// <summary>The saved place with the current size, in pixels.</summary>
    private Rect GetSavedArea()
    {
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        return Default.FloatingWindowBounds is { IsEmpty: false } bounds
            ? new Rect(bounds.X, bounds.Y, ActualWidth * scale, ActualHeight * scale)
            : Rect.Empty;
    }

    private static Rect? GetScreenArea(Rect area) => area.IsEmpty ? null : ScreenExtensions.GetScreenArea(area);

    /// <summary>The closest position to <paramref name="area" /> that is completely on the screen.</summary>
    internal static Point KeepInside(Rect area, Rect screen) => new(
        Math.Max(screen.Left, Math.Min(area.X, screen.Right - area.Width)),
        Math.Max(screen.Top, Math.Min(area.Y, screen.Bottom - area.Height)));

    private void MoveToCorner()
    {
        if (ScreenExtensions.GetWorkArea(_handle) is not { } workArea)
        {
            return;
        }

        if (ScreenExtensions.GetScreen(_handle) == IntPtr.Zero)
        {
            // Onto the screen first, so that the window takes on its scale.
            MoveTo(workArea.X, workArea.Y);
            UpdateLayout();
        }

        var scale = VisualTreeHelper.GetDpi(this);
        MoveTo(workArea.X + workArea.Width - (int)((ActualWidth + ScreenMargin) * scale.DpiScaleX),
            workArea.Y + workArea.Height - (int)((ActualHeight + ScreenMargin) * scale.DpiScaleY));
    }

    /// <summary>In pixels: the scale of WPF's Left and Top depends on the screen that the window is on.</summary>
    private void MoveTo(double left, double top)
    {
        const int noSizeNoZOrderNoActivate = 0x15;
        _ = SetWindowPos(_handle, IntPtr.Zero, (int)left, (int)top, 0, 0, noSizeNoZOrderNoActivate);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // Keeps the window out of Alt+Tab.
        const int extendedStyle = -20;
        const int toolWindow = 0x80;
        _handle = new WindowInteropHelper(this).Handle;
        _ = SetWindowLong(_handle, extendedStyle, GetWindowLong(_handle, extendedStyle) | toolWindow);
        HwndSource.FromHwnd(_handle)!.AddHook(OnMessage);

        if (Default.FloatingWindowBounds is { IsEmpty: false } bounds)
        {
            MoveTo(bounds.X, bounds.Y);
        }

        // Not for the windows of this app, or this window would cover the menu of the tray icon.
        const int foregroundChanged = 3;
        const int skipOwnProcess = 2;
        _foregroundHook = SetWinEventHook(foregroundChanged, foregroundChanged, IntPtr.Zero, _onForegroundChanged, 0, 0,
            skipOwnProcess);
    }

    protected override void OnClosed(EventArgs e)
    {
        const int abmRemove = 1;
        _ = SendAppBarMessage(abmRemove);
        _ = UnhookWinEvent(_foregroundHook);
        base.OnClosed(e);
    }

    private IntPtr OnMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int fullScreenApp = 2;
        if (message == AppBarMessage && wParam == fullScreenApp)
        {
            // A full-screen app on another screen does not matter.
            // shortcut: Windows only reports when the last one closes, so with one on each screen, this window
            // stays behind until both are closed. Compare the active window with its screen if users notice.
            _isBehindFullScreenApp = lParam != IntPtr.Zero &&
                                     (_isBehindFullScreenApp ||
                                      ScreenExtensions.GetNearestScreen(GetForegroundWindow()) ==
                                      ScreenExtensions.GetNearestScreen(window));
            UpdateZOrder();
        }

        return IntPtr.Zero;
    }

    private bool SendAppBarMessage(int message)
    {
        var data = new AppBarData
        {
            Size = Marshal.SizeOf<AppBarData>(), Window = _handle, CallbackMessage = AppBarMessage
        };
        return SHAppBarMessage(message, ref data) != IntPtr.Zero;
    }

    // The taskbar is a topmost window too, and covers this one when the user clicks it.
    private void UpdateZOrder()
    {
        const int topmost = -1;
        const int bottom = 1;
        const int noSizeNoMoveNoActivate = 0x13;
        _ = SetWindowPos(_handle, _isBehindFullScreenApp ? bottom : topmost, 0, 0, 0, 0, noSizeNoMoveNoActivate);
    }

    // Alt+F4 must not close it, because the setting would still be on. Windows and the app can close it anyway.
    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = Default.BatteryDisplay != BatteryDisplay.TrayIcon;
        base.OnClosing(e);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);

        var start = PointToScreen(new Point());
        _isDragged = true;
        try
        {
            DragMove();
        }
        finally
        {
            _isDragged = false;
        }

        var distance = (PointToScreen(new Point()) - start) / VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (Math.Abs(distance.X) >= SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(distance.Y) >= SystemParameters.MinimumVerticalDragDistance)
        {
            Default.FloatingWindowBounds = GetBounds();
            MoveToSavedPlace();

            // Again, because a place over the edge would leave the screen when the window gets smaller.
            Default.FloatingWindowBounds = GetBounds();
        }
        else if (e.ClickCount == (Default.DoubleClickActivation ? 2 : 1))
        {
            Application.Current.ActivateMainWindow().NavigateToPage<DetailsPage>();
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);

        // From the saved bounds, because WPF rounds those of the window to whole pixels.
        var bounds = GetScreenArea(GetSavedArea()) is null
            ? GetBounds()
            : Default.FloatingWindowBounds with { Width = ActualWidth };
        bounds = Resize(bounds, e.Delta, VisualTreeHelper.GetDpi(this).DpiScaleX);
        Default.FloatingWindowBounds = bounds;
        Height = bounds.Height;
        MoveToSavedPlace();
    }

    /// <summary>Grows or shrinks around the centre.</summary>
    internal static Rect Resize(Rect bounds, int wheelDelta, double scale)
    {
        // A mouse sends 120 for each step, a touchpad many small numbers.
        var height = Math.Clamp(bounds.Height * Math.Pow(1.1, wheelDelta / 120d), MinimumHeight, MaximumHeight);
        var width = bounds.Width * height / bounds.Height;
        return new Rect(bounds.X - (width - bounds.Width) / 2 * scale, bounds.Y - (height - bounds.Height) / 2 * scale,
            width, height);
    }

    // The position in pixels, but the size in WPF units, so that it follows the display scale.
    // shortcut: pixels count from the main screen, so the window is in another place while another screen is the main
    // one, until the user drags it. Save the screen and the distance to its edges if users notice.
    private Rect GetBounds() => new(PointToScreen(new Point()), new Size(ActualWidth, Height));

    private delegate void WinEventHandler(IntPtr hook, int eventType, IntPtr window, int objectId, int childId,
        int threadId, int time);

    [LibraryImport("user32.dll")]
    private static partial IntPtr SetWinEventHook(int firstEvent, int lastEvent, IntPtr module, WinEventHandler handler,
        int processId, int threadId, int flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnhookWinEvent(IntPtr hook);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(IntPtr window, IntPtr insertAfter, int left, int top, int width, int height,
        int flags);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static partial int GetWindowLong(IntPtr window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static partial int SetWindowLong(IntPtr window, int index, int value);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("shell32.dll")]
    private static partial IntPtr SHAppBarMessage(int message, ref AppBarData data);

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public int Size;
        public IntPtr Window;
        public int CallbackMessage;
        public int Edge;
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public IntPtr Parameter;
    }
}
