namespace Percentage.App.Tests;

public sealed class TimeLevelTrackerTests
{
    private static readonly DateTime Start = new(2026, 1, 1);
    private readonly BatteryLevel _hour = new() { Id = "a", Minutes = 60 };
    private readonly BatteryLevel _halfHour = new() { Id = "b", Minutes = 30 };
    private readonly BatteryLevel _percent = new() { Id = "c", Percent = 100 };
    private readonly TimeLevelTracker _tracker = new();
    private double _now;

    private string? Update(int? minutesLeft, double after = 1, bool isPlugged = false)
    {
        _now += after;
        return _tracker.Update(minutesLeft is { } minutes ? TimeSpan.FromMinutes(minutes) : null, isPlugged,
            [_hour, _halfHour, _percent], Start.AddMinutes(_now))?.Id;
    }

    [Fact]
    public void A_level_starts_after_a_steady_minute_and_is_shown_once()
    {
        Assert.Null(Update(60));
        Assert.Null(Update(59, 0.5));
        Assert.Empty(_tracker.Levels);
        Assert.Equal("a", Update(58, 0.5));
        Assert.Null(Update(70));
        Assert.Null(Update(null));
        Assert.Null(Update(50));
        Assert.Equal([_hour], _tracker.Levels);

        Assert.Null(Update(30));
        Assert.Equal("b", Update(29));
        Assert.Equal([_halfHour, _hour], _tracker.Levels);
    }

    [Fact]
    public void One_low_estimate_does_nothing()
    {
        Assert.Null(Update(10));
        Assert.Null(Update(200, 0.5));
        Assert.Null(Update(10));
        Assert.Null(Update(null, 0.5));
        Assert.Null(Update(10));
        Assert.Empty(_tracker.Levels);
    }

    [Fact]
    public void Levels_that_are_passed_together_show_only_the_shortest_time()
    {
        Update(20);
        Assert.Equal("b", Update(20));
        Assert.Null(Update(40));
        Assert.Null(Update(20));
    }

    [Fact]
    public void A_shorter_time_without_a_notification_does_not_hide_that_of_a_longer_one()
    {
        _halfHour.Notifies = false;
        Update(20);
        Assert.Equal("a", Update(20));
        Assert.Null(Update(20));
    }

    [Theory]
    [InlineData(120, false)]
    [InlineData(null, true)]
    public void A_level_ends_at_twice_its_time_or_with_the_charger(int? minutesLeft, bool isPlugged)
    {
        Update(50);
        Assert.Equal("a", Update(50));

        Assert.Null(Update(minutesLeft, isPlugged: isPlugged));
        Assert.Empty(_tracker.Levels);
        Assert.Null(Update(50));
        Assert.Equal("a", Update(50));
    }

    [Fact]
    public void A_changed_level_starts_again()
    {
        Update(50);
        Update(50);
        _hour.Minutes = 55;

        Assert.Null(Update(50));
        Assert.Empty(_tracker.Levels);
        Assert.Equal("a", Update(50));
    }
}
