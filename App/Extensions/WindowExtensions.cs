using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Percentage.App.Extensions;

internal static partial class WindowExtensions
{
    /// <summary>
    ///     Shows the acrylic also while another window is active, when Windows would replace it with a colour. Call it
    ///     after <c>base.OnSourceInitialized</c>: the window frame of WPF-UI handles the same message, and WPF asks the
    ///     newest hook first.
    /// </summary>
    internal static void KeepAcrylic(this Window window)
    {
        // WM_NCACTIVATE
        const int activateFrame = 0x86;

        // As WPF does, or Windows would draw its own title bar over that of the app.
        const int noRedraw = -1;
        var handle = new WindowInteropHelper(window).Handle;
        HwndSource.FromHwnd(handle)!.AddHook(
            (IntPtr _, int message, IntPtr _, IntPtr _, ref bool handled) =>
            {
                if (message != activateFrame)
                {
                    return IntPtr.Zero;
                }

                handled = true;
                return DefWindowProc(handle, activateFrame, 1, noRedraw);
            });

        // The floating window opens without becoming active.
        _ = DefWindowProc(handle, activateFrame, 1, noRedraw);
    }

    [LibraryImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static partial IntPtr DefWindowProc(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
}
