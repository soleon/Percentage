using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Percentage.App.Extensions;
using Percentage.App.Services;
using static Percentage.App.Properties.Settings;

namespace Percentage.App;

/// <summary>
///     Shows the battery percentage on top of other windows, in the look of the tray icon but without its size
///     limit. Drag it to move it, drag an edge or turn the mouse wheel to resize it, click it like the tray icon for
///     the details.
/// </summary>
internal sealed partial class FloatingWindow : Window
{
    private const double DefaultHeight = 40;
    private const double MinimumHeight = 16;
    private const double MaximumHeight = 240;
    private const double ScreenMargin = 12;

    // WM_APP. Windows sends it when a full-screen app opens or closes.
    private const int AppBarMessage = 0x8000;

    // A field, because Windows keeps calling it.
    private readonly WinEventHandler _onForegroundChanged;

    // The negative margin keeps a large font centred, so that every font size looks as it does in the tray icon.
    private readonly TextBlock _textBlock = new()
    {
        Margin = new Thickness(0, -16, 0, -16), VerticalAlignment = VerticalAlignment.Center
    };

    private readonly TextBlock _timeText = new()
    {
        Margin = new Thickness(4, -16, 0, -16), VerticalAlignment = VerticalAlignment.Center
    };

    private IntPtr _foregroundHook;
    private IntPtr _handle;
    private bool _isBehindFullScreenApp;
    private bool _isDragged;
    private bool _isMoved;
    private Rect _dragStart;

    internal FloatingWindow()
    {
        ResizeMode = ResizeMode.NoResize;
        ShowActivated = false;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.Width;
        Title = "Battery Percentage Icon";
        Topmost = true;
        WindowStyle = WindowStyle.None;

        _onForegroundChanged = (_, _, _, _, _, _, _) => UpdateZOrder();

        Content = new Viewbox
        {
            Child = new StackPanel
            {
                Children = { _textBlock, _timeText }, Height = NotifyIconExtensions.IconSize,
                Margin = new Thickness(3, 0, 3, 0), Orientation = Orientation.Horizontal
            }
        };
    }

