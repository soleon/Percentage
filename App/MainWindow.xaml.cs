using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Percentage.App.Services;
using Wpf.Ui;
using Wpf.Ui.Appearance;

namespace Percentage.App;

public sealed partial class MainWindow
{
    public MainWindow()
    {
        SystemThemeWatcher.Watch(this);
        InitializeComponent();
        SnackbarService.SetSnackbarPresenter(SnackbarPresenter);

        ErrorReporter.Store.Changed += OnErrorReportsChanged;
        OnErrorReportsChanged();

        // SystemThemeWatcher keeps every watched window in a static list until UnWatch; the
        // window still has its handle during Closing. UnWatch throws for a window that never
        // loaded, which the Loaded-time Watch hook would not have registered anyway.
        Closing += (_, _) =>
        {
            ErrorReporter.Store.Changed -= OnErrorReportsChanged;
            if (IsLoaded)
            {
                SystemThemeWatcher.UnWatch(this);
            }
        };
    }

    /// <summary>
    ///     Snackbar service for this window. Per window rather than static: WPF-UI's service caches
    ///     its Snackbar bound to the first presenter, which would keep a closed window alive and
    ///     send later snackbars to it.
    /// </summary>
    internal ISnackbarService SnackbarService { get; } = new SnackbarService();

    // WPF centres the window but does not keep it on the screen. On a small screen, or with a large display
    // scale, the title bar would be above the screen, so the window could not be moved or closed.
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        const int nearest = 2;
        var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(new WindowInteropHelper(this).Handle, nearest), ref monitor))
        {
            return;
        }

        var scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
        var height = (monitor.WorkBottom - monitor.WorkTop) / scale;
        if (Height > height)
        {
            Height = height;
            Top = monitor.WorkTop / scale;
        }
    }

    [LibraryImport("user32.dll")]
    private static partial IntPtr MonitorFromWindow(IntPtr window, int flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public int Left, Top, Right, Bottom;
        public int WorkLeft, WorkTop, WorkRight, WorkBottom;
        public int Flags;
    }

    private void OnErrorReportsChanged() => _ = Dispatcher.InvokeAsync(() =>
        ErrorReportItem.Visibility =
            ErrorReporter.Store.Reports.Count > 0 ? Visibility.Visible : Visibility.Collapsed);

    internal void NavigateToPage<T>() where T : Page => NavigationView.Navigate(typeof(T));
}
