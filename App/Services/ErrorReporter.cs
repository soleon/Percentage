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

    internal static ErrorReport CreateReport(object error)
    {
        var text = error is Exception exception
            ? exception.ToString()
            : $"Error type: {error.GetType().FullName}\r\n{error}";
        text = RemoveUserName(text, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        return new ErrorReport(
            // Includes the commit, so the line numbers can be matched to the source.
            Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            PackageExtensions.IsPackaged ? "store" : "portable",
            RuntimeInformation.RuntimeIdentifier,
            RuntimeInformation.OSDescription,
            RuntimeInformation.FrameworkDescription,
            CultureInfo.CurrentUICulture.Name,
            text.Length > MaxErrorLength ? text[..MaxErrorLength] : text);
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
    internal static bool TrySendAutomatically(ErrorReport report)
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
            if (AutomaticReports.Count >= MaxAutomaticReports || !AutomaticReports.Add(report.Error))
            {
                return true;
            }
        }

        // shortcut: a report is lost when the PC is offline; keep it on disk if reports go missing.
        _ = SendAsync(report);
        return true;
    }

    /// <summary>Sends the report and returns whether the service accepted it.</summary>
    internal static Task<bool> SendAsync(ErrorReport report)
    {
        // Not on the calling thread: finding the proxy server can block for seconds.
        var sending = Task.Run(() => PostAsync(report));
        _lastReport = sending;
        return sending;
    }

    /// <summary>Gives the last report a moment to leave before the process ends.</summary>
    internal static void WaitForLastReport() =>
#pragma warning disable VSTHRD002 // The process is about to end, and the report does not need this thread.
        _lastReport.Wait(TimeSpan.FromSeconds(5));
#pragma warning restore VSTHRD002

    private static async Task<bool> PostAsync(ErrorReport report)
    {
        try
        {
            using var client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(10);
            using var response = await client.PostAsJsonAsync(ServiceUri, report).ConfigureAwait(false);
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

/// <summary>Everything that is sent. The user reviews the text of <see cref="ToString" />, so it must show every value.</summary>
internal sealed record ErrorReport(
    string? Version,
    string Flavour,
    string Arch,
    string Os,
    string Runtime,
    string Language,
    string Error)
{
    public override string ToString() =>
        $"App: {Version} ({Flavour}, {Arch})\r\nWindows: {Os}\r\nRuntime: {Runtime}\r\nLanguage: {Language}\r\n\r\n{Error}";
}
