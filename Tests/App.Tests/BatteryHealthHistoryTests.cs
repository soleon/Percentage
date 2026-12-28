using System.Windows;

namespace Percentage.App.Tests;

public sealed class BatteryHealthHistoryTests
{
    private static readonly DateOnly Today = new(2026, 12, 28);
    private string _history = "";

    private void Add(int full, DateOnly date, int? design = 50000) => _history = BatteryHealthHistory.Add(_history,
        new BatteryReadings(BatteryChargeStatus.High, PowerLineStatus.Offline, 0.5f, 0, null, full, null, design), date);

    private (double, DateOnly)? Find(int? design = 50000) => BatteryHealthHistory.FindEarlier(_history, design, Today);

    [Fact]
    public void A_year_of_weeks_shows_the_health_half_a_year_ago()
    {
        for (var day = 500; day >= 0; day--)
        {
            Add(40000 + day * 10, Today.AddDays(-day));
        }

        // The entries are a week apart, so the one from half a year ago is at most that much older.
        var (health, date) = Find()!.Value;
        Assert.InRange(date, Today.AddMonths(-6).AddDays(-6), Today.AddMonths(-6));
        Assert.Equal((40000 + (Today.DayNumber - date.DayNumber) * 10) / 50000d, health);
        Assert.InRange(_history.Split("Date").Length - 1, 52, 53);
    }

    [Fact]
    public void The_first_weeks_show_nothing_and_then_the_oldest_entry()
    {
        Add(47000, Today.AddDays(-27));
        Assert.Null(Find());

        _history = "";
        Add(47000, Today.AddDays(-28));
        Add(46000, Today.AddDays(-20));
        Assert.Equal((0.94, Today.AddDays(-28)), Find());
    }

    [Fact]
    public void Another_battery_has_its_own_history()
    {
        Add(30000, Today.AddDays(-100));
        Add(60000, Today.AddDays(-99), 60000);

        Assert.Equal((0.6, Today.AddDays(-100)), Find());
        Assert.Equal((1, Today.AddDays(-99)), Find(60000));
        Assert.Null(Find(70000));
        Assert.Null(Find(null));
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(2)]
    public void A_wrong_clock_does_not_delete_the_history(int years)
    {
        for (var week = 60; week >= 5; week--)
        {
            Add(47000, Today.AddDays(-7 * week));
        }

        var earlier = Find();
        Assert.NotNull(earlier);

        Add(46000, Today.AddYears(years));
        Assert.Equal(earlier, Find());
    }

    [Fact]
    public void Entries_from_a_wrong_clock_do_not_stop_new_ones()
    {
        Add(47000, Today.AddYears(10));
        Add(46000, Today.AddDays(-30));

        Assert.Equal((0.92, Today.AddDays(-30)), Find());
    }

    [Theory]
    [InlineData(0, 50000)]
    [InlineData(50000, 0)]
    [InlineData(50000, null)]
    public void Unusable_capacities_are_not_added(int full, int? design)
    {
        Add(full, Today, design);

        Assert.Equal("", _history);
    }

    [Theory]
    [InlineData("damaged")]
    [InlineData("null")]
    [InlineData("""[{"Date":"yesterday"}]""")]
    [InlineData("[null]")]
    public void A_damaged_history_starts_again(string history)
    {
        _history = history;
        Assert.Null(Find());

        Add(46000, Today.AddDays(-30));
        Assert.Equal((0.92, Today.AddDays(-30)), Find());
    }
}
