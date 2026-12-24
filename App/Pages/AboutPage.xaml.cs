using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using Percentage.App.Extensions;
using Percentage.App.Resources;
using Percentage.App.Services;
using Wpf.Ui.Controls;
using Wpf.Ui.Extensions;

namespace Percentage.App.Pages;

public sealed partial class AboutPage : INotifyPropertyChanged
{
    public AboutPage()
    {
        InitializeComponent();

        Loaded += (_, _) => App.AppErrorSet += OnAppErrorSet;

        Unloaded += (_, _) => App.AppErrorSet -= OnAppErrorSet;
    }

#pragma warning disable CA1822 // WPF ignores PropertyChanged for static properties, so the error would not appear live.
    public Exception? AppError => App.GetAppError();
#pragma warning restore CA1822

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnAppErrorSet(Exception _) => OnPropertyChanged(nameof(AppError));

    private void OnDonationButtonClick(object sender, RoutedEventArgs e) =>
        ExternalProcessExtensions.OpenDonationLocation();

    private void OnFeedbackButtonClick(object sender, RoutedEventArgs e) =>
        ExternalProcessExtensions.OpenFeedbackLocation();

    private void OnGitHubIssuesLinkClick(object sender, RoutedEventArgs e) =>
        ExternalProcessExtensions.OpenFeedbackLocation();

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private void OnRatingButtonClick(object sender, RoutedEventArgs e) => ExternalProcessExtensions.ShowRatingView();

#pragma warning disable VSTHRD100 // Click-event handler must return void; ErrorReporter handles its own errors.
    private async void OnSendReportButtonClick(object sender, RoutedEventArgs e)
#pragma warning restore VSTHRD100
    {
        if (AppError is not { } error)
        {
            return;
        }

        var button = (UIElement)sender;
        button.IsEnabled = false;
        var isSent = await ErrorReporter.SendAsync(ErrorReporter.Describe(error));
        button.IsEnabled = true;

        // Null when the user left the page in the meantime.
        (Window.GetWindow(this) as MainWindow)?.SnackbarService.Show(Strings.About_SendReport,
            isSent ? Strings.About_SendReportSuccess : Strings.About_SendReportFailure,
            isSent ? ControlAppearance.Success : ControlAppearance.Caution);
    }

    private void OnSourceCodeButtonClick(object sender, RoutedEventArgs e) =>
        ExternalProcessExtensions.OpenSourceCodeLocation();
}
