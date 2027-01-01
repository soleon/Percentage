using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Toolkit.Uwp.Notifications;
using Percentage.App.Resources;
using Percentage.App.Services;

namespace Percentage.App.Extensions;

/// <summary>
///     Builds and displays the app's tray toast notifications and round-trips their action
///     arguments. Notifications carry the ID of their battery level so the activator can disable the
///     specific notification that fired.
/// </summary>
internal static class ToastNotificationExtensions
{
    private const string ActionArgumentKey = "action";

    // The name that notifications of version 2.3.0 and older use.
    private const string LevelIdArgumentKey = "notificationType";

    private const string ReportIdArgumentKey = "reportId";

    // Windows shows one notification per tag, so a new one replaces the last.
    private const string AlarmTag = "alarm";
    private const string ChargerTag = "charger";
    private const string ErrorReportTag = "errorReports";
    private const string SleepTag = "sleep";
    private const string UpdateTag = "update";

    /// <summary>
    ///     Shows a toast for the given <paramref name="level" /> with View-Details and
    ///     Disable-this-notification action buttons. Routes any <see cref="COMException" /> from the
    ///     toast subsystem (the documented <c>0x803E0105</c> "service not available" on portable /
    ///     non-MSIX installations, plus transient RPC / activator failures) through
    ///     <c>App.SetAppError</c> instead of letting them escape into the dispatcher unhandled-
    ///     exception MessageBox.
    /// </summary>
    /// <param name="level">The level that applies; its name is the first line.</param>
    /// <param name="header">The line below the name, or <c>null</c> for none.</param>
    /// <param name="body">The last line.</param>
    internal static void ShowToastNotification(BatteryLevel level, string? header, string body)
    {
        var toast = new ToastContentBuilder().AddText(level.DisplayName);
        if (level.IsAlarm)
        {
            toast.SetToastScenario(ToastScenario.Alarm);
        }

        var sound = NotificationSound.TryPlay(level.SoundFile, level.IsAlarm);
        if (sound is not null)
        {
            toast.AddAudio(new ToastAudio { Silent = true });
        }
        else if (level.IsAlarm)
        {
            // Windows 11 plays the sound of an alarm for 5 seconds, unless it is told to repeat it.
            toast.AddAudio(new Uri("ms-winsoundevent:Notification.Looping.Alarm"), loop: true);
        }

        if (header is not null)
        {
            toast.AddText(header);
        }

        ShowWithButtons(toast.AddText(body), new ToastButton()
            .AddArgument(ActionArgumentKey, Action.DisableBatteryNotification)
            .AddArgument(LevelIdArgumentKey, level.Id), level.IsAlarm ? AlarmTag : null, sound);
    }

    /// <summary>Shows what happened to the charger. A new notification replaces the last one.</summary>
    /// <param name="disable">What the "Disable" button does.</param>
    /// <param name="lines">The texts; <c>null</c> for no line.</param>
    internal static void ShowChargerToast(Action disable, params IEnumerable<string?> lines) =>
        ShowLines(ChargerTag, disable, lines);

    /// <summary>Shows what the battery lost while the PC was asleep.</summary>
    internal static void ShowSleepToast(SleepUse use) => ShowLines(SleepTag, Action.DisableSleepDrainNotification,
    [
        Strings.Settings_SleepDrain,
        string.Format(CultureInfo.CurrentCulture, Strings.Toast_SleepDrainBody,
            ReadableExtensions.GetReadablePercent(use.Percent / 100d, "P0"),
            ReadableExtensions.GetReadableTimeSpan(use.Duration))
    ]);

    private static void ShowLines(string tag, Action disable, IEnumerable<string?> lines)
    {
        var toast = new ToastContentBuilder();
        foreach (var line in lines.OfType<string>())
        {
            toast.AddText(line);
        }

        ShowWithButtons(toast, new ToastButton().AddArgument(ActionArgumentKey, disable), tag);
    }

    private static void ShowWithButtons(ToastContentBuilder toast, ToastButton disableButton, string? tag,
        NotificationSound? sound = null)
    {
        try
        {
            toast.AddButton(new ToastButton().SetContent(Strings.Toast_ButtonDetails)
                    .AddArgument(ActionArgumentKey, Action.ViewDetails))
                .AddButton(disableButton.SetContent(Strings.Toast_ButtonDisable))
                .AddButton(new ToastButtonDismiss())
                .Show(notification =>
                {
                    if (tag is not null)
                    {
                        notification.Tag = tag;
                    }

                    sound?.EndWith(notification);
                });
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            sound?.Stop();
            App.SetAppError(e);
        }
    }

    /// <summary>Removes the notification about the charger, which is out of date.</summary>
    internal static void RemoveChargerToast() => RemoveToast(ChargerTag);

    /// <summary>
    ///     Asks the user to send error reports, or to turn on automatic reports. A click outside the buttons
    ///     opens the error report page.
    /// </summary>
    /// <param name="title">Toast first line.</param>
    /// <param name="reportId">The report that "Send report" sends, or <c>null</c> for no such button.</param>
    /// <param name="count">The number of unsent reports; "Send all" needs more than one.</param>
    internal static void ShowErrorReportToast(string title, string? reportId, int count)
    {
        var toast = new ToastContentBuilder()
            .AddArgument(ActionArgumentKey, Action.ViewErrorReports)
            .AddText(title)
            .AddText(Strings.ErrorReport_NotificationBody);
        if (reportId is not null)
        {
            toast.AddButton(new ToastButton().SetContent(Strings.ErrorReport_Send)
                .AddArgument(ActionArgumentKey, Action.SendErrorReport)
                .AddArgument(ReportIdArgumentKey, reportId));
        }

        if (count > 1)
        {
            toast.AddButton(new ToastButton().SetContent(Strings.ErrorReport_SendAll)
                .AddArgument(ActionArgumentKey, Action.SendAllErrorReports));
        }

        ShowErrorReportToast(toast.AddButton(new ToastButton().SetContent(Strings.ErrorReport_AlwaysSend)
            .AddArgument(ActionArgumentKey, Action.AlwaysSendErrorReports)));
    }

