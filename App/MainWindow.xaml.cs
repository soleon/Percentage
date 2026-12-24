using System.Windows;
using System.Windows.Controls;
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

        App.AppErrorSet += OnAppErrorSet;
        if (App.GetAppError() is { } error)
        {
            OnAppErrorSet(error);
        }

        // SystemThemeWatcher keeps every watched window in a static list until UnWatch; the
        // window still has its handle during Closing. UnWatch throws for a window that never
        // loaded, which the Loaded-time Watch hook would not have registered anyway.
        Closing += (_, _) =>
        {
            App.AppErrorSet -= OnAppErrorSet;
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

    // Errors can come from any thread.
    private void OnAppErrorSet(Exception error) =>
        _ = Dispatcher.InvokeAsync(() => ErrorReportItem.Visibility = Visibility.Visible);

    internal void NavigateToPage<T>() where T : Page => NavigationView.Navigate(typeof(T));
}
