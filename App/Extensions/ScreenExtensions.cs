using System.Runtime.InteropServices;
using System.Windows;

namespace Percentage.App.Extensions;

/// <summary>
///     Finds the screen of a window, and what covers it. <see cref="SystemParameters.WorkArea" /> knows only the main
///     screen, in the scale from sign-in.
/// </summary>
internal static partial class ScreenExtensions
{
    /// <summary>The screen that the window is on, or zero for none.</summary>
    internal static IntPtr GetScreen(IntPtr window) => MonitorFromWindow(window, 0);

    /// <summary>The screen that shows the largest part of this area, or <c>null</c> for none. Both in pixels.</summary>
    internal static Rect? GetScreenArea(Rect area)
    {
        var rectangle = new ScreenRectangle
        {
            Left = (int)area.Left, Top = (int)area.Top, Right = (int)area.Right, Bottom = (int)area.Bottom
        };
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfo(MonitorFromRect(ref rectangle, 0), ref info)
            ? new Rect(new Point(info.Left, info.Top), new Point(info.Right, info.Bottom))
            : null;
    }

    /// <summary>The screen that the window is on or closest to.</summary>
    internal static IntPtr GetNearestScreen(IntPtr window) => MonitorFromWindow(window, 2);

    /// <summary>The part of the nearest screen without the taskbar, in pixels.</summary>
    internal static Int32Rect? GetWorkArea(IntPtr window)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfo(GetNearestScreen(window), ref info)
            ? new Int32Rect(info.WorkLeft, info.WorkTop, info.WorkRight - info.WorkLeft, info.WorkBottom - info.WorkTop)
            : null;
    }

    /// <summary>Whether no other window is in front, apart from those that always are, such as the taskbar.</summary>
    internal static bool IsInFront(IntPtr window)
    {
        const int extendedStyle = -20;
        const int topmost = 8;
        const int cloaked = 14;
        var isInFront = false;

        // From front to back.
        _ = EnumWindows((other, _) =>
        {
            // A cloaked window is on another desktop, or belongs to a closed app that Windows keeps ready.
            if (!IsWindowVisible(other) ||
                (DwmGetWindowAttribute(other, cloaked, out var reason, sizeof(int)) == 0 && reason != 0))
            {
                return 1;
            }

            isInFront = other == window;
            return !isInFront && (GetWindowLong(other, extendedStyle) & topmost) != 0 ? 1 : 0;
        }, 0);
        return isInFront;
    }

    private delegate int WindowHandler(IntPtr window, IntPtr parameter);

    [LibraryImport("user32.dll")]
    private static partial int EnumWindows(WindowHandler handler, IntPtr parameter);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(IntPtr window);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static partial int GetWindowLong(IntPtr window, int index);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

    [LibraryImport("user32.dll")]
    private static partial IntPtr MonitorFromWindow(IntPtr window, int flags);

    [LibraryImport("user32.dll")]
    private static partial IntPtr MonitorFromRect(ref ScreenRectangle rectangle, int flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct ScreenRectangle
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public int Left, Top, Right, Bottom;
        public int WorkLeft, WorkTop, WorkRight, WorkBottom;
        public int Flags;
    }
}
