using System.Windows;

namespace Percentage.App.Services;

/// <summary>
///     Decides when a battery notification is shown. Critical and Low repeat every
///     <see cref="ReminderInterval" /> while they apply, so the user keeps being prodded to plug in.
///     High and Full are shown once, and again only after the battery has been used below their level.
/// </summary>
internal sealed class NotificationGate
{
    internal static readonly TimeSpan ReminderInterval = TimeSpan.FromMinutes(5);

    // Further below a level than a plugged-in PC drops between top-ups.
    private const int ClearlyBelowPercent = 10;

    private (BatteryNotificationCategory Category, DateTime UtcTime) _lastReminder;

    // The highest High or Full level that needs no notification any more; 0 when there is none.
    private int _shownLevel;

    /// <summary>Whether to show <paramref name="category" /> now. A true result is recorded as shown.</summary>
    public bool ShouldNotify(BatteryNotificationCategory category, int percent, PowerLineStatus lineStatus,
        int highThresholdPercent, DateTime utcNow)
    {
        // A plugged-in PC can hover just below the level for days, so there it must be clearly below.
        // That happens when the battery drained while the PC slept and was plugged in before it woke.
        var margin = lineStatus == PowerLineStatus.Offline ? 1 : ClearlyBelowPercent;
        if (percent >= 0 && percent <= _shownLevel - margin)
        {
            _shownLevel = percent < highThresholdPercent ? 0 : highThresholdPercent;
        }

        switch (category)
        {
            case BatteryNotificationCategory.High or BatteryNotificationCategory.Full:
                var level = category == BatteryNotificationCategory.Full ? 100 : highThresholdPercent;
                if (level <= _shownLevel)
                {
                    return false;
                }

                _shownLevel = level;
                return true;
            case BatteryNotificationCategory.Critical or BatteryNotificationCategory.Low:
                // Getting worse is shown at once. Duration() because the clock can be set back.
                var isWorse = category == BatteryNotificationCategory.Critical && _lastReminder.Category != category;
                if (!isWorse && (utcNow - _lastReminder.UtcTime).Duration() <= ReminderInterval)
                {
                    return false;
                }

                _lastReminder = (category, utcNow);
                return true;
            default:
                return false;
        }
    }
}
