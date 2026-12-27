namespace Percentage.App.Services;

/// <summary>
///     Decides when the notification of a level with a percentage is shown. Every level is shown once, and
///     again only after the battery has clearly left it. A level that was passed on the way to a further one
///     is not shown on the way back. <see cref="TimeLevelTracker" /> does this for levels with a time.
/// </summary>
internal sealed class NotificationGate
{
    // Further below a "charges to" level than a plugged-in PC drops between top-ups. It can hover just
    // below the level for days.
    private const int ClearlyBelowPercent = 10;

    // Further above a "drops to" level than the percentage flickers while the battery drains.
    private const int ClearlyAbovePercent = 3;

    // The levels that need no notification any more, by ID, with the rule they had at the last battery change.
    private readonly Dictionary<string, (bool IsChargingLevel, int Percent)> _shown = [];

    private int _previousPercent = -1;

    /// <summary>
    ///     Whether to show a notification for the level in <paramref name="decision" /> now. A true result
    ///     is recorded as shown.
    /// </summary>
    public bool ShouldNotify(BatteryDecision decision, bool isPlugged, IReadOnlyList<BatteryLevel> levels)
    {
        var percent = decision.Percent;
        if (percent < 0)
        {
            return false;
        }

        // A reset brings deleted levels back with the same ID.
        foreach (var id in _shown.Keys)
        {
            if (levels.All(level => level.Id != id))
            {
                _shown.Remove(id);
            }
        }

        foreach (var level in levels)
        {
            if (_shown.TryGetValue(level.Id, out var rule) && HasLeft(level, rule))
            {
                _shown.Remove(level.Id);
            }
        }

        _previousPercent = percent;

        if (decision.Level is not { Notifies: true } current || _shown.ContainsKey(current.Id))
        {
            return false;
        }

        foreach (var level in levels)
        {
            if (level.Kind == current.Kind && GetDistance(level, percent) <= 0)
            {
                _shown[level.Id] = (level.IsChargingLevel, level.Percent);
            }
        }

        return true;

        bool HasLeft(BatteryLevel level, (bool, int) rule)
        {
            if (rule != (level.IsChargingLevel, level.Percent))
            {
                // The user changed the level. While the battery stays the same, they may still be moving
                // the slider. After that, the level is like a new one if the battery was outside of it.
                if (percent == _previousPercent)
                {
                    return false;
                }

                _shown[level.Id] = (level.IsChargingLevel, level.Percent);
                if (GetDistance(level, _previousPercent) > 0)
                {
                    return true;
                }
            }

            if (level.IsChargingLevel)
            {
                return GetDistance(level, percent) >= (isPlugged ? ClearlyBelowPercent : 1);
            }

            // The battery cannot get clearly above a level near 100%, so there a full battery is enough.
            return GetDistance(level, percent) >= (decision.IsCharging ? 1 : ClearlyAbovePercent) ||
                   (isPlugged && percent == 100 && level.Percent < 100);
        }
    }

    // How far the battery is outside of the level. Zero or less when it is inside.
    private static int GetDistance(BatteryLevel level, int percent) =>
        level.IsChargingLevel ? level.Percent - percent : percent - level.Percent;
}
