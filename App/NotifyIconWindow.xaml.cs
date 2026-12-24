using System.ComponentModel;
using System.Globalization;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Windows.System.Power;
using Microsoft.Win32;
using Percentage.App.Extensions;
using Percentage.App.Pages;
using Percentage.App.Resources;
using Percentage.App.Services;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using static Percentage.App.Properties.Settings;
using MessageBox = Wpf.Ui.Controls.MessageBox;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;
using NotifyIcon = Wpf.Ui.Tray.Controls.NotifyIcon;
using TextBlock = System.Windows.Controls.TextBlock;

namespace Percentage.App;

#pragma warning disable CA1001 // Owns _batteryStatusUpdateSubject; this is the app's tray-icon window with WPF Application lifetime.
public partial class NotifyIconWindow
#pragma warning restore CA1001
{
    private static readonly TimeSpan _debounceTimeSpan = TimeSpan.FromMilliseconds(500);
    private readonly Subject<bool> _batteryStatusUpdateSubject = new();
    private readonly NotificationGate _notificationGate = new();
    private readonly DispatcherTimer _reminderTimer;

    // Windows broadcasts "TaskbarCreated" when Explorer has restarted and lost every tray icon.
    // This window is hidden from the taskbar and therefore owned, and owned windows do not reliably
    // receive broadcasts, so a separate hidden window listens for it.
    private readonly HwndSource _taskbarListener =
        new(new HwndSourceParameters("Percentage taskbar listener") { WindowStyle = 0 });

    private readonly TextBlock _trayTextBlock = new();

    // Loaded can fire more than once if the window's content is re-rooted; the actual
    // Rx Subscribe below must run only once per process.
    private bool _initialised;

    public NotifyIconWindow()
    {
        SystemThemeWatcher.Watch(this);
        InitializeComponent();

        // Low/critical reminders repeat every 5 minutes while the condition holds; with no
        // periodic refresh, this one-shot timer guarantees an evaluation when the next one is due.
        _reminderTimer = new DispatcherTimer { Interval = NotificationGate.ReminderInterval };
        _reminderTimer.Tick += (_, _) =>
        {
            _reminderTimer.Stop();
            _batteryStatusUpdateSubject.OnNext(false);
        };

        // SystemEvents and PowerManager are static publishers that root their handler lambdas
        // for the process lifetime; attach them once in the constructor (not OnLoaded) so a
        // re-Loaded never stacks duplicate handlers. The actual subscriber (Subject
        // .Subscribe below) lives in OnLoaded for a different reason — see there.
        SystemEvents.PowerModeChanged += (_, _) => _batteryStatusUpdateSubject.OnNext(false);
        SystemEvents.DisplaySettingsChanged += (_, _) => _batteryStatusUpdateSubject.OnNext(false);
        SystemEvents.UserPreferenceChanged += (_, _) => _batteryStatusUpdateSubject.OnNext(false);

        // The tray icon is driven by OS power notifications instead of polling. These cover
        // everything the icon shows (percentage, charging, plugged in); the tooltip's time
        // estimate refreshes with them. RemainingDischargeTimeChanged is deliberately left out:
        // it can fire far more often than the percentage changes and each refresh re-renders
        // the HICON.
        PowerManager.RemainingChargePercentChanged += (_, _) => _batteryStatusUpdateSubject.OnNext(false);
        PowerManager.BatteryStatusChanged += (_, _) => _batteryStatusUpdateSubject.OnNext(false);
        PowerManager.PowerSupplyStatusChanged += (_, _) => _batteryStatusUpdateSubject.OnNext(false);
    }

    private static async Task ShutDownAsync()
    {
        if (!Default.ShutDownWithoutConfirmation)
        {
            var result = await new MessageBox
            {
                Title = Strings.Shutdown_DialogTitle,
                Content = Strings.Shutdown_DialogContent,
                PrimaryButtonAppearance = ControlAppearance.Caution,
                PrimaryButtonText = Strings.Shutdown_DialogYes,
                SecondaryButtonAppearance = ControlAppearance.Caution,
                SecondaryButtonText = Strings.Shutdown_DialogAlwaysYes,
                CloseButtonText = Strings.Shutdown_DialogNo
            }.ShowDialogAsync().ConfigureAwait(false);

            switch (result)
            {
                case MessageBoxResult.None:
                    return;
                case MessageBoxResult.Primary:
                    break;
                case MessageBoxResult.Secondary:
                    Default.ShutDownWithoutConfirmation = true;
                    SaveSettings();
                    break;
                default:
                    throw new InvalidEnumArgumentException($"{result} is not a supported enum value.");
            }
        }

        ExternalProcessExtensions.ShutDownDevice();
    }

    private void OnAboutMenuItemClick(object sender, RoutedEventArgs e) =>
        Application.Current.ActivateMainWindow().NavigateToPage<AboutPage>();

    private void OnAppSettingsMenuItemClick(object sender, RoutedEventArgs e) =>
        Application.Current.ActivateMainWindow().NavigateToPage<SettingsPage>();

    private void OnDetailsMenuItemClick(object sender, RoutedEventArgs e) =>
        Application.Current.ActivateMainWindow().NavigateToPage<DetailsPage>();

    private void OnExitMenuItemClick(object sender, RoutedEventArgs e) => Application.Current.Shutdown();

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        Visibility = Visibility.Collapsed;

        if (_initialised)
        {
            // Loaded fires per re-rooting; only do the one-time wiring + initial
            // update the first time.
            return;
        }
        _initialised = true;

        // The Subject.Subscribe calls deliberately live here — not in the constructor —
        // so that the very first UpdateBatteryStatus, and therefore the first
        // notifyIcon.Icon = bitmap assignment, runs against an already-Registered
        // NotifyIcon. WPF-UI's TrayManager.ModifyIcon early-returns when
        // !IsRegistered (Wpf.Ui.Tray 4.2.1, TrayManager.cs:345-353) and IsRegistered
        // is only flipped true from inside NotifyIcon.OnRender (NotifyIcon.cs:1713-1721,
        // which calls Register() the first time it paints). Loaded fires after the
        // initial render pass, so subscribing here guarantees we never push an icon
        // before Register() has captured the HICON via Hicon.FromSource. SystemEvents
        // emissions that arrive earlier are intentionally dropped (Subject<T> doesn't
        // replay) — the OS rarely fires them before the visual tree is ready, and the
        // explicit OnNext below covers the cold-start refresh.
        //
        // Each subscriber wraps in try/catch routing to SetAppError so a transient OS
        // failure (e.g. WMI / Battery.AggregateBattery glitch) does not terminate the
        // Rx chain — an unhandled OnNext exception ends the subscription, which would
        // silently disable future tray refreshes.
        _batteryStatusUpdateSubject
            .Throttle(_debounceTimeSpan)
            // Throttle continues on a pool thread, which keeps this registry read off the dispatcher.
            .Do(_ => BrushExtensions.RefreshTaskbarTheme())
            .ObserveOn(AsyncOperationManager.SynchronizationContext)
            .Subscribe(_ =>
            {
                try
                {
                    UpdateBatteryStatus();
                }
                catch (Exception ex)
                {
                    App.SetAppError(ex);
                }
            });

        Observable.FromEventPattern<PropertyChangedEventHandler, PropertyChangedEventArgs>(
                handler => Default.PropertyChanged += handler,
                handler => Default.PropertyChanged -= handler)
            .Throttle(_debounceTimeSpan)
            .ObserveOn(AsyncOperationManager.SynchronizationContext)
            .Subscribe(pattern =>
            {
                try
                {
                    OnUserSettingsPropertyChanged(pattern.EventArgs.PropertyName);
                }
                catch (Exception ex)
                {
                    App.SetAppError(ex);
                }
            });

        // WPF-UI does not add its icon back after an Explorer restart; UpdateBatteryStatus does.
        var taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        _taskbarListener.AddHook((IntPtr _, int message, IntPtr _, IntPtr _, ref bool _) =>
        {
            if (message == taskbarCreated)
            {
                _batteryStatusUpdateSubject.OnNext(false);
            }

            return IntPtr.Zero;
        });

        // Initial update.
        _batteryStatusUpdateSubject.OnNext(false);

        // Last, so that the tray icon still works if this window fails to open.
        if (!Default.HideAtStartup)
        {
            Application.Current.ActivateMainWindow().NavigateToPage<DetailsPage>();
        }
    }

    private void OnShutDownMenuItemClick(object sender, RoutedEventArgs e) => _ = ShutDownAsync();

    private void OnSleepMenuItemClick(object sender, RoutedEventArgs e) => ExternalProcessExtensions.SleepDevice();

    private void OnSystemSettingsMenuItemClick(object sender, RoutedEventArgs e) =>
        ExternalProcessExtensions.OpenPowerSettings();

    private void OnUserSettingsPropertyChanged(string? propertyName)
    {
        // Always save settings change immediately in case the app crashes, losing all changes.
        // ApplicationSettingsBase is wrapped via Synchronized() in the generated Settings class,
        // so background-thread Save() is safe; offloading keeps user.config disk I/O off the
        // dispatcher. A failing Save() (disk full, ACL, antivirus quarantine) surfaces through
        // SetAppError instead of the dispatcher's MessageBox path so a transient I/O hiccup
        // doesn't interrupt the user with a modal dialog.
        _ = Task.Run(SaveSettings);

        // The changed threshold wins and moves the others. The throttle can hide a threshold change
        // behind a later change of another setting, so the order is always checked.
        var critical = Default.BatteryCriticalNotificationValue;
        var low = Default.BatteryLowNotificationValue;
        var high = Default.BatteryHighNotificationValue;
        switch (propertyName)
        {
            case nameof(Default.BatteryHighNotificationValue):
                low = Math.Min(low, high);
                critical = Math.Min(critical, low);
                break;
            case nameof(Default.BatteryLowNotificationValue):
                critical = Math.Min(critical, low);
                high = Math.Max(high, low);
                break;
            default:
                low = Math.Max(low, critical);
                high = Math.Max(high, low);
                break;
        }

        // Assigning a setting raises PropertyChanged even when the value is the same.
        if (Default.BatteryCriticalNotificationValue != critical)
        {
            Default.BatteryCriticalNotificationValue = critical;
        }

        if (Default.BatteryLowNotificationValue != low)
        {
            Default.BatteryLowNotificationValue = low;
        }

        if (Default.BatteryHighNotificationValue != high)
        {
            Default.BatteryHighNotificationValue = high;
        }

        _batteryStatusUpdateSubject.OnNext(false);
    }

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int RegisterWindowMessage(string message);

    public void RequestBatteryStatusUpdate() => _batteryStatusUpdateSubject.OnNext(false);

    private static void SaveSettings()
    {
        try
        {
            Default.Save();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            App.SetAppError(ex);
        }
    }

    private void SetNotifyIconText(string text, Brush foreground, Brush? background)
    {
        try
        {
            _trayTextBlock.Text = text;
            _trayTextBlock.Foreground = foreground;
            _trayTextBlock.FontSize = Default.TrayIconFontSize;
            _trayTextBlock.FontWeight = Default.TrayIconFontBold ? FontWeights.Bold : FontWeights.Normal;
            _trayTextBlock.FontFamily = Default.TrayIconFontFamily.OrDefault(_trayTextBlock.FontWeight);
            _trayTextBlock.TextDecorations = Default.TrayIconFontUnderline ? TextDecorations.Underline : null;

            NotifyIcon.SetIcon(_trayTextBlock, background);
        }
        catch (Exception e)
        {
            App.SetAppError(e);
        }
    }

    private void UpdateBatteryStatus()
    {
        NotifyIcon.EnsureInTaskbar();

        var readings = SystemBatterySource.Read();
        BatteryEvaluator.Thresholds thresholds = new(
            Default.BatteryCriticalNotificationValue,
            Default.BatteryLowNotificationValue,
            Default.BatteryHighNotificationValue,
            Default.BatteryFullNotification,
            Default.BatteryHighNotification,
            Default.BatteryLowNotification,
            Default.BatteryCriticalNotification);

        var decision = BatteryEvaluator.Evaluate(readings, thresholds, CultureInfo.CurrentCulture);

        // Legacy parity: the Full case never prefixes the tooltip with the title even when the
        // toast title is set. The toast itself receives the title separately.
        NotifyIcon.TooltipText = decision.TooltipTitle is null || decision.Situation == BatterySituation.Full
            ? decision.TooltipBody
            : decision.TooltipTitle + Environment.NewLine + decision.TooltipBody;

        if (decision is { Situation: BatterySituation.Full, TrayIconText: null })
        {
            NotifyIcon.SetBatteryFullIcon();
        }
        else if (decision.TrayIconText is { } trayText)
        {
            var foreground = decision.VisualCategory switch
            {
                BatteryVisualCategory.Charging => BrushExtensions.GetBatteryChargingBrush(),
                BatteryVisualCategory.Low => BrushExtensions.GetBatteryLowBrush(),
                BatteryVisualCategory.Critical => BrushExtensions.GetBatteryCriticalBrush(),
                _ => BrushExtensions.GetBatteryNormalBrush()
            };
            var background = decision.VisualCategory switch
            {
                BatteryVisualCategory.Charging => BrushExtensions.GetBatteryChargingBackgroundBrush(),
                BatteryVisualCategory.Low => BrushExtensions.GetBatteryLowBackgroundBrush(),
                BatteryVisualCategory.Critical => BrushExtensions.GetBatteryCriticalBackgroundBrush(),
                _ => BrushExtensions.GetBatteryNormalBackgroundBrush()
            };
            SetNotifyIconText(trayText, foreground, background);
        }

        if (!_notificationGate.ShouldNotify(decision.Notification, decision.Percent, readings.LineStatus,
                thresholds.HighThresholdPercent, DateTime.UtcNow))
        {
            return;
        }

        ToastNotificationExtensions.ShowToastNotification(decision.TooltipTitle, decision.TooltipBody,
            ToType(decision.Notification));

        if (decision.Notification is BatteryNotificationCategory.Critical or BatteryNotificationCategory.Low)
        {
            // Stop first: Start() on a running DispatcherTimer does not restart its countdown.
            _reminderTimer.Stop();
            _reminderTimer.Start();
        }

        return;

        static ToastNotificationExtensions.NotificationType ToType(BatteryNotificationCategory c)
        {
            return c switch
            {
                BatteryNotificationCategory.Critical => ToastNotificationExtensions.NotificationType.Critical,
                BatteryNotificationCategory.Low => ToastNotificationExtensions.NotificationType.Low,
                BatteryNotificationCategory.High => ToastNotificationExtensions.NotificationType.High,
                BatteryNotificationCategory.Full => ToastNotificationExtensions.NotificationType.Full,
                _ => ToastNotificationExtensions.NotificationType.None
            };
        }
    }

#pragma warning disable CA1822 // XAML-wired (LeftClick="...") event handlers must be instance members.
    private void OnNotifyIconLeftClick(NotifyIcon sender, RoutedEventArgs e)
    {
        if (!Default.DoubleClickActivation)
        {
            Application.Current.ActivateMainWindow().NavigateToPage<DetailsPage>();
        }
    }

    private void OnNotifyIconLeftDoubleClick(NotifyIcon sender, RoutedEventArgs e)
    {
        if (Default.DoubleClickActivation)
        {
            Application.Current.ActivateMainWindow().NavigateToPage<DetailsPage>();
        }
    }
#pragma warning restore CA1822
}
