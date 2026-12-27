using System.ComponentModel;
using System.Globalization;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Windows.Devices.Power;
using Windows.System.Power;
using Microsoft.Win32;
using Percentage.App.Extensions;
using Percentage.App.Pages;
using Percentage.App.Resources;
using Percentage.App.Services;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using Application = System.Windows.Application;
using static Percentage.App.Properties.Settings;
using MessageBox = Wpf.Ui.Controls.MessageBox;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;
using NotifyIcon = Wpf.Ui.Tray.Controls.NotifyIcon;
using TextBlock = System.Windows.Controls.TextBlock;

namespace Percentage.App;

#pragma warning disable CA1001 // Owns two subjects; this is the app's tray-icon window with WPF Application lifetime.
public partial class NotifyIconWindow
#pragma warning restore CA1001
{
    private static readonly TimeSpan _debounceTimeSpan = TimeSpan.FromMilliseconds(500);
    private readonly Subject<bool> _batteryReportSubject = new();
    private readonly Subject<bool> _batteryStatusUpdateSubject = new();
    private readonly NotificationGate _notificationGate = new();

    // Windows broadcasts "TaskbarCreated" when Explorer has restarted and lost every tray icon.
    // This window is hidden from the taskbar and therefore owned, and owned windows do not reliably
    // receive broadcasts, so a separate hidden window listens for it.
    private readonly HwndSource _taskbarListener =
        new(new HwndSourceParameters("Percentage taskbar listener") { WindowStyle = 0 });

    private readonly TextBlock _trayTextBlock = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };

    // Loaded can fire more than once if the window's content is re-rooted; the actual
    // Rx Subscribe below must run only once per process.
    private bool _initialised;

    // Windows returns a new object on every access; hold one so that its event keeps coming.
    private Battery? _battery;

    private FloatingWindow? _floatingWindow;

    private bool? _isPlugged;

    public NotifyIconWindow()
    {
        SystemThemeWatcher.Watch(this);
        InitializeComponent();

        // SystemEvents and PowerManager are static publishers that root their handler lambdas
        // for the process lifetime; attach them once in the constructor (not OnLoaded) so a
        // re-Loaded never stacks duplicate handlers. The actual subscriber (Subject
        // .Subscribe below) lives in OnLoaded for a different reason — see there.
        SystemEvents.PowerModeChanged += (_, _) => _batteryStatusUpdateSubject.OnNext(false);
        SystemEvents.DisplaySettingsChanged += (_, _) => _batteryStatusUpdateSubject.OnNext(false);
        SystemEvents.UserPreferenceChanged += (_, _) => _batteryStatusUpdateSubject.OnNext(false);

        // The tray icon is driven by OS power notifications instead of polling. These cover
        // everything the icon shows (percentage, charging, plugged in).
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
            }.ShowSoftwareRenderedAsync().ConfigureAwait(false);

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

    private void OnExitMenuItemClick(object sender, RoutedEventArgs e)
    {
        // Windows would let it ring on without the app.
        ToastNotificationExtensions.RemoveAlarmToast();
        Application.Current.Shutdown();
    }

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
            .Subscribe(_ => TryUpdateBatteryStatus(true));

        // The charge rate and the remaining time change far more often than the icon, so battery
        // reports refresh the tooltip and the floating window without re-rendering the HICON.
        _batteryReportSubject
            .Throttle(_debounceTimeSpan)
            .ObserveOn(AsyncOperationManager.SynchronizationContext)
            .Subscribe(_ => TryUpdateBatteryStatus(false));
        try
        {
            _battery = Battery.AggregateBattery;
            _battery.ReportUpdated += (_, _) => _batteryReportSubject.OnNext(false);
        }
        catch (Exception e)
        {
            // The tray icon works without the reports.
            App.SetAppError(e);
        }

        Observable.FromEventPattern<PropertyChangedEventHandler, PropertyChangedEventArgs>(
                handler => Default.PropertyChanged += handler,
                handler => Default.PropertyChanged -= handler)
            .Throttle(_debounceTimeSpan)
            .ObserveOn(AsyncOperationManager.SynchronizationContext)
            .Subscribe(_ =>
            {
                try
                {
                    OnUserSettingsPropertyChanged();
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

    private void OnMenuOpened(object sender, RoutedEventArgs e)
    {
        var mode = PowerMode.Get();
        PowerModeMenuItem.Visibility = mode is null ? Visibility.Collapsed : Visibility.Visible;

        // As in the Windows settings: energy saver overrides the power mode.
        PowerModeMenuItem.IsEnabled = PowerManager.EnergySaverStatus != EnergySaverStatus.On;
        foreach (MenuItem item in PowerModeMenuItem.Items)
        {
            item.IsChecked = mode.Equals(item.Tag);
        }
    }

    // The clicks of the three modes bubble up to their parent.
    private void OnPowerModeMenuItemClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is MenuItem { Tag: Guid mode })
        {
            PowerMode.Set(mode);
        }
    }

    private void OnShutDownMenuItemClick(object sender, RoutedEventArgs e) => _ = ShutDownAsync();

    private void OnSleepMenuItemClick(object sender, RoutedEventArgs e) => ExternalProcessExtensions.SleepDevice();

    private void OnSystemSettingsMenuItemClick(object sender, RoutedEventArgs e) =>
        ExternalProcessExtensions.OpenPowerSettings();

    private void OnUserSettingsPropertyChanged()
    {
        // Always save settings change immediately in case the app crashes, losing all changes.
        // ApplicationSettingsBase is wrapped via Synchronized() in the generated Settings class,
        // so background-thread Save() is safe; offloading keeps user.config disk I/O off the
        // dispatcher. A failing Save() (disk full, ACL, antivirus quarantine) surfaces through
        // SetAppError instead of the dispatcher's MessageBox path so a transient I/O hiccup
        // doesn't interrupt the user with a modal dialog.
        _ = Task.Run(SaveSettings);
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

    private void TryUpdateBatteryStatus(bool rendersIcon)
    {
        try
        {
            UpdateBatteryStatus(rendersIcon);
        }
        catch (Exception ex)
        {
            App.SetAppError(ex);
        }
    }

    private void UpdateBatteryStatus(bool rendersIcon)
    {
        var readings = SystemBatterySource.Read();
        var settings = BatteryLevelSettings.Current;
        var decision = BatteryEvaluator.Evaluate(readings, settings.Levels, CultureInfo.CurrentCulture);

        NotifyIcon.TooltipText = BatteryEvaluator.GetTooltip(readings, decision);

        try
        {
            var look = TrayLook.Resolve(settings, decision.Level, decision.IsCharging);
            var isTrayIconShown = Default.BatteryDisplay != BatteryDisplay.FloatingWindow;
            try
            {
                UpdateFloatingWindow(look, decision);
            }
            catch (Exception e)
            {
                // The tray icon shows the battery level instead.
                App.SetAppError(e);
                isTrayIconShown = rendersIcon = true;
            }

            if (!isTrayIconShown)
            {
                NotifyIcon.RemoveFromTaskbar();
            }
            else if (rendersIcon)
            {
                look.ApplyTo(_trayTextBlock, decision.TrayIconText);
                NotifyIcon.SetIcon(_trayTextBlock, look.Background);

                // After the new picture, because .NET destroys the one that WPF-UI starts with.
                NotifyIcon.EnsureInTaskbar();
            }
        }
        catch (Exception e)
        {
            // Without the icon, the notification matters even more.
            App.SetAppError(e);
        }

        if (!rendersIcon)
        {
            // A report can arrive while the user drags a level, which must not set off its alarm.
            return;
        }

        var isPlugged = readings.LineStatus == PowerLineStatus.Online;
        if (_isPlugged != isPlugged)
        {
            // Plugging in or unplugging is what an alarm asks for.
            _isPlugged = isPlugged;
            ToastNotificationExtensions.RemoveAlarmToast();
        }

        if (_notificationGate.ShouldNotify(decision, isPlugged, settings.Levels))
        {
            ToastNotificationExtensions.ShowToastNotification(decision.Level!, decision.TooltipTitle,
                decision.TooltipBody);
        }
    }

    private void UpdateFloatingWindow(TrayLook look, BatteryDecision decision)
    {
        if (Default.BatteryDisplay == BatteryDisplay.TrayIcon)
        {
            _floatingWindow?.Close();
            _floatingWindow = null;
            return;
        }

        _floatingWindow ??= new FloatingWindow { ContextMenu = NotifyIcon.Menu };
        _floatingWindow.Update(look, decision, NotifyIcon.TooltipText);
    }

#pragma warning disable CA1822 // XAML-wired (LeftClick="...") event handlers must be instance members.
    private void OnNotifyIconLeftClick(NotifyIcon sender, RoutedEventArgs e)
    {
        if (!Default.DoubleClickActivation)
        {
            Application.Current.HandleBatteryClick();
        }
    }

    private void OnNotifyIconLeftDoubleClick(NotifyIcon sender, RoutedEventArgs e)
    {
        if (Default.DoubleClickActivation)
        {
            Application.Current.HandleBatteryClick();
        }
    }
#pragma warning restore CA1822
}
