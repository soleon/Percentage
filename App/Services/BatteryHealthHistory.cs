using System.Text.Json;

namespace Percentage.App.Services;

/// <summary>
///     The full charge capacity of the battery in the past year, once a week. It is saved as JSON in the
///     <c>BatteryHealthHistory</c> setting.
/// </summary>
internal static class BatteryHealthHistory
{
    /// <summary>
    ///     Adds the capacity of <paramref name="today" />, unless the last one is less than a week old.
    /// </summary>
    /// <returns>The new history, or the same one when nothing changes.</returns>
    public static string Add(string history, BatteryReadings readings, DateOnly today)
    {
        if (readings.FullChargeCapacityInMilliwattHours is not ({ } full and > 0) ||
            readings.DesignCapacityInMilliwattHours is not ({ } design and > 0))
        {
            return history;
        }

        // An entry from the future comes from a wrong clock and must not stop new ones.
        var entries = Parse(history).ToList();
        if (entries.Exists(entry => entry.Design == design && entry.Date <= today && entry.Date > today.AddDays(-7)))
        {
            return history;
        }

        // Limited by number and not by age, or a wrong clock would delete all entries. 53 weeks are a year.
        entries.Add(new Entry(today, full, design));
        return JsonSerializer.Serialize(entries.OrderBy(entry => entry.Date).TakeLast(53));
    }

    /// <summary>
    ///     Finds the health half a year ago, or the oldest one that is at least four weeks old. Only from a battery
    ///     with the same <paramref name="design" /> capacity, because the user can replace the battery.
    /// </summary>
    public static (double Health, DateOnly Date)? FindEarlier(string history, int? design, DateOnly today)
    {
        var entries = Parse(history).Where(entry => entry.Design == design && entry.Date <= today.AddDays(-28) &&
                                                    entry.Date > today.AddYears(-1)).ToList();
        return (entries.LastOrDefault(entry => entry.Date <= today.AddMonths(-6)) ?? entries.FirstOrDefault()) is
            { } earlier
            ? (Math.Min(1, (double)earlier.Full / earlier.Design), earlier.Date)
            : null;
    }

    private static IEnumerable<Entry> Parse(string history)
    {
        try
        {
            return history.Length == 0 ? [] : JsonSerializer.Deserialize<List<Entry?>>(history)?.OfType<Entry>() ?? [];
        }
        catch (JsonException)
        {
            // From a damaged settings file.
            return [];
        }
    }

    // The names are stored in the settings, so do not rename them.
    private sealed record Entry(DateOnly Date, int Full, int Design);
}
