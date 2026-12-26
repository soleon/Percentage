using System.Windows;
using Percentage.App.Extensions;
using static Percentage.App.Properties.Settings;

namespace Percentage.App.Pages;

public partial class DetailsPage
{
    public DetailsPage()
    {
        InitializeComponent();
    }

    private void OnRefreshButtonClick(object sender, RoutedEventArgs e)
    {
        BatteryInformation.RequestUpdate();
        Application.Current.GetNotifyIconWindow().RequestBatteryStatusUpdate();
    }

    private void OnTrayIconHintCloseButtonClick(object sender, RoutedEventArgs e) => Default.ShowTrayIconHint = false;
}
