using System.Windows;
using Windows.ApplicationModel;
using Percentage.App.Extensions;
using Percentage.App.Localization;
using Percentage.App.Resources;
using Percentage.App.Services;
using Wpf.Ui.Controls;
using MessageBox = Wpf.Ui.Controls.MessageBox;
using static Percentage.App.Properties.Settings;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace Percentage.App.Pages;

public partial class SettingsPage
{
    private StartupTask? _startupTask;

    public SettingsPage()
    {
        InitializeComponent();

        LanguageComboBox.ItemsSource = SupportedLanguages.All;

        Loaded += OnLoadedAsync;
    }

    private async Task EnableAutoStartAsync()
    {
        if (_startupTask is null)
        {
            return;
        }

        AutoStartToggleSwitch.IsEnabled = false;
        UnRegisterAutoStarEventHandling();
        try
        {
            var state = await _startupTask.RequestEnableAsync();
            AutoStartToggleSwitch.IsChecked = IsAutoStartEnabled(state);
            switch (state)
            {
                case StartupTaskState.Disabled:
                    await new MessageBox
                    {
                        Title = Strings.Settings_AutoStartDisabledDialogTitle,
                        Content = Strings.Settings_AutoStartDisabledDialogContent
                    }.ShowSoftwareRenderedAsync();
                    break;
                case StartupTaskState.DisabledByUser:
                    await new MessageBox
                    {
                        Title = Strings.Settings_AutoStartDisabledByUserDialogTitle,
                        Content = Strings.Settings_AutoStartDisabledByUserDialogContent
                    }.ShowSoftwareRenderedAsync();
                    break;
                case StartupTaskState.DisabledByPolicy:
                    await new MessageBox
                    {
                        Title = Strings.Settings_AutoStartDisabledByPolicyDialogTitle,
                        Content = Strings.Settings_AutoStartDisabledByPolicyDialogContent
                    }.ShowSoftwareRenderedAsync();
                    break;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AutoStartToggleSwitch.IsChecked = false;
            App.SetAppError(ex);
        }

        RegisterAutoStartEventHandling();
        AutoStartToggleSwitch.IsEnabled = true;
    }

    private static bool IsAutoStartEnabled(StartupTaskState state) =>
        state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;

    private void OnAutoStartChecked(object sender, RoutedEventArgs e) => _ = EnableAutoStartAsync();

    private void OnAutoStartUnchecked(object sender, RoutedEventArgs e) => _startupTask?.Disable();

#pragma warning disable VSTHRD100, VSTHRD200 // Loaded-event handler must return void; the Async suffix follows the established convention for async event handlers.
    private async void OnLoadedAsync(object sender, RoutedEventArgs e)
#pragma warning restore VSTHRD100, VSTHRD200
    {
        Loaded -= OnLoadedAsync;

        try
        {
            _startupTask = await StartupTask.GetAsync(App.Id);
            AutoStartToggleSwitch.IsChecked = IsAutoStartEnabled(_startupTask.State);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AutoStartDisabledInfoBar.IsOpen = true;

            // The portable build never has a startup task, so only a packaged failure is an error.
            if (PackageExtensions.IsPackaged)
            {
                App.SetAppError(ex);
            }

            return;
        }

        RegisterAutoStartEventHandling();
        AutoStartToggleSwitch.IsEnabled = true;
    }

#pragma warning disable VSTHRD100 // Click-event handler must return void; exceptions are funnelled through App.SetAppError via the await-chain.
    private async void OnResetButtonClick(object sender, RoutedEventArgs e)
#pragma warning restore VSTHRD100
    {
        var result = await new MessageBox
        {
            Title = Strings.Settings_ResetDialogTitle,
            Content = Strings.Settings_ResetDialogContent,
            IsPrimaryButtonEnabled = true,
            PrimaryButtonText = Strings.Settings_ResetDialogReset,
            PrimaryButtonAppearance = ControlAppearance.Caution,
            CloseButtonText = Strings.Settings_ResetDialogCancel
        }.ShowSoftwareRenderedAsync();

        if (result != MessageBoxResult.Primary)
        {
            return;
        }

        BatteryLevelSettings.Reset();
        Default.HideAtStartup = App.DefaultHideAtStartup;
        Default.DoubleClickActivation = App.DefaultDoubleClickActivation;
        Default.ShowFullAsNumber = App.DefaultShowFullAsNumber;
        Default.ShowPercentSign = App.DefaultShowPercentSign;
        Default.ShowTrayIconHint = App.DefaultShowTrayIconHint;
        Default.BatteryDisplay = App.DefaultBatteryDisplay;
        Default.FloatingWindowBounds = Rect.Empty;
        Default.ClickOpensPowerSettings = App.DefaultClickOpensPowerSettings;
        Default.FloatingWindowShowsTime = App.DefaultFloatingWindowShowsTime;
        Default.ShutDownWithoutConfirmation = App.DefaultShutDownWithoutConfirmation;
        Default.Language = SupportedLanguages.SystemCultureName;
        Default.SendErrorReports = App.DefaultSendErrorReports;

        await EnableAutoStartAsync();
    }

    private void OnSystemPowerSettingsClick(object sender, RoutedEventArgs e) =>
        ExternalProcessExtensions.OpenPowerSettings();

    private void RegisterAutoStartEventHandling()
    {
        AutoStartToggleSwitch.Checked += OnAutoStartChecked;
        AutoStartToggleSwitch.Unchecked += OnAutoStartUnchecked;
    }

    private void UnRegisterAutoStarEventHandling()
    {
        AutoStartToggleSwitch.Checked -= OnAutoStartChecked;
        AutoStartToggleSwitch.Unchecked -= OnAutoStartUnchecked;
    }
}
