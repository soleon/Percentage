using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Windows.Devices.Power;
using Windows.System.Power;
using Percentage.App.Extensions;
using Percentage.App.Localization;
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
    private const int ShortcutId = 1;
    private static readonly TimeSpan _debounceTimeSpan = TimeSpan.FromMilliseconds(500);

    // A bit longer than the minute that the trackers wait.
    private static readonly TimeSpan _quietTimeSpan = TimeSpan.FromSeconds(65);
    private readonly Subject<bool> _batteryReportSubject = new();
    private readonly Subject<bool> _batteryStatusUpdateSubject = new();
    private readonly ChargerMonitor _chargerMonitor = new();
    private readonly LevelPowerMode _levelPowerMode = new(PowerMode.Get, PowerMode.Set);
    private readonly NotificationGate _notificationGate = new();
    private readonly SleepTracker _sleep = new();
    private readonly TimeLevelTracker _timeLevels = new();

    // Windows broadcasts "TaskbarCreated" when Explorer has restarted and lost every tray icon.
    // This window is hidden from the taskbar and therefore owned, and owned windows do not reliably
    // receive broadcasts, so a separate hidden window listens for it. It also owns the tray window and the floating
    // window: when a program asks every window to close, WPF's own hidden owner does, and takes them with it.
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

    // Not PlacementTarget: WPF remembers the floating window until its menu has faded out.
    private bool _isFloatingWindowMenu;

    private DateTime _awakeTime;
    private long _lastUpdate = Stopwatch.GetTimestamp();

    // What the shortcut goes back to.
    // shortcut: forgotten when the app ends, so someone without a tray icon who hides the window and then restarts
    // gets both back. Save it if users notice.
    private BatteryDisplay _displayWithFloatingWindow = BatteryDisplay.Both;

    private DateOnly _healthDate;
    private bool? _isPlugged;

    public NotifyIconWindow()
    {
        SystemThemeWatcher.Watch(this);
        InitializeComponent();
        new WindowInteropHelper(this).Owner = _taskbarListener.Handle;
        ComponentDispatcher.ThreadFilterMessage += OnThreadMessage;
        NotifyIcon.Blinked += isBlank => _floatingWindow?.ShowText(!isBlank);

        // PowerManager is a static publisher that roots its handler lambdas for the process lifetime;
        // attach them once in the constructor (not OnLoaded) so a re-Loaded never stacks duplicate
        // handlers. The actual subscriber (Subject.Subscribe below) lives in OnLoaded for a different
        // reason — see there.
        //
        // The tray icon is driven by OS power notifications instead of polling. These cover
        // everything the icon shows (percentage, charging, plugged in).
        PowerManager.RemainingChargePercentChanged += (_, _) => _batteryStatusUpdateSubject.OnNext(false);
        PowerManager.BatteryStatusChanged += (_, _) => _batteryStatusUpdateSubject.OnNext(false);
        PowerManager.PowerSupplyStatusChanged += (_, _) => _batteryStatusUpdateSubject.OnNext(false);

        // A level cannot change the power mode before energy saver ends.
        PowerManager.EnergySaverStatusChanged += (_, _) => _batteryStatusUpdateSubject.OnNext(false);
    }

    /// <summary>
    ///     Whether the tray icon exists, also while it is hidden. False when the start failed before that. Stored, so
    ///     that the answer does not need the tray icon library, which may be what failed.
    /// </summary>
    internal bool HasTrayIcon { get; private set; }

    /// <summary>Whether the keyboard shortcut does not work, because Windows or another app uses it.</summary>
    internal bool IsShortcutTaken { get; private set; }

    /// <summary>What the battery lost in the last sleep, or null when not known.</summary>
    internal SleepUse? LastSleep => _sleep.Last;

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
        TrySetLevelPowerMode(null);
        Application.Current.Shutdown();
    }

    // Another program can ask every window to close, also a hidden one. Without this window, the app would keep running
    // without its tray icon. Application.Shutdown and the end of the Windows session ignore this answer.
    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true;
        base.OnClosing(e);
    }

    // The same for the hidden windows of WPF. Without them, it can stop drawing for good.
    // shortcut: this misses a program that sends the message instead of posting it. The tray icon and the end of the
    // app still work then, but WPF can stop drawing and misses a switch to or from a contrast theme until the next
    // start. Subclass the windows if users notice.
    private static void OnThreadMessage(ref MSG message, ref bool handled)
    {
        const int close = 0x10;
        if (message.message == close && message.hwnd != IntPtr.Zero &&
            HwndSource.FromHwnd(message.hwnd)?.RootVisual is not Window)
        {
            handled = true;
        }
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

        // Loaded comes even when drawing, which registers the icon, has failed.
        HasTrayIcon = NotifyIcon.IsRegistered;

        // The Subject.Subscribe calls deliberately live here — not in the constructor —
        // so that the very first UpdateBatteryStatus, and therefore the first
        // notifyIcon.Icon = bitmap assignment, runs against an already-Registered
        // NotifyIcon. WPF-UI's TrayManager.ModifyIcon early-returns when
        // !IsRegistered (Wpf.Ui.Tray 4.2.1, TrayManager.cs:345-353) and IsRegistered
        // is only flipped true from inside NotifyIcon.OnRender (NotifyIcon.cs:1713-1721,
        // which calls Register() the first time it paints). Loaded fires after the
        // initial render pass, so subscribing here guarantees we never push an icon
        // before Register() has captured the HICON via Hicon.FromSource. PowerManager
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
        // One more update after a quiet minute ends the wait of the charger and time trackers.
        _batteryReportSubject
            .Merge(_batteryReportSubject.Merge(_batteryStatusUpdateSubject).Throttle(_quietTimeSpan))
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
        _taskbarListener.AddHook((IntPtr _, int message, IntPtr wParam, IntPtr _, ref bool handled) =>
        {
            // SystemEvents and WPF have own hidden windows for most of these messages, but another program can close
            // those, see OnThreadMessage.
            const int close = 0x10;
            const int queryEndSession = 0x11;
            const int settingChange = 0x1A;
            const int displayChange = 0x7E;
            const int powerBroadcast = 0x218;
            const int hotKey = 0x312;
            const int themeChanged = 0x31A;
            if (message == close)
            {
                handled = true;
            }
            else if (message == queryEndSession)
            {
                Application.Current?.Shutdown();
            }
            else if (message == hotKey)
            {
                ToggleFloatingWindow();
            }
            else if (message is settingChange or displayChange or powerBroadcast or themeChanged ||
                     message == taskbarCreated)
            {
                if (message == powerBroadcast)
                {
                    OnPowerBroadcast(wParam);
                }

                _batteryStatusUpdateSubject.OnNext(false);
            }

            return IntPtr.Zero;
        });

        // PCs with modern standby only tell the windows that ask.
        _ = RegisterSuspendResumeNotification(_taskbarListener.Handle, 0);

        // Initial update.
        _batteryStatusUpdateSubject.OnNext(false);

        RegisterShortcut();
        Default.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Default.FloatingWindowShortcut))
            {
                RegisterShortcut();
            }
        };

        PortableUpdater.Start();
        StoreUpdater.Start();
        if (!PackageExtensions.IsPackaged)
        {
            _ = Task.Run(PortableAutoStart.Current.UpdatePath);
        }

        // Last, so that the tray icon still works if this window fails to open.
        if (!Default.HideAtStartup && !PortableUpdater.IsSilentStart)
        {
            Application.Current.ActivateMainWindow().NavigateToPage<DetailsPage>();
        }
    }

    private void OnPowerBroadcast(IntPtr powerEvent)
    {
        const int suspend = 4;
        const int resumeByUser = 7;
        if (powerEvent == suspend)
        {
            _sleep.Suspend(Stopwatch.GetElapsedTime(0));
        }
        else if (powerEvent == resumeByUser)
        {
            _sleep.Resume(Stopwatch.GetElapsedTime(0));
        }
    }

    private void OnMenuOpened(object sender, RoutedEventArgs e)
    {
        var mode = PowerMode.Get(PowerMode.IsOnBattery);
        PowerModeMenuItem.Visibility = mode is null ? Visibility.Collapsed : Visibility.Visible;

        // As in the Windows settings: energy saver overrides the power mode.
        PowerModeMenuItem.IsEnabled = PowerManager.EnergySaverStatus != EnergySaverStatus.On;
        foreach (MenuItem item in PowerModeMenuItem.Items)
        {
            item.IsChecked = mode.Equals(item.Tag);
        }

        MoveMenuItem.Visibility = SizeMenuItem.Visibility =
            _isFloatingWindowMenu ? Visibility.Visible : Visibility.Collapsed;
        _isFloatingWindowMenu = false;
    }

    private void OnMoveMenuItemClick(object sender, RoutedEventArgs e) => _floatingWindow?.MoveToCorner(GetTag(e));

    private void OnSizeMenuItemClick(object sender, RoutedEventArgs e) => _floatingWindow?.SetHeight(GetTag(e));

    private static int GetTag(RoutedEventArgs e) =>
        int.Parse((string)((MenuItem)e.OriginalSource).Tag, CultureInfo.InvariantCulture);

    // The clicks of the three modes bubble up to their parent.
    private void OnPowerModeMenuItemClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is MenuItem { Tag: Guid mode })
        {
            PowerMode.Set(PowerMode.IsOnBattery, mode);
        }
    }

    private void RegisterShortcut()
    {
        const int noRepeat = 0x4000;
        _ = UnregisterHotKey(_taskbarListener.Handle, ShortcutId);
        KeyGesture? shortcut = null;
        try
        {
            shortcut = new KeyGestureConverter().ConvertFromInvariantString(Default.FloatingWindowShortcut) as KeyGesture;
        }
        catch (Exception e) when (e is NotSupportedException or ArgumentException or OverflowException)
        {
            // From a damaged settings file. The Settings page shows it, so the user can choose another one.
        }

        IsShortcutTaken = shortcut is { Key: not Key.None } && !RegisterHotKey(_taskbarListener.Handle, ShortcutId,
            (int)shortcut.Modifiers | noRepeat, KeyInterop.VirtualKeyFromKey(shortcut.Key));
    }

    private void ToggleFloatingWindow()
    {
        if (Default.BatteryDisplay == BatteryDisplay.TrayIcon)
        {
            Default.BatteryDisplay = _displayWithFloatingWindow;
        }
        else
        {
            _displayWithFloatingWindow = Default.BatteryDisplay;
            Default.BatteryDisplay = BatteryDisplay.TrayIcon;
        }

        // The changed setting does this too, but only after a second.
        TryUpdateBatteryStatus(true);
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

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(IntPtr window, int id, int modifiers, int virtualKey);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(IntPtr window, int id);

    [LibraryImport("user32.dll")]
    private static partial IntPtr RegisterSuspendResumeNotification(IntPtr recipient, int flags);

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
        var decision = BatteryEvaluator.Evaluate(readings, settings.Levels, CultureInfo.CurrentCulture)
            .WithEndTime(DateTime.Now, LocalizationManager.RegionalCulture);
        var isPlugged = readings.LineStatus == PowerLineStatus.Online;

        // The trackers wait for a steady minute, without the time that the PC sleeps. While they wait, the next
        // update comes after the quiet time at the latest.
        var sinceLastUpdate = Stopwatch.GetElapsedTime(_lastUpdate);
        _lastUpdate = Stopwatch.GetTimestamp();
        if (sinceLastUpdate < _quietTimeSpan + TimeSpan.FromSeconds(10))
        {
            _awakeTime += sinceLastUpdate;
        }

        var previousTimeLevels = _timeLevels.Levels;
        var newTimeLevel = _timeLevels.Update(decision.RemainingTime, isPlugged || decision.IsCharging,
            settings.Levels, _awakeTime);
        if (!rendersIcon && !previousTimeLevels.SequenceEqual(_timeLevels.Levels))
        {
            // The level can change the look of the icon.
            _batteryStatusUpdateSubject.OnNext(false);
        }

        NotifyIcon.TooltipText = BatteryEvaluator.GetTooltip(readings, decision);

        try
        {
            BatteryLevel?[] currentLevels = [.. _timeLevels.Levels, decision.Level];
            var look = TrayLook.Resolve(settings, decision.IsCharging, currentLevels);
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

            // Also without the tray icon, because the floating window follows it.
            NotifyIcon.Blinks = currentLevels.Any(level => level?.Blinks == true);
        }
        catch (Exception e)
        {
            // Without the icon, the notification matters even more.
            App.SetAppError(e);
        }

        ShowChargerChange(_chargerMonitor.Update(PowerManager.PowerSupplyStatus, readings.ChargeRateInMilliwatts,
            Default.NotifiesWeakCharger, _awakeTime), decision);
        if (newTimeLevel is not null)
        {
            ToastNotificationExtensions.ShowToastNotification(newTimeLevel, decision.TooltipTitle,
                decision.TooltipBody);
        }

        if (_sleep.Update(decision.Percent, isPlugged || decision.IsCharging,
                Stopwatch.GetElapsedTime(0)) is { Percent: >= 5 } sleepUse && Default.NotifiesSleepDrain)
        {
            ToastNotificationExtensions.ShowSleepToast(sleepUse);
        }

        UpdateHealthHistory(readings);
        if (!rendersIcon)
        {
            // A report can arrive while the user drags a level, which must not set off its alarm.
            return;
        }

        if (decision.Percent >= 0)
        {
            TrySetLevelPowerMode(_timeLevels.Levels.FirstOrDefault(level => level.PowerMode is not null)?.PowerMode ??
                                 BatteryEvaluator.FindPowerMode(settings.Levels, decision, isPlugged));
        }

        if (_isPlugged is null && PortableUpdater.IsSilentStart)
        {
            // The older version has already shown the notification of this level, and its alarm may still ring.
            // shortcut: not for a level with a time and a weak charger, whose notifications come once more.
            _isPlugged = isPlugged;
            _ = _notificationGate.ShouldNotify(decision, isPlugged, settings.Levels);
            return;
        }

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

    private void UpdateHealthHistory(BatteryReadings readings)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (today == _healthDate || readings.Health is null)
        {
            return;
        }

        _healthDate = today;
        var history = BatteryHealthHistory.Add(Default.BatteryHealthHistory, readings, today);
        if (history != Default.BatteryHealthHistory)
        {
            Default.BatteryHealthHistory = history;
        }
    }

    private static void ShowChargerChange(ChargerChange change, BatteryDecision decision)
    {
        if (change is ChargerChange.Connected or ChargerChange.Disconnected)
        {
            ToastNotificationExtensions.RemoveChargerToast();
        }

        if (change == ChargerChange.TooWeak)
        {
            ToastNotificationExtensions.ShowChargerToast(
                ToastNotificationExtensions.Action.DisableWeakChargerNotification, Strings.Settings_WeakCharger,
                Strings.Toast_WeakChargerBody, decision.TooltipTitle ?? decision.TooltipBody);
        }
        else if (change == ChargerChange.Disconnected && Default.NotifiesDisconnectedCharger)
        {
            ToastNotificationExtensions.ShowChargerToast(
                ToastNotificationExtensions.Action.DisableDisconnectedChargerNotification,
                Strings.Settings_DisconnectedCharger, decision.TooltipTitle, decision.TooltipBody);
        }
    }

    // Its own error handling, because the notifications after it matter more.
    private void TrySetLevelPowerMode(Guid? mode)
    {
        // Windows does not change the power mode while energy saver is on.
        if (PowerManager.EnergySaverStatus == EnergySaverStatus.On)
        {
            return;
        }

        try
        {
            var change = _levelPowerMode.Update(mode, PowerMode.IsOnBattery, Default.PowerModeChange);
            if (change != Default.PowerModeChange)
            {
                // The same value again would count as a change, and every change of a setting leads back here.
                Default.PowerModeChange = change;
            }
        }
        catch (Exception e)
        {
            App.SetAppError(e);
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

        if (_floatingWindow is null)
        {
            _floatingWindow = new FloatingWindow { ContextMenu = NotifyIcon.Menu };
            new WindowInteropHelper(_floatingWindow).Owner = _taskbarListener.Handle;
            _floatingWindow.ContextMenuOpening += (_, _) => _isFloatingWindowMenu = true;
        }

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
