using System.Runtime.InteropServices;
using Microsoft.Toolkit.Uwp.Notifications;
using Percentage.App.Resources;

namespace Percentage.App.Extensions;

/// <summary>
///     Builds and displays the app's tray toast notifications and round-trips their action
///     arguments. Notifications carry a <see cref="NotificationType" /> argument so the activator
///     can offer to disable the specific notification that fired.
/// </summary>
internal static class ToastNotificationExtensions
{
    private const string ActionArgumentKey = "action";
    private const string NotificationTypeArgumentKey = "notificationType";
    private const string ReportIdArgumentKey = "reportId";

    // Windows shows one notification per tag, so a new one replaces the last.
    private const string ErrorReportTag = "errorReports";

    /// <summary>
    ///     Shows a toast for the given <paramref name="notificationType" /> with View-Details and
    ///     Disable-this-notification action buttons. Routes any <see cref="COMException" /> from the
    ///     toast subsystem (the documented <c>0x803E0105</c> "service not available" on portable /
    ///     non-MSIX installations, plus transient RPC / activator failures) through
    ///     <c>App.SetAppError</c> instead of letting them escape into the dispatcher unhandled-
    ///     exception MessageBox.
    /// </summary>
    /// <param name="header">Toast first line.</param>
    /// <param name="body">Toast second line.</param>
    /// <param name="notificationType">Which notification this is used by the Disable button.</param>
    internal static void ShowToastNotification(string? header, string? body, NotificationType notificationType)
    {
        if (notificationType == NotificationType.None)
        {
            throw new NotSupportedException($"Notification type {notificationType} is not supported.");
        }

        try
        {
            new ToastContentBuilder()
                .AddText(header)
                .AddText(body)
                .AddButton(new ToastButton().SetContent(Strings.Toast_ButtonDetails)
                    .AddArgument(ActionArgumentKey, Action.ViewDetails))
                .AddButton(new ToastButton().SetContent(Strings.Toast_ButtonDisable)
                    .AddArgument(ActionArgumentKey, Action.DisableBatteryNotification)
                    .AddArgument(NotificationTypeArgumentKey, notificationType))
                .AddButton(new ToastButtonDismiss())
                .Show();
        }
        catch (COMException e)
        {
            App.SetAppError(e);
        }
    }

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
    internal static void RemoveErrorReportToast()
    {
        try
        {
            ToastNotificationManagerCompat.History.Remove(ErrorReportTag);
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
            App.SetAppError(ex);
        }
    }

    extension(ToastArguments arguments)
    {
        /// <summary>Pulls the <see cref="Action" /> argument off a clicked toast.</summary>
        internal bool TryGetActionArgument(out Action action) => arguments.TryGetValue(ActionArgumentKey, out action);

        /// <summary>Pulls the <see cref="NotificationType" /> argument off a clicked toast.</summary>
        internal bool TryGetNotificationTypeArgument(out NotificationType notificationType) =>
            arguments.TryGetValue(NotificationTypeArgumentKey, out notificationType);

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
        AlwaysSendErrorReports
    }

    /// <summary>Which battery notification produced a toast, used by the Disable button.</summary>
    internal enum NotificationType
    {
        /// <summary>Sentinel; never used as an actual toast type.</summary>
        None = 0,

        /// <summary>Critical-threshold toast.</summary>
        Critical,

        /// <summary>Low-threshold toast.</summary>
        Low,

        /// <summary>High-threshold (charging-up) toast.</summary>
        High,

        /// <summary>Full (100%) toast.</summary>
        Full
    }
}
