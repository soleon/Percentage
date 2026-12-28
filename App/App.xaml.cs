using System.ComponentModel;
using System.Configuration;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Toolkit.Uwp.Notifications;
using Percentage.App.Extensions;
using Percentage.App.Localization;
using Percentage.App.Pages;
using Percentage.App.Resources;
using Percentage.App.Services;
using Wpf.Ui.Markup;
using static Percentage.App.Properties.Settings;

[assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.SourceAssembly)]

namespace Percentage.App;

#pragma warning disable CA1001 // _appMutex disposal is handled by OnExit; the WPF Application owns its own lifecycle.
public partial class App
#pragma warning restore CA1001
{
    internal const string DefaultBatteryChargingColour = "#FF10893E";
    internal const string DefaultBatteryCriticalColour = "#FFE81123";
    internal const string DefaultBatteryLowColour = "#FFCA5010";
    internal const bool DefaultClickOpensPowerSettings = false;
    internal const bool DefaultDoubleClickActivation = false;
    internal const bool DefaultFloatingWindowShowsTime = false;
    internal const string DefaultFloatingWindowShortcut = "";
    internal const bool DefaultHideAtStartup = false;
    internal const bool DefaultNotifiesDisconnectedCharger = false;
    internal const bool DefaultNotifiesSleepDrain = false;
    internal const bool DefaultNotifiesWeakCharger = false;
    internal const bool DefaultSendErrorReports = false;
    internal const BatteryDisplay DefaultBatteryDisplay = BatteryDisplay.TrayIcon;
    internal const bool DefaultShowFullAsNumber = false;
    internal const bool DefaultShowPercentSign = false;
    internal const bool DefaultShowTrayIconHint = true;
    internal const bool DefaultShutDownWithoutConfirmation = false;
    internal const string DefaultTrayIconFontFamily = "Microsoft Sans Serif";
    internal const int DefaultTrayIconFontSize = 15;
    internal const UpdateMode DefaultUpdateMode = UpdateMode.Notify;
    internal const string Id = "f05f920a-c997-4817-84bd-c54d87e40625";

    private readonly Mutex _appMutex;
    private readonly bool _ownsMutex;

    public App()
    {
        if (PortableUpdater.IsProbe)
        {
            // An older version checks whether this one can start. Before the mutex, which the older one holds. An error
            // here ends the process with another code, so the older one stays.
            InitializeComponent();
            Environment.Exit(0);
        }

        // Set ShutdownMode before any branch that may call Shutdown(): the second-instance
        // path below short-circuits the rest of the constructor, so doing this later would
        // leave the second instance with the framework default and rely on a window opening.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _appMutex = new Mutex(true, Id, out _ownsMutex);
        if (!_ownsMutex && PortableUpdater.IsUpdated)
        {
            _ownsMutex = WaitForOlderVersion();
        }

        if (!_ownsMutex)
        {
            Shutdown(1);
            return;
        }

        // Must run before any Settings access (incl. InitializeComponent and MigrateUserSettings).
        TryMigratePreviousUserConfig();

        DispatcherUnhandledException += (_, e) =>
        {
            var handling = HandleExceptionAsync(e.Exception);
            e.Handled = true;

            // After the user has read the message, and after everything that still waits to start.
            _ = handling.ContinueWith(
                _ => Dispatcher.InvokeAsync(EndWithoutTrayIcon, DispatcherPriority.ApplicationIdle),
                TaskScheduler.Default);
        };

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            // The process ends after this handler, so wait until the report is sent or the user gives up.
#pragma warning disable VSTHRD002 // SendErrorReportAsync does not need this thread.
            HandleExceptionAsync(e.ExceptionObject).Wait();
#pragma warning restore VSTHRD002
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            // Raised on the finalizer thread: waiting for the dialog there would stop all finalizers.
            _ = Dispatcher.InvokeAsync(() => HandleExceptionAsync(e.Exception));
            e.SetObserved();
        };

        InitializeComponent();

        // WPF needs this file when the app ends, and on a PC without touch only then. An update of .NET deletes the
        // older version while the portable app runs, and then an error would stop Windows from shutting down.
        _ = Assembly.Load("System.Diagnostics.Tracing");

        // User settings migration for backward compatibility.
        try
        {
            MigrateUserSettings();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // For example, antivirus holds user.config. The values stay in memory and are saved
            // with the next change, so the app can still run.
            SetAppError(ex);
        }

        // Also after a failed migration, because the tray icon needs the levels.
        try
        {
            if (BatteryLevelSettings.Load())
            {
                Default.Save();
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            SetAppError(ex);
        }

        // Only now, because this reads the settings.
        ErrorReporter.Start();

        // Apply the user's chosen language (or the Windows display language) before the first
        // window loads, so every binding resolves against the right culture from the start.
        LocalizationManager.Instance.ApplyFromSettings();

        if (PortableUpdater.StartDownloadedVersion())
        {
            Shutdown();
            return;
        }

        // Subscribe to toast notification activations.
        ToastNotificationManagerCompat.OnActivated += OnToastNotificationActivated;
    }

    // The version that started this one still saves its settings and closes.
    private bool WaitForOlderVersion()
    {
        try
        {
            return _appMutex.WaitOne(TimeSpan.FromSeconds(30));
        }
        catch (AbandonedMutexException)
        {
            // It closed without releasing the mutex, which now belongs to this one.
            return true;
        }
    }

    // When the start fails, for example because antivirus blocks a file of .NET, nobody can see the app. If it kept
    // running, every new start would find it and end at once.
    private void EndWithoutTrayIcon()
    {
        if (!Windows.OfType<NotifyIconWindow>().Any(window => window.HasTrayIcon))
        {
            Shutdown(1);
        }
    }

    private static Task HandleExceptionAsync(object exception)
    {
        // AppDomain.UnhandledException and TaskScheduler.UnobservedTaskException can fire on
        // arbitrary threads; MessageBox.Show on a non-UI thread is fragile and can re-enter the
        // dispatcher's unhandled-exception handler. Marshal to the dispatcher when one is alive,
        // and fall through to a direct call only when the dispatcher has shut down.
        var dispatcher = Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.HasShutdownStarted && !dispatcher.CheckAccess())
        {
            return dispatcher.Invoke(() => HandleExceptionAsync(exception));
        }

        var version = VersionExtensions.GetAppVersion();

        if (exception is OutOfMemoryException ||
            (exception as AggregateException)?.GetBaseException() is OutOfMemoryException)
        {
            MessageBox.Show(
                string.Format(CultureInfo.CurrentCulture, Strings.App_OutOfMemoryBody, version),
                Strings.App_OutOfMemoryTitle,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        else
        {
            // Saved first, because the user can end the process while the dialog is open.
            var pending = ErrorReporter.Store.Add(ErrorReporter.CreateReport(exception));
            if (ErrorReporter.IsAutomatic)
            {
                var sending = ErrorReporter.SendAsync([pending]);
                MessageBox.Show(
                    string.Format(CultureInfo.CurrentCulture, Strings.App_ErrorReportAutomaticBody, version,
                        pending.Report),
                    Strings.App_GeneralErrorTitle,
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                // A report that takes longer is sent after the next start.
                return Task.WhenAny(sending, Task.Delay(TimeSpan.FromSeconds(5)));
            }

            // "No" is the default, so that a key press meant for another window cannot send the report.
            if (MessageBox.Show(
                    string.Format(CultureInfo.CurrentCulture, Strings.App_ErrorReportBody, version, pending.Report),
                    Strings.App_GeneralErrorTitle,
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Error,
                    MessageBoxResult.No) == MessageBoxResult.Yes)
            {
                return SendErrorReportAsync(pending);
            }
        }

        return Task.CompletedTask;
    }

    private static async Task SendErrorReportAsync(PendingErrorReport pending)
    {
        while (!await ErrorReporter.SendAsync([pending]).ConfigureAwait(false) &&
               MessageBox.Show(
                   Strings.ErrorReport_SendFailure,
                   Strings.App_GeneralErrorTitle,
                   MessageBoxButton.RetryCancel,
                   MessageBoxImage.Error) == MessageBoxResult.Retry)
        {
        }
    }

    internal static void SetAppError(Exception e) => ErrorReporter.ReportInBackground(e);

    // MSIX Store updates (and EXE relocation) put the new user.config in a sibling
    // hash folder; Settings.Default.Upgrade() can't see across hash folders, so copy
    // the most recent user.config forward before Settings first loads.
    private static void TryMigratePreviousUserConfig()
    {
        try
        {
            string currentPath;
            try
            {
                currentPath = GetUserConfigPath();
            }
            catch (ConfigurationErrorsException ex) when (Path.GetFileName(ex.Filename) == "user.config" &&
                                                          ex.InnerException is not (IOException
                                                              or UnauthorizedAccessException))
            {
                // A damaged file (for example after power loss) fails every settings read, so the
                // app would never start again. Move it aside and continue with an older copy or
                // the defaults; the error report shows the cause.
                SetAppError(ex);
                currentPath = ex.Filename!;
                File.Move(currentPath, currentPath + ".bad", true);
            }

            if (!File.Exists(currentPath))
            {
                CopyPreviousUserConfig(currentPath);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Best-effort: on failure the app falls back to defaults, but surface the cause so
            // the user can report a disk-full / ACL / antivirus issue.
            SetAppError(ex);
        }
    }

    // Throws ConfigurationErrorsException when the file exists but cannot be read or parsed.
    private static string GetUserConfigPath() => ReadWhenFree(() => ConfigurationManager
        .OpenExeConfiguration(ConfigurationUserLevel.PerUserRoamingAndLocal)
        .FilePath);

    // Another program, such as a backup tool, may hold a settings file for a moment. The app cannot
    // start without its settings, so wait up to 2 seconds.
    private static T ReadWhenFree<T>(Func<T> read)
    {
        for (var attempt = 1;; attempt++)
        {
            try
            {
                return read();
            }
            catch (Exception ex) when ((ex is IOException || ex.InnerException is IOException) && attempt < 20)
            {
                Thread.Sleep(100);
            }
        }
    }

    private static void CopyPreviousUserConfig(string currentPath)
    {
        var versionDir = Path.GetDirectoryName(currentPath);
        var hashDir = Path.GetDirectoryName(versionDir);
        var companyDir = Path.GetDirectoryName(hashDir);
        if (versionDir is null || hashDir is null || companyDir is null || !Directory.Exists(companyDir))
        {
            return;
        }

        // Hash folders look like "Percentage.App_Url_<hash>" or "Percentage.App_Path_<hash>".
        // Match by assembly-name prefix, ignoring an evidence type.
        var prefix = Path.GetFileName(hashDir).Split('_').FirstOrDefault();
        if (string.IsNullOrEmpty(prefix))
        {
            return;
        }

        // This exe's own folder comes first: it holds the older versions of a portable exe that
        // was replaced in place, and other copies of the app may have different settings.
        var candidates = Directory
            .EnumerateDirectories(companyDir, prefix + "_*")
            .SelectMany(d => Directory.EnumerateFiles(d, "user.config", SearchOption.AllDirectories))
            .OrderByDescending(f => f.StartsWith(hashDir + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(File.GetLastWriteTimeUtc);
        foreach (var candidate in candidates)
        {
            Directory.CreateDirectory(versionDir);
            var content = ReadWhenFree(() => File.ReadAllBytes(candidate));
            try
            {
                var document = XDocument.Load(new MemoryStream(content));
                DeclareSettingsSection(document);
                // Written once: a copy without the declaration would stay, because the next start only copies
                // when there is no file.
                document.Save(currentPath);
                _ = GetUserConfigPath();
                return;
            }
            catch (Exception ex) when (ex is ConfigurationErrorsException or XmlException)
            {
                // The older copy is damaged too; try the next one.
                File.Delete(currentPath);
            }
        }
    }

    // The Store version comes with a .config file that declares the settings section, so its user.config does
    // not. The portable exe has no such file, and cannot read any setting without the declaration.
    internal static void DeclareSettingsSection(XDocument document)
    {
        if (document.Root!.Element("configSections") is not null)
        {
            return;
        }

        document.Root.AddFirst(new XElement("configSections",
            new XElement("sectionGroup",
                new XAttribute("name", "userSettings"),
                new XAttribute("type", typeof(UserSettingsGroup).AssemblyQualifiedName!),
                new XElement("section",
                    new XAttribute("name", typeof(Properties.Settings).FullName!),
                    new XAttribute("type", typeof(ClientSettingsSection).AssemblyQualifiedName!),
                    new XAttribute("allowExeDefinition", "MachineToLocalUser"),
                    new XAttribute("requirePermission", "false")))));
    }

    private void MigrateUserSettings()
    {
        if (Default.RequiresUpgrade)
        {
            Default.Upgrade();
            Default.RequiresUpgrade = false;
            Default.Save();
        }

        // The setting's stored default is an empty string (see Settings.settings), so a
        // simple ??= would not trigger; check explicitly for null OR empty.
        if (string.IsNullOrEmpty(Default.BatteryNormalColour))
        {
            Default.BatteryNormalColour =
                ((Brush)FindResource(nameof(ThemeResource.TextFillColorPrimaryBrush))!).ToString(CultureInfo
                    .InvariantCulture);
        }

        if (Default.BatteryLowColour is { Length: 7 } lowColourHexValue)
        {
            Default.BatteryLowColour = lowColourHexValue.Insert(1, "FF");
        }

        if (Default.BatteryCriticalColour is { Length: 7 } criticalColourHexValue)
        {
            Default.BatteryCriticalColour = criticalColourHexValue.Insert(1, "FF");
        }

        if (Default.BatteryChargingColour is { Length: 7 } chargingColourHexValue)
        {
            Default.BatteryChargingColour = chargingColourHexValue.Insert(1, "FF");
        }

        Default.Save();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // A change made just before exit may still wait in the debounced save. Save before
        // releasing the mutex, so that the next instance cannot read the old settings.
        try
        {
            Default.Save();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The app is closing, so there is no page left to show the error on.
        }

        if (_ownsMutex)
        {
            // Disposing does not release it. A new version waits for it, and an open error message can keep this process
            // alive for hours.
            _appMutex.ReleaseMutex();
        }

        _appMutex.Dispose();
        base.OnExit(e);
    }

    private void OnToastNotificationActivated(ToastNotificationActivatedEventArgsCompat toastArgs)
    {
        var arguments = ToastArguments.Parse(toastArgs.Argument);
        if (!arguments.TryGetActionArgument(out var action))
            // When there's no action from toast notification activation, this is most likely triggered by users
            // clicking the entire notification instead of an individual button.
            // Show the details view in this case.
        {
            _ = Dispatcher.InvokeAsync(() => this.ActivateMainWindow().NavigateToPage<DetailsPage>());
            return;
        }

        switch (action)
        {
            case ToastNotificationExtensions.Action.ViewDetails:
                _ = Dispatcher.InvokeAsync(() => this.ActivateMainWindow().NavigateToPage<DetailsPage>());
                break;
            case ToastNotificationExtensions.Action.ViewErrorReports:
                _ = Dispatcher.InvokeAsync(() => this.ActivateMainWindow().NavigateToPage<ErrorReportPage>());
                break;
            case ToastNotificationExtensions.Action.SendErrorReport:
                if (arguments.TryGetReportIdArgument(out var reportId))
                {
                    _ = ErrorReporter.SendFromNotificationAsync(reportId);
                }

                break;
            case ToastNotificationExtensions.Action.SendAllErrorReports:
                _ = ErrorReporter.SendFromNotificationAsync();
                break;
            case ToastNotificationExtensions.Action.AlwaysSendErrorReports:
                Default.SendErrorReports = true;
                _ = ErrorReporter.SendFromNotificationAsync();
                break;
            case ToastNotificationExtensions.Action.DisableBatteryNotification:
                if (arguments.TryGetLevelIdArgument(out var levelId))
                {
                    // The level can be gone, because a notification stays in the notification centre.
                    _ = Dispatcher.InvokeAsync(() => BatteryLevelSettings.Current.Levels
                        .FirstOrDefault(level => level.Id == levelId)?.Notifies = false);
                }

                break;
            case ToastNotificationExtensions.Action.DisableWeakChargerNotification:
                _ = Dispatcher.InvokeAsync(() => Default.NotifiesWeakCharger = false);
                break;
            case ToastNotificationExtensions.Action.DisableDisconnectedChargerNotification:
                _ = Dispatcher.InvokeAsync(() => Default.NotifiesDisconnectedCharger = false);
                break;
            case ToastNotificationExtensions.Action.DisableSleepDrainNotification:
                _ = Dispatcher.InvokeAsync(() => Default.NotifiesSleepDrain = false);
                break;
            case ToastNotificationExtensions.Action.ViewUpdate:
                _ = Dispatcher.InvokeAsync(() => this.ActivateMainWindow().NavigateToPage<SettingsPage>());
                break;
            case ToastNotificationExtensions.Action.OpenDownloadPage:
                ExternalProcessExtensions.OpenDownloadLocation();
                break;
            case ToastNotificationExtensions.Action.RestartToUpdate:
                _ = Dispatcher.InvokeAsync(async () =>
                {
                    // The notification can be older than the version that runs now.
                    if (!await PortableUpdater.RestartAsync())
                    {
                        this.ActivateMainWindow().NavigateToPage<SettingsPage>();
                    }
                });
                break;
            default:
                throw new InvalidEnumArgumentException(nameof(action), (int)action,
                    typeof(ToastNotificationExtensions.Action));
        }
    }
}
