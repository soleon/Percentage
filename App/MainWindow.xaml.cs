using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Percentage.App.Extensions;
using Percentage.App.Pages;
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

    /// <summary>
    ///     Whether the Details page is in front of all other windows. Not <see cref="Window.IsActive" />, because a
    ///     click on the taskbar has already taken the focus away.
    /// </summary>
    internal bool IsShowingDetails =>
        WindowState != WindowState.Minimized &&
        NavigationView.SelectedItem?.TargetPageType == typeof(DetailsPage) &&
        ScreenExtensions.IsInFront(new WindowInteropHelper(this).Handle);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        this.KeepAcrylic();
        this.RedrawOnceOpen();

        // WPF centres the window but does not keep it on the screen. On a small screen, or with a large display
        // scale, the title bar would be above the screen, so the window could not be moved or closed.
        if (ScreenExtensions.GetWorkArea(new WindowInteropHelper(this).Handle) is not { } workArea)
        {
            return;
        }

        var scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
        var height = workArea.Height / scale;
        if (Height > height)
        {
            Height = height;
            Top = workArea.Y / scale;
        }
    }

    private void OnErrorReportsChanged() => _ = Dispatcher.InvokeAsync(() =>
        ErrorReportItem.Visibility =
            ErrorReporter.Store.Reports.Count > 0 ? Visibility.Visible : Visibility.Collapsed);

    internal void NavigateToPage<T>() where T : Page => NavigationView.Navigate(typeof(T));
}
