using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Windows;
using Percentage.App.Extensions;
using Percentage.App.Resources;
using Percentage.App.Services;
using Wpf.Ui.Controls;
using MessageBox = Wpf.Ui.Controls.MessageBox;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace Percentage.App.Pages;

/// <summary>Lets the user change the looks of the tray icon, and add, change and delete battery levels.</summary>
public sealed partial class BatteryLevelsPage
{
    private BatteryLevelSettings _settings;
    private BatteryLevel? _addedLevel;

    public BatteryLevelsPage()
    {
        InitializeComponent();
        ShowSettings();
    }

    /// <summary>Hides the power mode of the levels on a PC without power modes.</summary>
    public static Visibility PowerModeVisibility =>
        PowerMode.Get(PowerMode.IsOnBattery) is null ? Visibility.Collapsed : Visibility.Visible;

    [MemberNotNull(nameof(_settings))]
    private void ShowSettings()
    {
        _settings = BatteryLevelSettings.Current;

        // Only now, so that a level does not move away while the user changes its percentage.
        _settings.Sort();
        GlobalExpander.DataContext = _settings.Global;
        ChargingExpander.DataContext = _settings.Charging;
        LevelList.ItemsSource = _settings.Levels;
    }

    private void OnAddButtonClick(object sender, RoutedEventArgs e) => _addedLevel = _settings.AddNew();

    private void OnLevelLoaded(object sender, RoutedEventArgs e)
    {
        var expander = (CardExpander)sender;
        if (_addedLevel is null || expander.DataContext != _addedLevel)
        {
            return;
        }

        _addedLevel = null;
        expander.IsExpanded = true;
    }

#pragma warning disable VSTHRD100 // Click-event handler must return void; exceptions reach DispatcherUnhandledException.
    private async void OnDeleteButtonClick(object sender, RoutedEventArgs e)
#pragma warning restore VSTHRD100
    {
        var level = (BatteryLevel)((FrameworkElement)sender).DataContext;
        var result = await new MessageBox
        {
            Title = Strings.Levels_DeleteDialogTitle,
            Content = string.Format(CultureInfo.CurrentCulture, Strings.Levels_DeleteDialogContent, level.DisplayName),
            PrimaryButtonText = Strings.ErrorReport_Delete,
            PrimaryButtonAppearance = ControlAppearance.Caution,
            CloseButtonText = Strings.Settings_ResetDialogCancel
        }.ShowSoftwareRenderedAsync();

        if (result == MessageBoxResult.Primary)
        {
            _settings.Levels.Remove(level);
        }
    }

#pragma warning disable VSTHRD100 // Click-event handler must return void; exceptions reach DispatcherUnhandledException.
    private async void OnResetButtonClick(object sender, RoutedEventArgs e)
#pragma warning restore VSTHRD100
    {
        var result = await new MessageBox
        {
            Title = Strings.Levels_Reset,
            Content = Strings.Levels_ResetDialogContent,
            PrimaryButtonText = Strings.Settings_ResetDialogReset,
            PrimaryButtonAppearance = ControlAppearance.Caution,
            CloseButtonText = Strings.Settings_ResetDialogCancel
        }.ShowSoftwareRenderedAsync();

        if (result == MessageBoxResult.Primary)
        {
            BatteryLevelSettings.Reset();
            ShowSettings();
        }
    }
}
