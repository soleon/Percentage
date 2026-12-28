using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using Windows.ApplicationModel;
using Microsoft.Win32;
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
    private const string FileFilter = "JSON (*.json)|*.json";

    // Null in the portable version.
    private StartupTask? _startupTask;

    public SettingsPage()
    {
        InitializeComponent();

        LanguageComboBox.ItemsSource = SupportedLanguages.All;
        UpdateShortcutWarning();

        Loaded += OnLoadedAsync;

        if (PackageExtensions.IsPackaged)
        {
            // The Store installs new versions.
            UpdateGroup.Visibility = Visibility.Collapsed;
            return;
        }

        Loaded += (_, _) =>
        {
            // Windows can raise Loaded twice.
            PortableUpdater.Changed -= ShowUpdate;
            PortableUpdater.Changed += ShowUpdate;
            LocalizationManager.Instance.PropertyChanged -= OnLanguageChanged;
            LocalizationManager.Instance.PropertyChanged += OnLanguageChanged;
            ShowUpdate();
        };
        Unloaded += (_, _) =>
        {
            PortableUpdater.Changed -= ShowUpdate;
            LocalizationManager.Instance.PropertyChanged -= OnLanguageChanged;
        };
    }

    private void ShowUpdate()
    {
        if (PortableUpdater.NewRelease is not { } release)
        {
            UpdateRow.Visibility = Visibility.Collapsed;
            return;
        }

        if (UpdateRow.Visibility != Visibility.Visible)
        {
            UpdateRow.Visibility = Visibility.Visible;
            UpdateGroup.IsExpanded = true;
        }

        UpdateButton.IsEnabled = true;
        var isDownloaded = PortableUpdater.IsDownloaded;
        UpdateButton.Content = isDownloaded ? Strings.Update_Restart : Strings.Update_OpenDownloadPage;
        UpdateText.Text = string.Format(CultureInfo.CurrentCulture,
            isDownloaded ? Strings.Update_Downloaded : Strings.Update_Available, release.Version);
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e) =>
        _ = Dispatcher.InvokeAsync(ShowUpdate);

#pragma warning disable VSTHRD100 // Click-event handler must return void; exceptions reach DispatcherUnhandledException.
    private async void OnUpdateButtonClick(object sender, RoutedEventArgs e)