    /// <summary>Shows whether the reports were sent after a click on a notification button.</summary>
    internal static void ShowErrorReportResultToast(bool isSent) => ShowErrorReportToast(new ToastContentBuilder()
        .AddArgument(ActionArgumentKey, Action.ViewErrorReports)
        .AddText(isSent ? Strings.ErrorReport_SendSuccess : Strings.ErrorReport_SendFailure));

    /// <summary>Removes the error report notification from the screen and the notification centre.</summary>
    internal static void RemoveErrorReportToast() => RemoveToast(ErrorReportTag);

    /// <summary>Stops the alarm that is on the screen, if any.</summary>
    internal static void RemoveAlarmToast()
    {
        NotificationSound.StopAlarm();
        RemoveToast(AlarmTag);
    }

    /// <summary>Tells the user about a new version that they have to download.</summary>
    internal static void ShowNewVersionToast(Version version) => ShowUpdateToast(
        string.Format(CultureInfo.CurrentCulture, Strings.Update_Available, version), null, new ToastButton()
            .SetContent(Strings.Update_OpenDownloadPage).AddArgument(ActionArgumentKey, Action.OpenDownloadPage));

    /// <summary>Asks the user to restart the app with a new version.</summary>
    internal static void ShowRestartToast(Version version) => ShowUpdateToast(
        string.Format(CultureInfo.CurrentCulture, Strings.Update_Downloaded, version), Strings.Update_DownloadedBody,
        new ToastButton().SetContent(Strings.Update_Restart)
            .AddArgument(ActionArgumentKey, Action.RestartToUpdate));

    /// <summary>Tells the user that they have to install a new version themselves.</summary>
    internal static void ShowUpdateFailureToast(Version version) => ShowUpdateToast(
        string.Format(CultureInfo.CurrentCulture, Strings.Update_Failed, version), Strings.Update_FailedBody,
        new ToastButton().SetContent(Strings.Update_OpenDownloadPage)
            .AddArgument(ActionArgumentKey, Action.OpenDownloadPage));

    /// <summary>Removes the notification about a new version, which runs now.</summary>
    internal static void RemoveUpdateToast() => RemoveToast(UpdateTag);

    private static void ShowUpdateToast(string title, string? body, ToastButton button)
    {
        var toast = new ToastContentBuilder().AddArgument(ActionArgumentKey, Action.ViewUpdate).AddText(title);
        if (body is not null)
        {
            toast.AddText(body);
        }

        try
        {
            toast.AddButton(button).AddButton(new ToastButtonDismiss())
                .Show(notification => notification.Tag = UpdateTag);
        }
        catch (COMException e)
        {
            App.SetAppError(e);
        }
    }

    private static void RemoveToast(string tag)
    {
        try
        {
            ToastNotificationManagerCompat.History.Remove(tag);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // There is no notification to remove when Windows cannot show any. An error that escapes
            // here would become a new report, which is removed again after sending, and so on.
        }
    }

    private static void ShowErrorReportToast(ToastContentBuilder builder)
    {
        try
        {
            builder.Show(toast => toast.Tag = ErrorReportTag);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The saved report stays on the error report page. This failure would only add a second report about the
            // same problem.
        }
    }

    extension(ToastArguments arguments)
    {
        /// <summary>Pulls the <see cref="Action" /> argument off a clicked toast.</summary>
        internal bool TryGetActionArgument(out Action action) => arguments.TryGetValue(ActionArgumentKey, out action);

        /// <summary>Pulls the ID of a battery level off a clicked toast.</summary>
        internal bool TryGetLevelIdArgument(out string levelId) =>
            arguments.TryGetValue(LevelIdArgumentKey, out levelId);

        /// <summary>Pulls the ID of an error report off a clicked toast.</summary>
        internal bool TryGetReportIdArgument(out string reportId) =>
            arguments.TryGetValue(ReportIdArgumentKey, out reportId);
    }

    /// <summary>Action argument carried on a toast button click.</summary>
    internal enum Action
    {
        /// <summary>Open the Details page.</summary>
        ViewDetails = 0,

        /// <summary>Disable the battery notification that produced this toast.</summary>
        DisableBatteryNotification,

        /// <summary>Open the error report page.</summary>
        ViewErrorReports,

        /// <summary>Send the error report that produced this toast.</summary>
        SendErrorReport,

        /// <summary>Send all unsent error reports.</summary>
        SendAllErrorReports,

        /// <summary>Turn on automatic error reports, which also sends all unsent ones.</summary>
        AlwaysSendErrorReports,

        /// <summary>Turn off the notification about a weak charger.</summary>
        DisableWeakChargerNotification,

        /// <summary>Turn off the notification about a disconnected charger.</summary>
        DisableDisconnectedChargerNotification,

        /// <summary>Open the Settings page, which shows the new version.</summary>
        ViewUpdate,

        /// <summary>Open the web page with the new version.</summary>
        OpenDownloadPage,

        /// <summary>Restart the app with the new version.</summary>
        RestartToUpdate,

        /// <summary>Turn off the notification about the battery use during sleep.</summary>
        DisableSleepDrainNotification
    }
}
