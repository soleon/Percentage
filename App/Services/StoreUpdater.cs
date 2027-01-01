using System.Runtime.InteropServices;
using System.Windows;
using Windows.Services.Store;
using Percentage.App.Extensions;

namespace Percentage.App.Services;

/// <summary>
///     Installs new versions of the Store version. The Store does not close an app that runs, so its automatic updates
///     fail for one that always runs.
/// </summary>
internal static partial class StoreUpdater
{
    /// <summary>Starts to look for new versions. Call it on the UI thread.</summary>
    internal static void Start()
    {
        if (!PackageExtensions.IsPackaged)
        {
            return;
        }

        // Windows starts the app again after an update, also when the user clicks "Update" in the Store, but not after
        // a crash (1), a hang (2), or a restart of the PC (8).
        _ = RegisterApplicationRestart(PortableUpdater.SilentArgument, 1 | 2 | 8);
        _ = RunAsync();
    }

    private static async Task RunAsync()
    {
        // Windows is busy after the sign-in, and does not restart an app that has just started. After an update, the
        // Store can repeat its last answer for 30 minutes, and that could still list the update.
        var wait = TimeSpan.FromMinutes(PortableUpdater.IsSilentStart ? 35 : 5);
        while (true)
        {
            await Task.Delay(wait);
            try
            {
                await UpdateAsync();
            }
            catch (Exception ex) when (ex is COMException or OperationCanceledException or TimeoutException
                                           or UnauthorizedAccessException)
            {
                // Without a connection or access to the Store, for example. The user can still update the app there.
            }
            catch (Exception ex)
            {
                App.SetAppError(ex);
            }

            // The Store allows ten checks a day.
            wait = TimeSpan.FromHours(3);
        }
    }

    private static async Task UpdateAsync()
    {
        // Not while the user has turned off the updates in the Store, or pays for the connection by volume.
        var store = StoreContext.GetDefault();
        if (!store.CanSilentlyDownloadStorePackageUpdates)
        {
            return;
        }

        var updates = await store.GetAppAndOptionalStorePackageUpdatesAsync();
        // Windows can return null, although that is not documented.
        if (updates is not { Count: > 0 })
        {
            return;
        }

        // Separately, because the user may open a window during the download, and the installation closes the app. The
        // next try does not download the update again.
        var download = await store.TrySilentDownloadStorePackageUpdatesAsync(updates);
        if (download.OverallState == StorePackageUpdateState.Completed && !Application.Current.HasOpenWindow &&
            !NotificationSound.IsAlarmRinging)
        {
            _ = await store.TrySilentDownloadAndInstallStorePackageUpdatesAsync(updates);
        }
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int RegisterApplicationRestart(string arguments, int flags);
}
