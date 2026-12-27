namespace Percentage.App.Services;

/// <summary>
///     Decides which levels with a remaining time apply. The estimate of Windows jumps, so a level starts only after
///     a minute at or below its time, and ends with the charger or at twice its time.
/// </summary>
internal sealed class TimeLevelTracker
{
    private static readonly TimeSpan SteadyTime = TimeSpan.FromMinutes(1);

    // With the minutes, so that a level that the user changes starts again.
    private HashSet<(string Id, int Minutes)> _started = [];
    private Dictionary<(string Id, int Minutes), DateTime> _waiting = [];

    /// <summary>The levels that apply, the shortest time first.</summary>
    public IReadOnlyList<BatteryLevel> Levels { get; private set; } = [];

    /// <summary>Call this with every battery change.</summary>
    /// <param name="remainingTime">Until the battery is empty, or null when Windows does not know it.</param>
    /// <param name="isPlugged">Whether the charger is connected.</param>
    /// <param name="levels">All battery levels.</param>
    /// <param name="now">The current time.</param>
    /// <returns>The level to show a notification for now, or null for none.</returns>
    public BatteryLevel? Update(TimeSpan? remainingTime, bool isPlugged, IEnumerable<BatteryLevel> levels, DateTime now)
    {
        var started = new HashSet<(string, int)>();
        var waiting = new Dictionary<(string, int), DateTime>();
        var current = new List<BatteryLevel>();
        if (!isPlugged)
        {
            foreach (var level in levels.Where(level => level.Kind == BatteryLevelKind.TimeLeft)
                         .OrderBy(level => level.Minutes))
            {
                var key = (level.Id, level.Minutes);
                var minutes = remainingTime?.TotalMinutes;
                var isIn = _started.Contains(key) && !(minutes >= level.Minutes * 2);
                if (!isIn && minutes <= level.Minutes)
                {
                    var since = _waiting.GetValueOrDefault(key, now);
                    isIn = now - since >= SteadyTime;
                    waiting[key] = since;
                }

                if (isIn)
                {
                    started.Add(key);
                    current.Add(level);
                }
            }
        }

        // A longer time that is passed at the same moment needs no notification of its own.
        var shown = current.FirstOrDefault(level => level.Notifies);
        if (shown is not null && _started.Contains((shown.Id, shown.Minutes)))
        {
            shown = null;
        }

        (_started, _waiting, Levels) = (started, waiting, current);
        return shown;
    }
}
