using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32.SafeHandles;
using Percentage.App.Extensions;
using static Percentage.App.Properties.Settings;

namespace Percentage.App.Services;

/// <summary>A version on GitHub with the exe for this PC.</summary>
/// <param name="Version">Three numbers.</param>
/// <param name="Download">Where the exe is.</param>
/// <param name="Digest">The checksum of the exe: "sha256:" and lowercase hexadecimal digits.</param>
internal sealed record Release(Version Version, Uri Download, string Digest);

/// <summary>What comes next for a version that is newer than this one.</summary>
internal enum UpdateStep
{
    None,
    Notify,
    Download,
    AskToRestart,
    Install
}

/// <summary>
///     Finds new versions of the portable app on GitHub and, if the user wants that, replaces the exe with them. It
///     keeps the name and the place of the exe, because the settings folder and the user's shortcuts depend on them.
/// </summary>
internal static class PortableUpdater
{
    // Every version starts later ones with these arguments, so they must keep their meaning.
    internal const string ProbeArgument = "--probe";
    internal const string UpdatedArgument = "--updated";
    internal const string SilentArgument = "--silent";

    private const string LatestRelease = "https://api.github.com/repos/soleon/Percentage/releases/latest";

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private static readonly string _exe = Environment.ProcessPath!;
    private static readonly Version _currentVersion = Assembly.GetExecutingAssembly().GetName().Version!;
    private static readonly SemaphoreSlim _modeChange = new(0);
    private static UpdateMode _mode;
    private static DateTime _nextCheck;
    private static DateTime _nextDownload;
    private static bool _isInstalling;
    private static SafeFileHandle? _heldExe;

    /// <summary>Whether the app only has to show that it can start on this PC.</summary>
    internal static bool IsProbe { get; } = HasArgument(ProbeArgument);

    /// <summary>Whether an older version has started this one, and may still be closing.</summary>
    internal static bool IsUpdated { get; } = HasArgument(UpdatedArgument);

    /// <summary>Whether this version replaced an older one while it was running, so the user must not notice.</summary>
    internal static bool IsSilentStart { get; } = HasArgument(SilentArgument);

    /// <summary>The latest version, or <c>null</c> when it is this one or not known.</summary>
    internal static Release? NewRelease { get; private set; }

    /// <summary>Whether <see cref="NewRelease" /> only needs a restart.</summary>
    internal static bool IsDownloaded => NewRelease is { } release && Default.DownloadedDigest == release.Digest &&
                                         File.Exists(GetNewPath(_exe));

    /// <summary>Raised on the UI thread after <see cref="NewRelease" /> or <see cref="IsDownloaded" /> may have changed.</summary>
    internal static event Action? Changed;

