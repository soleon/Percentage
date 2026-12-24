namespace Percentage.App.Services;

/// <summary>
///     Decides when a battery notification is shown. Every level is shown once, and again only after the
///     battery has clearly left it. A level that was passed on the way to a further one is not shown on
///     the way back.
/// </summary>
internal sealed class NotificationGate
{
    private const int NoChargeLevel = -1;
    private const int NoDropLevel = 101;

    // Further below a level than a plugged-in PC drops between top-ups.
    private const int ClearlyBelowPercent = 10;

    // Further above a level than the percentage flickers while the battery drains.
    private const int ClearlyAbovePercent = 3;

    // The last shown level that the battery has not left yet, and the battery percentage at that time.
    private (BatteryLevel Level, int Percent)? _lastShown;

    // "Charges to" levels up to this percentage need no notification any more.
    private int _shownChargePercent = NoChargeLevel;

    // "Drops to" levels from this percentage up need no notification any more.
    private int _shownDropPercent = NoDropLevel;

    /// <summary>
    ///     Whether to show a notification for the level in <paramref name="decision" /> now. A true result
    ///     is recorded as shown.
    /// </summary>
    public bool ShouldNotify(BatteryDecision decision, bool isPlugged, IReadOnlyList<BatteryLevel> levels)
    {
        var (percent, level) = (decision.Percent, decision.Level);
        if (percent < 0)
        {
            return false;
        }

        // A plugged-in PC can hover just below the level for days, so there it must be clearly below.
        // That happens when the battery drained while the PC slept and was plugged in before it woke.
        if (percent <= _shownChargePercent - (isPlugged ? ClearlyBelowPercent : 1))
        {
            _shownChargePercent = BatteryEvaluator.FindChargeLevel(levels, percent)?.Percent ?? NoChargeLevel;
            _lastShown = null;
        }

        // The battery cannot get clearly above a level near 100%, so there a full battery is enough.
        if (percent >= _shownDropPercent + (decision.IsCharging ? 1 : ClearlyAbovePercent) ||
            (isPlugged && percent == 100 && _shownDropPercent < 100))
        {
            _shownDropPercent = BatteryEvaluator.FindDropLevel(levels, percent)?.Percent ?? NoDropLevel;
            _lastShown = null;
        }

        if (level is not { Notifies: true })
        {
            return false;
        }

        if (level.IsChargingLevel)
        {
            if (level.Percent <= _shownChargePercent)
            {
                return false;
            }

            _shownChargePercent = level.Percent;
        }
        else
        {
            if (level.Percent >= _shownDropPercent)
            {
                return false;
            }

            _shownDropPercent = level.Percent;
        }

        // The user is changing the percentage of the level, and the battery did nothing.
        var isEdited = _lastShown == (level, percent);
        _lastShown = (level, percent);
        return !isEdited;
    }
}