#pragma warning restore VSTHRD100
    {
        // It takes a second until the new version starts.
        UpdateButton.IsEnabled = false;
        if (!PortableUpdater.IsDownloaded || !await PortableUpdater.RestartAsync())
        {
            UpdateButton.IsEnabled = true;
            ExternalProcessExtensions.OpenDownloadLocation();
        }
    }

    private async Task EnableAutoStartAsync()
    {
        AutoStartToggleSwitch.IsEnabled = false;
        UnRegisterAutoStarEventHandling();
        try
        {
            var state = _startupTask is null
                ? await Task.Run(PortableAutoStart.Current.Enable)
                : await _startupTask.RequestEnableAsync();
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
                        // Windows shows the translated name of the Store version, but not of an exe.
                        Content = _startupTask is null
                            ? Strings.Settings_AutoStartDisabledByUserDialogContent.Replace(Strings.Main_WindowTitle,
                                PortableAutoStart.EntryName, StringComparison.Ordinal)
                            : Strings.Settings_AutoStartDisabledByUserDialogContent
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

    private async Task DisableAutoStartAsync()
    {
        if (_startupTask is not null)
        {
            _startupTask.Disable();
            return;
        }

        // The next click must not overtake this one.
        AutoStartToggleSwitch.IsEnabled = false;
        try
        {
            await Task.Run(PortableAutoStart.Current.Disable);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            App.SetAppError(ex);
        }

        AutoStartToggleSwitch.IsEnabled = true;
    }

    private static bool IsAutoStartEnabled(StartupTaskState state) =>
        state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;

    private void OnAutoStartChecked(object sender, RoutedEventArgs e) => _ = EnableAutoStartAsync();

    private void OnAutoStartUnchecked(object sender, RoutedEventArgs e) => _ = DisableAutoStartAsync();

#pragma warning disable VSTHRD100, VSTHRD200 // Loaded-event handler must return void; the Async suffix follows the established convention for async event handlers.
    private async void OnLoadedAsync(object sender, RoutedEventArgs e)
#pragma warning restore VSTHRD100, VSTHRD200
    {
        Loaded -= OnLoadedAsync;

        try
        {
            _startupTask = PackageExtensions.IsPackaged ? await StartupTask.GetAsync(App.Id) : null;
            AutoStartToggleSwitch.IsChecked =
                IsAutoStartEnabled(_startupTask?.State ?? await Task.Run(PortableAutoStart.Current.GetState));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            App.SetAppError(ex);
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
        Default.MainWindowSize = Size.Empty;
        Application.Current.FindMainWindow()?.ForgetSize();
        Default.ClickOpensPowerSettings = App.DefaultClickOpensPowerSettings;
        Default.FloatingWindowShowsTime = App.DefaultFloatingWindowShowsTime;
        Default.FloatingWindowShortcut = App.DefaultFloatingWindowShortcut;
        UpdateShortcutWarning();
        Default.NotifiesWeakCharger = App.DefaultNotifiesWeakCharger;
        Default.NotifiesDisconnectedCharger = App.DefaultNotifiesDisconnectedCharger;
        Default.NotifiesSleepDrain = App.DefaultNotifiesSleepDrain;
        Default.ShutDownWithoutConfirmation = App.DefaultShutDownWithoutConfirmation;
        Default.Language = SupportedLanguages.SystemCultureName;
        Default.SendErrorReports = App.DefaultSendErrorReports;
        Default.UpdateMode = App.DefaultUpdateMode;


        // Only the Store version starts at sign-in by default.
        if (_startupTask is null)
        {
            AutoStartToggleSwitch.IsChecked = false;
        }
        else
        {
            await EnableAutoStartAsync();
        }
    }

#pragma warning disable VSTHRD100 // Click-event handler must return void; exceptions reach DispatcherUnhandledException.
    private async void OnExportButtonClick(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = Strings.Settings_Export, FileName = "Battery Percentage Icon.json", Filter = FileFilter
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            await File.WriteAllTextAsync(dialog.FileName, SettingsFile.Export(Default));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await new MessageBox { Title = Strings.Settings_Export, Content = ex.Message }.ShowSoftwareRenderedAsync();
        }
    }

    private async void OnImportButtonClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = Strings.Settings_Import, Filter = FileFilter };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            SettingsFile.Import(await File.ReadAllTextAsync(dialog.FileName), Default);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            await new MessageBox
            {
                Title = Strings.Settings_Import,
                Content = ex is JsonException ? Strings.Settings_ImportFailure : ex.Message
            }.ShowSoftwareRenderedAsync();
            return;
        }

        BatteryLevelSettings.Load();
        UpdateShortcutWarning();
    }
#pragma warning restore VSTHRD100

    private void OnShortcutKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            _ => e.Key
        };
        var modifiers = Keyboard.Modifiers;
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin))
        {
            // WPF leaves it out.
            modifiers |= ModifierKeys.Windows;
        }

        if ((modifiers & ~ModifierKeys.Shift) == 0)
        {
            // Other keys alone keep their use, such as Tab to leave the box.
            if (key is Key.Back or Key.Delete)
            {
                SetShortcut(string.Empty);
            }

            return;
        }

        if (modifiers == ModifierKeys.Alt && key == Key.F4)
        {
            return;
        }

        e.Handled = true;
        if (key is Key.LeftShift or Key.RightShift)
        {
            // WPF takes it for the key of the shortcut, unlike Ctrl, Alt and the Windows key.
            return;
        }

        try
        {
            SetShortcut(new KeyGestureConverter().ConvertToInvariantString(new KeyGesture(key, modifiers))!);
        }
        catch (NotSupportedException)
        {
            // Only Ctrl, Alt or the Windows key so far.
        }
    }

    // NotifyIconWindow listens for the change and registers the shortcut at once.
    private void SetShortcut(string shortcut)
    {
        Default.FloatingWindowShortcut = shortcut;
        UpdateShortcutWarning();
    }

    private void UpdateShortcutWarning() =>
        ShortcutTakenInfoBar.IsOpen = Application.Current.GetNotifyIconWindow().IsShortcutTaken;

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
