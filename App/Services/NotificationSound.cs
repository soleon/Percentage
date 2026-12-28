using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using Windows.Foundation.Metadata;
using Windows.UI.Notifications;
using Microsoft.Toolkit.Uwp.Notifications;

namespace Percentage.App.Services;

/// <summary>
///     A sound file that the user chose for a notification. The app plays it, because Windows only plays the files in
///     its own Media folder for a notification.
/// </summary>
internal sealed class NotificationSound
{
    private static readonly Lock Lock = new();
    private static NotificationSound? _current;

    private readonly bool _isAlarm;
    private readonly SoundPlayer _player;
    private ToastNotification? _notification;

    /// <summary>Whether an alarm plays the user's own sound, which ends with the app.</summary>
    public static bool IsAlarmRinging => _current is { _isAlarm: true };

    private NotificationSound(SoundPlayer player, bool isAlarm) => (_player, _isAlarm) = (player, isAlarm);

    /// <summary>Plays <paramref name="file" />, for an alarm until <see cref="Stop" />.</summary>
    /// <exception cref="FileNotFoundException">There is no such file.</exception>
    /// <exception cref="InvalidOperationException">It is not a WAV file, or it is not on this PC.</exception>
    public static NotificationSound Play(string file, bool isAlarm = false)
    {
        // The path can come from an imported settings file, which must not make the app contact another computer. So only
        // C:\... and no other form, such as a URI that the player would turn into a network path.
        if (file is not [var drive, ':', '\\', ..] || !char.IsAsciiLetter(drive) ||
            new DriveInfo(file[..2]).DriveType == DriveType.Network)
        {
            throw new InvalidOperationException();
        }

        lock (Lock)
        {
            // This ends the sound before it, because a process plays one at a time.
            var player = new SoundPlayer(file);
            if (isAlarm)
            {
                player.PlayLooping();
            }
            else
            {
                player.Play();
            }

            return _current = new NotificationSound(player, isAlarm);
        }
    }

    /// <summary>Plays the sound of a notification that is about to be shown.</summary>
    /// <returns>
    ///     Null if the notification needs a sound of Windows instead: the user chose no file, the file is gone, an alarm
    ///     rings, or Windows does not show notifications now and decides itself whether an alarm may ring.
    /// </returns>
    public static NotificationSound? TryPlay(string? file, bool isAlarm)
    {
        // Every notification ends the sound before it, also with a sound of Windows. Only an alarm ends an alarm.
        if (_current is { } current && (isAlarm || !current._isAlarm))
        {
            current.Stop();
        }

        try
        {
            return string.IsNullOrEmpty(file) || _current is not null || !AreNotificationsShown()
                ? null
                : Play(file, isAlarm);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or COMException)
        {
            return null;
        }
    }

    /// <summary>Ends the alarm that rings, if any.</summary>
    public static void StopAlarm()
    {
        if (_current is { _isAlarm: true } alarm)
        {
            alarm.Stop();
        }
    }

    /// <summary>
    ///     Ends the sound when <paramref name="notification" /> leaves the screen, or when the user closes or clicks it.
    /// </summary>
    public void EndWith(ToastNotification notification)
    {
        // Without a reference, the garbage collector would end the events.
        _notification = notification;
        notification.Dismissed += (_, _) => Stop();
        notification.Activated += (_, _) => Stop();
        notification.Failed += (_, _) => Stop();
    }

    /// <summary>Ends this sound, but not a newer one.</summary>
    public void Stop()
    {
        lock (Lock)
        {
            if (_current == this)
            {
                _current = null;
                _player.Stop();
            }
        }
    }

#pragma warning disable CA1416 // ApiInformation finds out whether this version of Windows has the property.
    private static bool AreNotificationsShown() =>
        ToastNotificationManagerCompat.CreateToastNotifier().Setting == NotificationSetting.Enabled &&
        // Older versions of Windows 11 do not tell apps about "do not disturb".
        (!ApiInformation.IsPropertyPresent("Windows.UI.Notifications.ToastNotificationManagerForUser",
             "NotificationMode") ||
         ToastNotificationManager.GetDefault().NotificationMode == ToastNotificationMode.Unrestricted);
#pragma warning restore CA1416
}
