using System.Configuration;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Percentage.App.Extensions;
using Percentage.App.Resources;
using static Percentage.App.Properties.Settings;

namespace Percentage.App.Services;

/// <summary>
///     Sends error reports and feedback to the service in the <c>ReportService</c> folder, which files them as
///     GitHub issues. No report is sent unless the user agrees, for one report, for all unsent reports or in the
///     settings. Until then, reports wait in <see cref="Store" />.
/// </summary>
internal static partial class ErrorReporter
{
    private const int MaxErrorLength = 50_000;

    // The service in ReportService/. Released versions keep using this address, so it must not change.
    private static readonly Uri ServiceUri = new("https://percentage-reports.clydr.workers.dev/");

    // Right after sign-in, the network is often not ready and the user is busy.
    private static readonly TimeSpan FirstReminderDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ReminderInterval = TimeSpan.FromDays(1);

    private static readonly HashSet<string> BackgroundErrors = [];
    private static readonly SemaphoreSlim SendLock = new(1);
    private static Task _loading = Task.CompletedTask;
    private static volatile bool _isStarted;
    private static volatile bool _hasNotified;

    /// <summary>The reports that wait for the user.</summary>
    internal static ErrorReportStore Store { get; } = new(Path.Combine(
        // Windows redirects this folder for the Store app, and removes it when the user uninstalls the app,
        // but not when the portable version created it first.
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Soleon_Innovation", "ErrorReports"));

    /// <summary>Whether the user turned on automatic reports.</summary>
    internal static bool IsAutomatic
    {
        get
        {
            try
            {
                // Reading a setting before the app has migrated the settings would break the migration.
                return _isStarted && Default.SendErrorReports;
            }
            catch (ConfigurationErrorsException)
            {
                // The error to report can be that the settings cannot be read.
                return false;
            }
        }
    }

    /// <summary>
    ///     Starts to send or announce reports, including those of earlier runs. Call this once, after the
    ///     settings are migrated.
    /// </summary>
    internal static void Start()
    {
        _isStarted = true;
        _loading = Task.Run(Store.Load);
        Store.Changed += () =>
        {
            if (Store.Reports.Count == 0)
            {
                ToastNotificationExtensions.RemoveErrorReportToast();
            }
        };
        Default.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Default.SendErrorReports) && IsAutomatic)
            {
                _ = SendAsync(Store.Reports);
            }
        };
        _ = Task.Run(async () =>
        {
            for (var delay = FirstReminderDelay;; delay = ReminderInterval)
            {
                await Task.Delay(delay);
                if (IsAutomatic)
                {
                    // These could not be sent before, for example because the PC was offline.
                    await SendAsync(Store.Reports);
                }
                else if (!_hasNotified && Store.Reports is { Count: > 0 } reports)
                {
                    ToastNotificationExtensions.ShowErrorReportToast(
                        string.Format(CultureInfo.CurrentCulture, Strings.ErrorReport_ReminderTitle, reports.Count),
                        reports.Count == 1 ? reports[0].Id : null, reports.Count);
                }

                _hasNotified = false;
            }
        });
    }

    /// <summary>
    ///     Saves an error that did not interrupt the user, then sends it or shows a notification. The same error
    ///     counts once per run, because some errors repeat with every battery change.
    /// </summary>
    internal static void ReportInBackground(Exception error)
    {
        var report = CreateReport(error);
        lock (BackgroundErrors)
        {
            if (BackgroundErrors.Count >= ErrorReportStore.MaxCount || !BackgroundErrors.Add(report.Error))
            {
                return;
            }
        }

        // The caller can be the UI thread.
        _ = Task.Run(() =>
        {
            var pending = Store.Add(report);
            if (IsAutomatic)
            {
                _ = SendAsync([pending]);
            }
            else if (_isStarted)
            {
                _hasNotified = true;
                ToastNotificationExtensions.ShowErrorReportToast(Strings.About_ErrorTitle, pending.Id,
                    Store.Reports.Count);
            }
        });
    }

    internal static ErrorReport CreateReport(object error)
    {
        var text = error switch
        {
            // Only a wrapper, for example around the error of a background task: report the real errors in it.
            AggregateException aggregate when aggregate.Flatten().InnerExceptions is { Count: > 0 } errors =>
                string.Join("\r\n\r\n", errors),
            Exception exception => exception.ToString(),
            _ => $"Error type: {error.GetType().FullName}\r\n{error}"
        };
        text = RemoveUserName(text, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        // .NET saves the settings through a file with a random name. Without that name, the same error has
        // the same text every time.
        text = RandomFileName().Replace(text, @"\*.$1");
        var details = AppDetails.Current;
        return new ErrorReport(details.Version, details.Flavour, details.Arch, details.Os, details.Runtime,
            details.Language, text.Length > MaxErrorLength ? text[..MaxErrorLength] : text);
    }

    internal static string RemoveUserName(string text, string profileFolder)
    {
        // A profile can be outside C:\Users, for example on a company server.
        if (profileFolder.Length > 0)
        {
            text = text.Replace(profileFolder, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        }

        return UserFolder().Replace(text, "%USERPROFILE%");
    }

    /// <summary>
    ///     Handles a click on a send button in a notification, which can be from an earlier run. Without
    ///     <paramref name="reportId" />, all unsent reports are sent.
    /// </summary>
    internal static async Task SendFromNotificationAsync(string? reportId = null)
    {
#pragma warning disable VSTHRD003 // Loading runs on the thread pool and never needs this thread.
        await _loading;
#pragma warning restore VSTHRD003
        var reports = Store.Reports.Where(report => reportId is null || report.Id == reportId).ToList();
        // Nothing to do when the report was sent or deleted in the meantime.
        if (reports.Count > 0)
        {
            ToastNotificationExtensions.ShowErrorReportResultToast(await SendAsync(reports));
        }
    }

    /// <summary>
    ///     Sends the reports, removes the sent ones from <see cref="Store" /> and returns whether the service
    ///     accepted all of them.
    /// </summary>
    // Not on the calling thread: finding the proxy server can block for seconds.
    internal static Task<bool> SendAsync(IReadOnlyList<PendingErrorReport> reports) => Task.Run(async () =>
    {
        await SendLock.WaitAsync();
        try
        {
            return await SendAsync(reports, Store, PostAsync);
        }
        finally
        {
            SendLock.Release();
        }
    });

    internal static async Task<bool> SendAsync(IReadOnlyList<PendingErrorReport> reports, ErrorReportStore store,
        Func<ErrorReport, Task<bool?>> post)
    {
        var isSent = true;
        foreach (var report in reports)
        {
            // The user can delete a report, and another button can send it, while the ones before it are sent.
            if (!store.Reports.Contains(report))
            {
                continue;
            }

            switch (await post(report.Report))
            {
                case true:
                    store.Remove(report);
                    break;
                case false:
                    isSent = false;
                    break;
                case null:
                    // The others would have to wait for the timeout too.
                    return false;
            }
        }

        return isSent;
    }

    /// <summary>Sends what the user wrote and returns whether the service accepted it.</summary>
    // Not on the calling thread: finding the proxy server can block for seconds.
    internal static Task<bool> SendFeedbackAsync(string text, bool includesDetails) => Task.Run(async () =>
        // The service knows these names.
        await PostAsync(new { feedback = text, details = includesDetails ? AppDetails.Current : null }) == true);

    // Returns false when the service refused the content, and null when it could not be reached.
    private static async Task<bool?> PostAsync(object content)
    {
        try
        {
            using var client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(10);
            using var response = await client.PostAsJsonAsync(ServiceUri, content);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    [GeneratedRegex("""[a-z]:[\\/]Users[\\/][^\\/:*?"<>|\r\n]+""", RegexOptions.IgnoreCase)]
    private static partial Regex UserFolder();

    [GeneratedRegex(@"\\[a-z0-9]{8}\.(tmp|newcfg)")]
    private static partial Regex RandomFileName();
}

/// <summary>
///     What is sent about the app and Windows. The user reviews the text of <see cref="ToString" />, so it must
///     show every value.
/// </summary>
internal record AppDetails(string Version, string Flavour, string Arch, string Os, string Runtime, string Language)
{
    internal static AppDetails Current => new(
        // Includes the commit, so the line numbers can be matched to the source.
        Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion,
        PackageExtensions.IsPackaged ? "store" : "portable",
        RuntimeInformation.RuntimeIdentifier,
        RuntimeInformation.OSDescription,
        RuntimeInformation.FrameworkDescription,
        CultureInfo.CurrentUICulture.Name);

    public override string ToString() =>
        $"App: {Version} ({Flavour}, {Arch})\r\nWindows: {Os}\r\nRuntime: {Runtime}\r\nLanguage: {Language}";
}

/// <summary>Everything that is sent about an error. Like the details, the text must show every value.</summary>
internal sealed record ErrorReport(
    string Version,
    string Flavour,
    string Arch,
    string Os,
    string Runtime,
    string Language,
    string Error) : AppDetails(Version, Flavour, Arch, Os, Runtime, Language)
{
    public override string ToString() => $"{base.ToString()}\r\n\r\n{Error}";
}
