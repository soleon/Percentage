using System.Windows;
using System.Windows.Controls;
using Percentage.App.Extensions;
using Percentage.App.Resources;
using Percentage.App.Services;
using Wpf.Ui.Controls;
using Wpf.Ui.Extensions;

namespace Percentage.App.Pages;

public sealed partial class AboutPage
{
    // Static, so that closing the window does not lose what the user wrote and chose, also when sending fails
    // after that.
    private static string _feedbackDraft = string.Empty;

    public AboutPage()
    {
        InitializeComponent();
        FeedbackTextBox.Text = _feedbackDraft;

        // The page is reused, and the details include the app language.
        Loaded += (_, _) => DetailsTextBlock.Text = AppDetails.Current.ToString();
    }

    /// <summary>Whether the details go with the feedback. The checkbox binds to it.</summary>
    public static bool IncludesDetails { get; set; } = true;

    private void OnDonationButtonClick(object sender, RoutedEventArgs e) =>
        ExternalProcessExtensions.OpenDonationLocation();

    private void OnFeedbackTextChanged(object sender, TextChangedEventArgs e) =>
        SendFeedbackButton.IsEnabled = !string.IsNullOrWhiteSpace(_feedbackDraft = FeedbackTextBox.Text);

    private void OnRatingButtonClick(object sender, RoutedEventArgs e) => ExternalProcessExtensions.ShowRatingView();

    private void OnSourceCodeButtonClick(object sender, RoutedEventArgs e) =>
        ExternalProcessExtensions.OpenSourceCodeLocation();

    private void OnSendFeedbackButtonClick(object sender, RoutedEventArgs e) => _ = SendFeedbackAsync();

    private async Task SendFeedbackAsync()
    {
        // The window, because the user can open another page while the feedback is sent.
        var window = Window.GetWindow(this) as MainWindow;
        FeedbackPanel.IsEnabled = false;
        var feedback = FeedbackTextBox.Text;
        var isSent = await ErrorReporter.SendFeedbackAsync(feedback, IncludesDetails);
        FeedbackPanel.IsEnabled = true;
        // The user can have changed the text in a new window meanwhile.
        if (isSent && _feedbackDraft == feedback)
        {
            FeedbackTextBox.Clear();
        }

        window?.SnackbarService.Show(Strings.About_SendFeedback,
            isSent ? Strings.ErrorReport_SendSuccess : Strings.About_FeedbackFailure,
            isSent ? ControlAppearance.Success : ControlAppearance.Caution);
    }
}
