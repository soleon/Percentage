using System.Configuration;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Percentage.App.Extensions;
using static Percentage.App.Properties.Settings;

namespace Percentage.App.Services;

/// <summary>
///     Sends error reports to the service in the <c>ReportService</c> folder, which files them as GitHub issues.
///     Nothing is sent unless the user agrees, for one report or in the settings.
/// </summary>
internal static partial class ErrorReporter
{
    private const int MaxAutomaticReports = 10;
    private const int MaxErrorLength = 50_000;

    // TODO: set the address of the deployed service (see ReportService/README.md). Names that end in
    // ".invalid" never exist, so until then every report fails and the user sees the manual steps.
    private static readonly Uri ServiceUri = new("https://percentage-reports.invalid/");

    private static readonly HashSet<string> AutomaticReports = [];
    private static Task _lastReport = Task.CompletedTask;

    /// <summary>Returns the full error text, without the user's name.</summary>
    internal static string Describe(object error)
    {
        var text = error is Exception exception
            ? exception.ToString()
            : $"Error type: {error.GetType().FullName}\r\n{error}";
        return RemoveUserName(text, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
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
    ///     Sends the error if the user turned on automatic reports, and returns whether they did. The same
    ///     error is sent once per run, because some errors repeat with every battery change.
    /// </summary>
    internal static bool TrySendAutomatically(string error)
    {
        try
        {
            if (!Default.SendErrorReports)
            {
                return false;
            }
        }
        catch (ConfigurationErrorsException)
        {
            // The error to report can be that the settings cannot be read.
            return false;
        }

        lock (AutomaticReports)
        {
            if (AutomaticReports.Count >= MaxAutomaticReports || !AutomaticReports.Add(error))
            {
                return true;
            }
        }

        // shortcut: a report is lost when the PC is offline; keep it on disk if reports go missing.
        _ = SendAsync(error);
        return true;
    }

    /// <summary>Sends the error and returns whether the service accepted it.</summary>
    internal static Task<bool> SendAsync(string error)
    {
        // Not on the calling thread: finding the proxy server can block for seconds.
        var report = Task.Run(() => PostAsync(error));
        _lastReport = report;
        return report;
    }

    /// <summary>Gives the last report a moment to leave before the process ends.</summary>
    internal static void WaitForLastReport() =>
#pragma warning disable VSTHRD002 // The process is about to end, and the report does not need this thread.
        _lastReport.Wait(TimeSpan.FromSeconds(5));
#pragma warning restore VSTHRD002

    private static async Task<bool> PostAsync(string error)
    {
        try
        {
            using var client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(10);
            using var response = await client.PostAsJsonAsync(ServiceUri, new
            {
                // Includes the commit, so the line numbers can be matched to the source.
                Version = Assembly.GetExecutingAssembly()
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                Flavour = PackageExtensions.IsPackaged ? "store" : "portable",
                Arch = RuntimeInformation.RuntimeIdentifier,
                Os = RuntimeInformation.OSDescription,
                Runtime = RuntimeInformation.FrameworkDescription,
                Language = CultureInfo.CurrentUICulture.Name,
                Error = error.Length > MaxErrorLength ? error[..MaxErrorLength] : error
            }).ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }

    [GeneratedRegex("""[a-z]:[\\/]Users[\\/][^\\/:*?"<>|\r\n]+""", RegexOptions.IgnoreCase)]
    private static partial Regex UserFolder();
}
