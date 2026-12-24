using System.ComponentModel;
using System.Windows;
using Percentage.App.Extensions;
using Percentage.App.Resources;
using Percentage.App.Services;
using Wpf.Ui.Controls;
using Wpf.Ui.Extensions;

namespace Percentage.App.Pages;

/// <summary>Lets the user review and send the last error. The navigation only shows this page after an error.</summary>
public sealed partial class ErrorReportPage : INotifyPropertyChanged
{
    public ErrorReportPage()
    {
        InitializeComponent();

        Loaded += (_, _) => App.AppErrorSet += OnAppErrorSet;

        Unloaded += (_, _) => App.AppErrorSet -= OnAppErrorSet;
    }

#pragma warning disable CA1822 // WPF ignores PropertyChanged for static properties, so a new error would not appear live.
    public string? Report => App.GetAppError() is { } error ? ErrorReporter.CreateReport(error).ToString() : null;
#pragma warning restore CA1822

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnAppErrorSet(Exception _) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Report)));

    private void OnGitHubIssuesLinkClick(object sender, RoutedEventArgs e) =>
        ExternalProcessExtensions.OpenFeedbackLocation();

#pragma warning disable VSTHRD100 // Click-event handler must return void; ErrorReporter handles its own errors.
    private async void OnSendButtonClick(object sender, RoutedEventArgs e)
#pragma warning restore VSTHRD100
    {
        if (App.GetAppError() is not { } error)
        {
            return;
        }

        var button = (UIElement)sender;
        button.IsEnabled = false;
        var isSent = await ErrorReporter.SendAsync(ErrorReporter.CreateReport(error));
        button.IsEnabled = true;

        // Null when the user left the page in the meantime.
        (Window.GetWindow(this) as MainWindow)?.SnackbarService.Show(Strings.ErrorReport_Send,
            isSent ? Strings.ErrorReport_SendSuccess : Strings.ErrorReport_SendFailure,
            isSent ? ControlAppearance.Success : ControlAppearance.Caution);
    }

    private void OnShowButtonClick(object sender, RoutedEventArgs e)
    {
        ReportTextBox.Visibility = Visibility.Visible;
        // The button has done its job; without it, the keyboard focus needs a new place.
        ReportTextBox.Focus();
        ((UIElement)sender).Visibility = Visibility.Collapsed;
    }
}
