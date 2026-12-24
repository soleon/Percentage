using System.Windows;
using Percentage.App.Extensions;

namespace Percentage.App.Pages;

public sealed partial class AboutPage
{
    public AboutPage()
    {
        InitializeComponent();
    }

    private void OnDonationButtonClick(object sender, RoutedEventArgs e) =>
        ExternalProcessExtensions.OpenDonationLocation();

    private void OnFeedbackButtonClick(object sender, RoutedEventArgs e) =>
        ExternalProcessExtensions.OpenFeedbackLocation();

    private void OnRatingButtonClick(object sender, RoutedEventArgs e) => ExternalProcessExtensions.ShowRatingView();

    private void OnSourceCodeButtonClick(object sender, RoutedEventArgs e) =>
        ExternalProcessExtensions.OpenSourceCodeLocation();
}
