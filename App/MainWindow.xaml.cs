using System.Windows;
using System.Windows.Controls;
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

    private void OnErrorReportsChanged() => _ = Dispatcher.InvokeAsync(() =>
        ErrorReportItem.Visibility =
            ErrorReporter.Store.Reports.Count > 0 ? Visibility.Visible : Visibility.Collapsed);

    internal void NavigateToPage<T>() where T : Page => NavigationView.Navigate(typeof(T));
}