    internal void Update(TrayLook look, BatteryDecision decision, string toolTip)
    {
        look.SetText(_textBlock, decision.FloatingWindowText);

        var time = Default.FloatingWindowShowsTime ? decision.FloatingWindowTime : null;
        look.SetText(_timeText, time ?? string.Empty);
        _timeText.Visibility = time is null ? Visibility.Collapsed : Visibility.Visible;
        ToolTip = toolTip;

        if (!_isDragged)
        {
            var bounds = Default.FloatingWindowBounds;
            Height = bounds.IsEmpty ? DefaultHeight : Math.Clamp(bounds.Height, MinimumHeight, MaximumHeight);
        }

        Show();
        SetBackground(look.Background);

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

    /// <summary>Hides or shows the text. The background stays, so that the user can still find and drag the window.</summary>
    internal void ShowText(bool isShown) => ((UIElement)Content).Opacity = isShown ? 1 : 0;

    /// <summary>Shows <paramref name="colour" />, or for <c>null</c> the acrylic of the main window.</summary>
    private void SetBackground(Brush? colour)
    {
        // The automatic text colour follows the taskbar, not the theme of the apps.
        const int darkMode = 20;
        _ = SetWindowAttribute(darkMode, BrushExtensions.IsTaskbarLight ? 0 : 1);

        // Windows 11 21H2 does not have it. Windows replaces it with a colour while transparency effects are off.
        const int backdropType = 38;
        const int none = 1;
        const int acrylic = 3;
        var isAcrylic = colour is null && !SystemParameters.HighContrast;
        isAcrylic = SetWindowAttribute(backdropType, isAcrylic ? acrylic : none) && isAcrylic;
        Background = isAcrylic ? Brushes.Transparent : colour ?? BrushExtensions.TaskbarBrush;
    }

    private bool SetWindowAttribute(int attribute, int value) =>
        DwmSetWindowAttribute(_handle, attribute, ref value, sizeof(int)) == 0;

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
                var position = KeepInside(KeepCorner(GetSavedArea(), GetArea().Size, screen), screen);
                MoveTo(position.X, position.Y);
                UpdateLayout();
            }
        }
        else
        {
            PlaceInCorner(8);
        }
    }

    /// <summary>The saved place and size, in pixels. The current size can differ, because it follows the text.</summary>
    private Rect GetSavedArea()
    {
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        return Default.FloatingWindowBounds is { IsEmpty: false } bounds
            ? new Rect(bounds.X, bounds.Y, bounds.Width * scale, bounds.Height * scale)
            : Rect.Empty;
    }

    private static Rect? GetScreenArea(Rect area) => area.IsEmpty ? null : ScreenExtensions.GetScreenArea(area);

    /// <summary>The closest position to <paramref name="area" /> that is completely on the screen.</summary>
    internal static Point KeepInside(Rect area, Rect screen) => new(
        Math.Max(screen.Left, Math.Min(area.X, screen.Right - area.Width)),
        Math.Max(screen.Top, Math.Min(area.Y, screen.Bottom - area.Height)));

    /// <summary>Moves the window to a corner of its screen, with the numbers of <see cref="GetEdge" />.</summary>
    internal void MoveToCorner(int corner)
    {
        PlaceInCorner(corner);
        Default.FloatingWindowBounds = GetBounds();
    }

    private void PlaceInCorner(int corner)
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

        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        MoveTo(corner % 3 == 1
                ? workArea.X + ScreenMargin * scale
                : workArea.X + workArea.Width - (int)((ActualWidth + ScreenMargin) * scale),
            corner / 3 == 1
                ? workArea.Y + ScreenMargin * scale
                : workArea.Y + workArea.Height - (int)((ActualHeight + ScreenMargin) * scale));
    }

    /// <summary>Gives the window this height. Its width follows the proportions.</summary>
    internal void SetHeight(double height)
    {
        Height = height;
        MoveToSavedPlace();
        Default.FloatingWindowBounds = GetBounds();
    }

    /// <summary>In pixels.</summary>
    private Rect GetArea()
    {
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        return new Rect(PointToScreen(new Point()), new Size(ActualWidth * scale, ActualHeight * scale));
    }

    /// <summary>In pixels: the scale of WPF's Left and Top depends on the screen that the window is on.</summary>
    private void MoveTo(double left, double top)
    {
        const int noSizeNoZOrderNoActivate = 0x15;
        _ = SetWindowPos(_handle, IntPtr.Zero, (int)Math.Round(left), (int)Math.Round(top), 0, 0,
            noSizeNoZOrderNoActivate);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        this.KeepAcrylic();

        // Keeps the window out of Alt+Tab.
        const int extendedStyle = -20;
        const int toolWindow = 0x80;
        _handle = new WindowInteropHelper(this).Handle;
        _ = SetWindowLong(_handle, extendedStyle, GetWindowLong(_handle, extendedStyle) | toolWindow);
        var source = HwndSource.FromHwnd(_handle)!;
        source.AddHook(OnMessage);

        // Lets the acrylic show through. Drawn without the graphics card, because the window could stay blank with it
        // (see MessageBoxExtensions).
        source.CompositionTarget!.BackgroundColor = Colors.Transparent;
        source.CompositionTarget.RenderMode = RenderMode.SoftwareOnly;
        var wholeWindow = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        _ = DwmExtendFrameIntoClientArea(_handle, ref wholeWindow);

        const int cornerPreference = 33;
        const int round = 2;
        _ = SetWindowAttribute(cornerPreference, round);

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
        const int sizing = 0x214;
        const int moving = 0x216;
        if (_isDragged && message is (sizing or moving))
        {
            // Left, top, right, bottom.
            var sides = new int[4];
            Marshal.Copy(lParam, sides, 0, sides.Length);
            var size = new Vector(sides[2] - sides[0], sides[3] - sides[1]);
            var edge = message == sizing ? wParam.ToInt32() : 0;
            var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;

            // Stays set when the user cancels with Esc, so that it does not count as a click.
            var distance = GetDragDistance(_dragStart, new Point(sides[0], sides[1]), size, edge) / scale;
            _isMoved |= Math.Abs(distance.X) >= SystemParameters.MinimumHorizontalDragDistance ||
                        Math.Abs(distance.Y) >= SystemParameters.MinimumVerticalDragDistance;
            if (message == sizing)
            {
                var area = Resize(_dragStart, size, edge, scale);
                sides =
                [
                    (int)Math.Round(area.Left), (int)Math.Round(area.Top), (int)Math.Round(area.Right),
                    (int)Math.Round(area.Bottom)
                ];
                Marshal.Copy(sides, 0, lParam, sides.Length);
                handled = true;
            }

            return handled ? 1 : 0;
        }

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

        var edge = GetEdge(e.GetPosition(this), RenderSize);
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _dragStart = GetArea();
        _isMoved = false;
        _isDragged = true;
        try
        {
            if (edge == 0)
            {
                DragMove();
            }
            else
            {
                DragEdge(edge);
            }
        }
        finally
        {
            _isDragged = false;
        }

        if (PresentationSource.FromVisual(this) is null)
        {
            // Closed with the keyboard shortcut in the meantime.
            return;
        }

        if (_isMoved)
        {
            // Cancelled with Esc. The saved place can be on a screen that is disconnected, so keep it.
            if (PointToScreen(new Point()) == _dragStart.Location &&
                Math.Abs(ActualHeight * scale - _dragStart.Height) < 1)
            {
                return;
            }

            Default.FloatingWindowBounds = GetBounds();
            MoveToSavedPlace();

            // Again, because a place over the edge would leave the screen when the window gets smaller.
            Default.FloatingWindowBounds = GetBounds();
            return;
        }

        // Undoes the few pixels that the mouse slipped.
        Application.Current.GetNotifyIconWindow().RequestBatteryStatusUpdate();
        if (e.ClickCount == (Default.DoubleClickActivation ? 2 : 1))
        {
            Application.Current.HandleBatteryClick();
        }
    }

    /// <summary>Like <see cref="Window.DragMove" />: returns when the user releases the mouse button.</summary>
    private void DragEdge(int edge)
    {
        const int systemCommand = 0x112;
        const int size = 0xF000;
        const int leftButtonUp = 0x202;
        SizeToContent = SizeToContent.Manual;
        _ = SendMessage(_handle, systemCommand, size + edge, 0);

        // Windows keeps this message for itself, but WPF waits for it.
        _ = SendMessage(_handle, leftButtonUp, 0, 0);
        SizeToContent = SizeToContent.Width;
    }

    protected override void OnQueryCursor(QueryCursorEventArgs e)
    {
        e.Cursor = GetEdge(e.GetPosition(this), RenderSize) switch
        {
            1 or 2 => Cursors.SizeWE,
            3 or 6 => Cursors.SizeNS,
            4 or 8 => Cursors.SizeNWSE,
            5 or 7 => Cursors.SizeNESW,
            _ => Cursors.Arrow
        };
        e.Handled = true;
        base.OnQueryCursor(e);
    }

    /// <summary>
    ///     The edge or corner at this point as Windows counts them (WMSZ_): 1 is left and 2 right, plus 3 for the top or
    ///     6 for the bottom. 0 is the middle.
    /// </summary>
    internal static int GetEdge(Point point, Size size)
    {
        // Leaves the middle half of a small window for moving it.
        var shortSide = Math.Min(size.Width, size.Height);
        var border = Math.Min(12, shortSide / 4);
        if (point.X >= border && point.X < size.Width - border &&
            point.Y >= border && point.Y < size.Height - border)
        {
            return 0;
        }

        // Corners reach further along the edges, to be easier to hit.
        var corner = Math.Min(border * 2, Math.Max(12, shortSide / 3));
        var column = point.X < corner ? 1 : point.X >= size.Width - corner ? 2 : 0;
        var row = point.Y < corner ? 1 : point.Y >= size.Height - corner ? 2 : 0;
        return row * 3 + column;
    }

    /// <summary>
    ///     How far the user dragged, in pixels. For an edge (0 is moving) only its own direction counts, because the
    ///     other one follows the proportions.
    /// </summary>
    internal static Vector GetDragDistance(Rect start, Point location, Vector size, int edge) => edge == 0
        ? location - start.Location
        : new Vector(edge % 3 == 0 ? 0 : size.X - start.Width, edge / 3 == 0 ? 0 : size.Y - start.Height);

    /// <summary>
    ///     Keeps the proportions of <paramref name="start" /> while the user drags an edge to <paramref name="size" />.
    ///     The opposite edge or corner stays where it is. In pixels.
    /// </summary>
    internal static Rect Resize(Rect start, Vector size, int edge, double scale)
    {
        var column = edge % 3;
        var row = edge / 3;
        var factor = Math.Max(column == 0 ? 0 : size.X / start.Width, row == 0 ? 0 : size.Y / start.Height);
        var height = Math.Clamp(start.Height * factor, MinimumHeight * scale, MaximumHeight * scale);
        var width = start.Width * height / start.Height;
        return new Rect(
            column switch { 1 => start.Right - width, 2 => start.X, _ => start.X + (start.Width - width) / 2 },
            row switch { 1 => start.Bottom - height, 2 => start.Y, _ => start.Y + (start.Height - height) / 2 },
            width, height);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);

        // From the saved bounds, because WPF rounds those of the window to whole pixels.
        var bounds = GetScreenArea(GetSavedArea()) is null
            ? GetBounds()
            : Default.FloatingWindowBounds;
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

    /// <summary>
    ///     Where to put a window from <paramref name="area" /> that now has another size or a longer text, so that it
    ///     keeps its distance to the closest corner of the screen.
    /// </summary>
    internal static Rect KeepCorner(Rect area, Size size, Rect screen) => new(
        area.X + area.Right < screen.X + screen.Right ? area.X : area.Right - size.Width,
        area.Y + area.Bottom < screen.Y + screen.Bottom ? area.Y : area.Bottom - size.Height, size.Width, size.Height);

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

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("shell32.dll")]
    private static partial IntPtr SHAppBarMessage(int message, ref AppBarData data);

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left;
        public int Right;
        public int Top;
        public int Bottom;
    }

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
