using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Percentage.App.Extensions;
using Percentage.App.Pages;
using Percentage.App.Services;
using Wpf.Ui;
using Wpf.Ui.Appearance;
using static Percentage.App.Properties.Settings;

namespace Percentage.App;

public sealed partial class MainWindow
{
    private readonly Size _firstSize;
    private Size _chosenSize;

    // The size that the window got, which the screen can limit.
    private Size _openedSize;

    public MainWindow()
    {
        SystemThemeWatcher.Watch(this);
        InitializeComponent();
        _firstSize = new Size(Width, Height);
        if (Default.MainWindowSize is { IsEmpty: false } savedSize)
        {
            (Width, Height) = (savedSize.Width, savedSize.Height);
        }

        _chosenSize = new Size(Width, Height);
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
                var size = GetChosenSize(_chosenSize, _openedSize, RestoreBounds.Size);
                if (size != _chosenSize)
                {
                    Default.MainWindowSize = size;
                }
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
        if (ScreenExtensions.GetWorkArea(new WindowInteropHelper(this).Handle) is { } workArea)
        {
            var scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
            if (Height > workArea.Height / scale)
            {
                Height = workArea.Height / scale;
                Top = workArea.Y / scale;
            }

            if (Width > workArea.Width / scale)
            {
                Width = workArea.Width / scale;
                Left = workArea.X / scale;
            }
        }

        _openedSize = RestoreBounds.Size;
    }

    /// <summary>Closing the window then saves its size only if the user changes it from now on.</summary>
    internal void ForgetSize() => (_chosenSize, _openedSize) = (_firstSize, RestoreBounds.Size);

    /// <summary>The size to save: a side that the user did not change stays as it was chosen before.</summary>
    internal static Size GetChosenSize(Size chosen, Size opened, Size closed)
    {
        // A screen with another scale rounds the size.
        return new Size(Choose(chosen.Width, opened.Width, closed.Width),
            Choose(chosen.Height, opened.Height, closed.Height));

        static double Choose(double chosen, double opened, double closed) =>
            Math.Abs(closed - opened) > 1 ? closed : chosen;
    }

    private void OnErrorReportsChanged() => _ = Dispatcher.InvokeAsync(() =>
        ErrorReportItem.Visibility =
            ErrorReporter.Store.Reports.Count > 0 ? Visibility.Visible : Visibility.Collapsed);

    internal void NavigateToPage<T>() where T : Page => NavigationView.Navigate(typeof(T));
}