    /// <summary>Starts to look for new versions. Call it on the UI thread.</summary>
    internal static void Start()
    {
        if (PackageExtensions.IsPackaged)
        {
            return;
        }

        _ = Task.Run(() => Hold(_exe));
        if (IsUpdated)
        {
            ToastNotificationExtensions.RemoveUpdateToast();
        }

        _mode = Default.UpdateMode;
        Default.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Default.UpdateMode) && Default.UpdateMode != _mode)
            {
                _mode = Default.UpdateMode;

                // The new choice also counts for a version that the user already knows.
                Default.AnnouncedVersion = string.Empty;
                _nextCheck = default;
                _nextDownload = default;
                _modeChange.Release();
            }
        };
        _ = RunAsync();
    }

    /// <summary>
    ///     Starts the version that was downloaded before the app ended. Returns <c>true</c> when it takes over, so this
    ///     one must end.
    /// </summary>
    internal static bool StartDownloadedVersion()
    {
        if (PackageExtensions.IsPackaged || GetVersion(GetNewPath(_exe)) is not { } version)
        {
            return false;
        }

        if (version <= _currentVersion || Default.DownloadedDigest.Length == 0 ||
            Default.UpdateMode is not (UpdateMode.Download or UpdateMode.Automatic))
        {
            TryDelete(GetNewPath(_exe));
            return false;
        }

        if (Install(_exe, Default.DownloadedDigest, UpdatedArgument))
        {
            return true;
        }

        ShowFailure(version);
        return false;
    }

    /// <summary>Restarts the app with the downloaded version. Returns <c>false</c> when there is none.</summary>
    internal static async Task<bool> RestartAsync()
    {
        if (Default.DownloadedDigest.Length == 0 || GetVersion(GetNewPath(_exe)) is not { } version)
        {
            return false;
        }

        await InstallAsync(version, UpdatedArgument);
        return true;
    }

    private static async Task RunAsync()
    {
        // Windows is busy after the sign-in, and the old version may still be closing.
        var wait = TimeSpan.FromMinutes(1);
        while (true)
        {
            // Every change starts the wait again, because the arrow keys go through all choices.
            if (await _modeChange.WaitAsync(wait))
            {
                wait = TimeSpan.FromSeconds(3);
                continue;
            }

            try
            {
                await UpdateAsync();
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException
                                           or JsonException)
            {
                // Without a connection, for example. The next try is in an hour.
            }
            catch (Exception ex)
            {
                App.SetAppError(ex);
            }

            Changed?.Invoke();
            wait = TimeSpan.FromHours(1);
        }
    }

    private static async Task UpdateAsync()
    {
        // Not on this thread: a network drive can block for seconds.
        var keepsDownload = Default.UpdateMode is UpdateMode.Download or UpdateMode.Automatic;
        await Task.Run(() =>
        {
            TryDelete(GetOldPath(_exe));
            if (!keepsDownload)
            {
                TryDelete(GetNewPath(_exe));
                TryDelete(GetDownloadPath(_exe));
            }
        });

        if (Default.UpdateMode == UpdateMode.Off)
        {
            NewRelease = null;
            return;
        }

        if (DateTime.UtcNow >= _nextCheck)
        {
            // Finding the proxy server can block too.
            NewRelease = await Task.Run(GetNewReleaseAsync);
            _nextCheck = DateTime.UtcNow.AddDays(1);
        }

        if (NewRelease is not { } release)
        {
            // It may have been taken back after the download.
            await Task.Run(() => TryDelete(GetNewPath(_exe)));
            return;
        }

        var step = GetNextStep();
        if (step == UpdateStep.Download)
        {
            // It starts from zero every time, and the connection may be slow or paid by volume.
            if (DateTime.UtcNow < _nextDownload)
            {
                return;
            }

            _nextDownload = DateTime.UtcNow.AddDays(1);

            // The checksum of the version before would make the next start report a new file as broken.
            Default.DownloadedDigest = string.Empty;
            if (!await Task.Run(() => DownloadAsync(release)))
            {
                ShowFailure(release.Version);
                return;
            }

            Default.DownloadedDigest = release.Digest;

            // The user may have changed the setting or opened the window meanwhile.
            step = GetNextStep();
        }

        switch (step)
        {
            case UpdateStep.Notify:
                ToastNotificationExtensions.ShowNewVersionToast(release.Version);
                Default.AnnouncedVersion = release.Version.ToString();
                break;
            case UpdateStep.AskToRestart:
                ToastNotificationExtensions.ShowRestartToast(release.Version);
                Default.AnnouncedVersion = release.Version.ToString();
                break;
            case UpdateStep.Install:
                await InstallAsync(release.Version, UpdatedArgument, SilentArgument);
                break;
        }

        UpdateStep GetNextStep() => GetStep(Default.UpdateMode, IsDownloaded,
            Default.AnnouncedVersion == release.Version.ToString(), Application.Current.HasOpenWindow || NotificationSound.IsAlarmRinging);
    }

    /// <param name="mode">What the user wants.</param>
    /// <param name="isDownloaded">Whether the new exe is on this PC.</param>
    /// <param name="isAnnounced">Whether there was a notification about this version, also about a failure.</param>
    /// <param name="isInUse">Whether a restart would close a window that the user may be using, or end an alarm.</param>
    internal static UpdateStep GetStep(UpdateMode mode, bool isDownloaded, bool isAnnounced, bool isInUse) =>
        mode switch
        {
            UpdateMode.Notify when !isAnnounced => UpdateStep.Notify,

            // Announced, but not here: it failed, so it would fail again.
            UpdateMode.Download or UpdateMode.Automatic when !isDownloaded && !isAnnounced => UpdateStep.Download,
            UpdateMode.Download when isDownloaded && !isAnnounced => UpdateStep.AskToRestart,
            UpdateMode.Automatic when isDownloaded && !isInUse => UpdateStep.Install,
            _ => UpdateStep.None
        };

    private static async Task<Release?> GetNewReleaseAsync()
    {
        using var client = CreateClient();
        var release = ParseRelease(await client.GetStringAsync(LatestRelease), RuntimeInformation.ProcessArchitecture);
        return release?.Version > _currentVersion ? release : null;
    }

    /// <summary>
    ///     Reads what GitHub knows about a release. Returns <c>null</c> without an exe for
    ///     <paramref name="architecture" />, for example because it is still being uploaded.
    /// </summary>
    internal static Release? ParseRelease(string json, Architecture architecture)
    {
        var name = $"Percentage.App.{architecture}.exe";
        var response = JsonSerializer.Deserialize<ReleaseResponse>(json, _jsonOptions);
        return Version.TryParse(response?.TagName?.TrimStart('v'), out var version) && version.Build >= 0 &&
               response.Assets?.FirstOrDefault(asset => name.Equals(asset.Name, StringComparison.OrdinalIgnoreCase)) is
                   { BrowserDownloadUrl: { } url, Digest: { } digest }
            ? new Release(new Version(version.ToString(3)), url, digest)
            : null;
    }

    // Returns false when the file cannot be used. Throws when the connection breaks.
    private static async Task<bool> DownloadAsync(Release release)
    {
        var path = GetDownloadPath(_exe);
        FileStream file;
        try
        {
            file = File.Create(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // For example, the user keeps the exe in "Program Files".
            return false;
        }

        try
        {
            await using (file)
            {
                using var client = CreateClient();
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
                using var response = await client.GetAsync(release.Download, HttpCompletionOption.ResponseHeadersRead,
                    timeout.Token);
                await response.EnsureSuccessStatusCode().Content.CopyToAsync(file, timeout.Token);
                file.Position = 0;
                if (GetDigest(file) != release.Digest)
                {
                    return false;
                }

                // Windows may write the new name to the disk before the content, which a power cut would then lose.
                file.Flush(true);
            }

            File.Move(path, GetNewPath(_exe), true);
            return GetVersion(GetNewPath(_exe)) >= release.Version;
        }
        finally
        {
            TryDelete(path);
        }
    }

    private static HttpClient CreateClient() => new()
    {
        // GitHub refuses requests without a name.
        DefaultRequestHeaders = { { "User-Agent", "Percentage" } }
    };

    private static async Task InstallAsync(Version version, params string[] arguments)
    {
        // The notification and the Settings page both have a button for this.
        if (_isInstalling)
        {
            return;
        }

        _isInstalling = true;
        var digest = Default.DownloadedDigest;
        if (await Task.Run(() => Install(_exe, digest, arguments)))
        {
            Application.Current.Shutdown();
        }
        else
        {
            await Task.Run(() => Hold(_exe));
            _isInstalling = false;
            ShowFailure(version);
            Changed?.Invoke();
        }
    }

    /// <summary>
    ///     Keeps the exe where it is until <see cref="Replace" /> or the end of the app: .NET reads some parts of it only
    ///     when it needs them, so the app would break if the user moved or renamed the exe while it runs.
    /// </summary>
    internal static void Hold(string exe)
    {
        _heldExe?.Dispose();
        try
        {
            _heldExe = File.OpenHandle(exe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Another program uses it. The app works without this.
        }
    }

    private static void ShowFailure(Version version)
    {
        // Not again, or it would fail every day. The file can still be in use, but without its checksum it does not count.
        TryDelete(GetNewPath(_exe));
        Default.DownloadedDigest = string.Empty;
        Default.AnnouncedVersion = version.ToString();
        ToastNotificationExtensions.ShowUpdateFailureToast(version);
    }

    /// <summary>
    ///     Replaces <paramref name="exe" /> with the downloaded one and starts it. Returns <c>false</c>, with everything
    ///     as before, when the new one cannot run on this PC or is not the file with <paramref name="digest" />.
    /// </summary>
    internal static bool Install(string exe, string digest, params string[] arguments)
    {
        try
        {
            // The file may have waited for days in a folder that other programs write to, such as "Downloads".
            using (var file = File.OpenRead(GetNewPath(exe)))
            {
                if (GetDigest(file) != digest)
                {
                    return false;
                }
            }

            // Once the exe is replaced, a new version that does not start would leave the user without the app. Smart App
            // Control can block it, or it needs a newer .NET, which would show a dialog without this variable.
            using var probe = Process.Start(new ProcessStartInfo(GetNewPath(exe), ProbeArgument)
            {
                Environment = { ["DOTNET_DISABLE_GUI_ERRORS"] = "1" }
            })!;
            if (!probe.WaitForExit(TimeSpan.FromSeconds(30)))
            {
                probe.Kill();

                // Its file cannot be deleted before it has ended.
                probe.WaitForExit(TimeSpan.FromSeconds(5));
                return false;
            }

            return probe.ExitCode == 0 && Replace(exe, () => Process.Start(exe, arguments).Dispose());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            return false;
        }
    }

    // Windows does not let anyone overwrite or delete an exe that runs, but it can get another name.
    // shortcut: while a second Windows user runs the same exe file, their app holds it and the update fails. Try again
    // later instead of only with the next version if someone reports it.
    internal static bool Replace(string exe, Action start)
    {
        _heldExe?.Dispose();
        File.Move(exe, GetOldPath(exe), true);
        try
        {
            File.Move(GetNewPath(exe), exe);
            start();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            File.Move(GetOldPath(exe), exe, true);
            return false;
        }
    }

    // The app deletes these files, so they have names that nobody gives to a copy of the exe.
    internal static string GetNewPath(string exe) => Path.ChangeExtension(exe, ".update.exe");

    internal static string GetOldPath(string exe) => Path.ChangeExtension(exe, ".replaced.exe");

    private static string GetDownloadPath(string exe) => GetNewPath(exe) + ".download";

    private static string GetDigest(Stream file) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(file));

    private static Version? GetVersion(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        var info = FileVersionInfo.GetVersionInfo(path);
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Still in use. The next try is in an hour.
        }
    }

    private static bool HasArgument(string argument) => Environment.GetCommandLineArgs().Contains(argument);

    private sealed record ReleaseResponse(string? TagName, AssetResponse[]? Assets);

    private sealed record AssetResponse(string? Name, Uri? BrowserDownloadUrl, string? Digest);
}
