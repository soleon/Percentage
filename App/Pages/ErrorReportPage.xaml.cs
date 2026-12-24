using System.Collections.ObjectModel;
using System.Windows;
using Percentage.App.Resources;
using Percentage.App.Services;
using Wpf.Ui.Controls;
using Wpf.Ui.Extensions;

namespace Percentage.App.Pages;

/// <summary>Lets the user review, send and delete the unsent error reports, also those of earlier runs.</summary>
public sealed partial class ErrorReportPage
{
    private readonly ObservableCollection<PendingErrorReport> _reports = [];

    public ErrorReportPage()
    {
        InitializeComponent();
        ReportList.ItemsSource = _reports;

        Loaded += (_, _) =>
        {
            ErrorReporter.Store.Changed -= OnStoreChanged;
            ErrorReporter.Store.Changed += OnStoreChanged;
            UpdateReports();
        };

        Unloaded += (_, _) => ErrorReporter.Store.Changed -= OnStoreChanged;
    }

    private void OnStoreChanged() => _ = Dispatcher.InvokeAsync(UpdateReports);

    // Keeps the reports that did not change, because the user may be reading one.
    private void UpdateReports()
    {
        var reports = ErrorReporter.Store.Reports;
        foreach (var report in _reports.Except(reports).ToList())
        {
            _reports.Remove(report);
        }

        for (var i = 0; i < reports.Count; i++)
        {
            if (!_reports.Contains(reports[i]))
            {
                _reports.Insert(i, reports[i]);
            }
        }

        EmptyTextBlock.Visibility = reports.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ErrorInfoBar.Visibility = reports.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SendAllButton.Visibility = reports.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnDeleteButtonClick(object sender, RoutedEventArgs e)
    {
        var report = GetReport(sender);
        _ = Task.Run(() => ErrorReporter.Store.Remove(report));
    }

    private void OnSendAllButtonClick(object sender, RoutedEventArgs e) =>
        _ = SendAsync(sender, ErrorReporter.Store.Reports);

    private void OnSendButtonClick(object sender, RoutedEventArgs e) => _ = SendAsync(sender, [GetReport(sender)]);

    private void OnShowButtonClick(object sender, RoutedEventArgs e)
    {
        var button = (FrameworkElement)sender;
        var textBox = (UIElement)button.Tag;
        textBox.Visibility = Visibility.Visible;
        // The button has done its job; without it, the keyboard focus needs a new place.
        textBox.Focus();
        button.Visibility = Visibility.Collapsed;
    }

    private async Task SendAsync(object sender, IReadOnlyList<PendingErrorReport> reports)
    {
        // The window, because the page can be gone when the report is sent.
        var window = Window.GetWindow(this) as MainWindow;
        var button = (UIElement)sender;
        button.IsEnabled = false;
        var isSent = await ErrorReporter.SendAsync(reports);
        button.IsEnabled = true;

        window?.SnackbarService.Show(Strings.Nav_ErrorReport,
            isSent ? Strings.ErrorReport_SendSuccess : Strings.ErrorReport_SendFailure,
            isSent ? ControlAppearance.Success : ControlAppearance.Caution);
    }

    private static PendingErrorReport GetReport(object button) =>
        (PendingErrorReport)((FrameworkElement)button).DataContext;
}
