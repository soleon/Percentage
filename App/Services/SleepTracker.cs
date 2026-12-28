namespace Percentage.App.Services;

/// <summary>What the battery lost while the PC was asleep.</summary>
/// <param name="Percent">How many percentage points the battery lost.</param>
/// <param name="Duration">How long the PC was asleep.</param>
internal sealed record SleepUse(int Percent, TimeSpan Duration);

/// <summary>
///     Measures how much the battery loses while the PC sleeps without a charger. Every time is a time span since the PC
///     started, from a clock that nobody can set and that also runs during sleep.
/// </summary>
internal sealed class SleepTracker
{
    // Right after the PC wakes up, Windows can still report the charge from before the sleep.
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(10);

    private (int Percent, bool IsPlugged)? _latest;
    private int _percentBefore;
    private TimeSpan? _start;
    private TimeSpan? _end;

    /// <summary>The last sleep without a charger since the app started, or null if there was none or its loss is not known.</summary>
    public SleepUse? Last { get; private set; }

    /// <summary>Call this when the PC goes to sleep.</summary>
    public void Suspend(TimeSpan now)
    {
        // shortcut: after a sleep that began on the charger, a very short look at the PC can leave the old charge here, so
        // the next loss is too high. Handle it if users report it.
        // Windows can wake up for its own work and go back to sleep. For the user, that is one sleep.
        if (_start is null && _latest is { IsPlugged: false } latest)
        {
            (_percentBefore, _start) = (latest.Percent, now);
        }

        if (_start is not null)
        {
            Last = null;
        }

        _end = null;
    }

    /// <summary>Call this when the user is back, but not when Windows wakes up for its own work.</summary>
    public void Resume(TimeSpan now) => _end ??= now;

    /// <summary>Call this with every battery change.</summary>
    /// <param name="percent">The charge, or a negative number when not known.</param>
    /// <param name="isPlugged">Whether the charger is connected.</param>
    /// <param name="now">The current time.</param>
    /// <returns>What the battery lost, once after each sleep, or null.</returns>
    public SleepUse? Update(int percent, bool isPlugged, TimeSpan now)
    {
        if (percent < 0)
        {
            return null;
        }

        _latest = (percent, isPlugged);
        if (isPlugged && _end is null)
        {
            // The PC was charged while the user was away.
            _start = null;
        }

        if (_start is not { } start || _end is not { } end)
        {
            return null;
        }

        // A charger cannot lower the charge, so a lower value is only more recent than the last one.
        if (!isPlugged || percent < _percentBefore - Last?.Percent)
        {
            // More than before means that the PC was charged in the meantime.
            Last = percent <= _percentBefore ? new SleepUse(_percentBefore - percent, end - start) : null;
            if (!isPlugged && now - end < SettleTime)
            {
                return null;
            }
        }

        _start = null;
        return Last;
    }
}
