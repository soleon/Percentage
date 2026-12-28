namespace Percentage.App.Tests;

public sealed class SleepTrackerTests
{
    private readonly SleepTracker _tracker = new();
    private TimeSpan _now = TimeSpan.FromDays(1);

    private SleepUse? Update(int percent, bool isPlugged = false, double seconds = 0) =>
        _tracker.Update(percent, isPlugged, _now += TimeSpan.FromSeconds(seconds));

    private void Sleep(double hours = 7)
    {
        _tracker.Suspend(_now);
        _tracker.Resume(_now += TimeSpan.FromHours(hours));
    }

    [Fact]
    public void The_loss_is_reported_once_when_the_charge_is_up_to_date()
    {
        Update(80);
        Sleep();

        // The charge from before the sleep.
        Assert.Null(Update(80, seconds: 1));
        Assert.Equal(new SleepUse(0, TimeSpan.FromHours(7)), _tracker.Last);

        var expected = new SleepUse(12, TimeSpan.FromHours(7));
        Assert.Equal(expected, Update(68, seconds: 10));
        Assert.Null(Update(60, seconds: 60));
        Assert.Equal(expected, _tracker.Last);

        // A sleep with the charger does not count.
        Update(60, true);
        Sleep();
        Assert.Equal(expected, _tracker.Last);
    }

    [Fact]
    public void Waking_up_without_the_user_does_not_end_the_sleep()
    {
        Update(80);
        _tracker.Suspend(_now);
        Assert.Null(Update(75, seconds: 3600));
        _tracker.Suspend(_now);
        Assert.Null(Update(70, seconds: 3600));
        _tracker.Resume(_now);

        Assert.Equal(new SleepUse(11, TimeSpan.FromHours(2)), Update(69, seconds: 10));
    }

    [Fact]
    public void Waking_up_without_the_user_after_a_short_look_does_not_end_the_sleep()
    {
        Update(80);
        Sleep(1);
        Update(79, seconds: 1);
        _tracker.Suspend(_now);

        Assert.Null(Update(74, seconds: 3600));
    }

    [Fact]
    public void A_charger_that_is_connected_right_after_the_sleep_does_not_hide_the_loss()
    {
        Update(80);
        Sleep();
        Update(70, seconds: 1);

        Assert.Equal(new SleepUse(10, TimeSpan.FromHours(7)), Update(70, true, 3));
    }

    [Fact]
    public void A_charge_during_the_sleep_that_shows_late_leaves_no_loss_of_zero()
    {
        Update(50);
        Sleep(8);
        Assert.Null(Update(50, seconds: 1));
        Assert.Null(Update(95, seconds: 2));
        Assert.Null(_tracker.Last);
        Assert.Null(Update(94, seconds: 60));
    }

    [Fact]
    public void An_older_sleep_does_not_stay_the_last_one()
    {
        Update(90);
        Sleep(1);
        Assert.NotNull(Update(87, seconds: 10));

        // The charger is connected before the lid opens, so this loss is not known.
        Sleep();
        Assert.Null(Update(62, true, 1));
        Assert.Null(_tracker.Last);
    }

    [Theory]
    [InlineData(80)]
    [InlineData(70)]
    public void A_short_look_at_the_PC_does_not_leave_a_loss_for_the_next_sleep(int percentAtTheLook)
    {
        Update(80);
        Sleep();
        Update(percentAtTheLook, seconds: 1);
        Sleep(5);

        Assert.Null(Update(95, true, 1));
        Assert.Null(_tracker.Last);
    }

    [Fact]
    public void The_charge_that_comes_with_the_charger_can_be_the_first_one_that_is_up_to_date()
    {
        Update(80);
        Sleep();
        Update(80, seconds: 1);

        var expected = new SleepUse(11, TimeSpan.FromHours(7));
        Assert.Equal(expected, Update(69, true, 2));
        Assert.Null(Update(70, true, 60));
        Assert.Equal(expected, _tracker.Last);
    }

    [Theory]
    [InlineData(true, false, 70)]
    [InlineData(false, true, 90)]
    [InlineData(false, false, 90)]
    public void A_sleep_with_a_charger_is_left_out(bool isPluggedBefore, bool isPluggedAfter, int percentAfter)
    {
        Update(80, isPluggedBefore);
        Sleep();

        Assert.Null(Update(percentAfter, isPluggedAfter, 20));
        Assert.Null(_tracker.Last);

        // The next one counts again.
        Update(80);
        Sleep(1);
        Assert.Equal(new SleepUse(3, TimeSpan.FromHours(1)), Update(77, seconds: 20));
    }

    [Fact]
    public void A_sleep_in_which_the_PC_was_charged_is_left_out()
    {
        Update(50);
        _tracker.Suspend(_now);
        Update(90, true, 3600);
        Update(90, seconds: 60);
        _tracker.Resume(_now += TimeSpan.FromHours(8));

        Assert.Null(Update(48, seconds: 20));
        Assert.Null(_tracker.Last);
    }

    [Fact]
    public void A_sleep_does_not_repeat_the_loss_of_the_one_before()
    {
        Update(80);
        Sleep();
        Assert.Null(Update(70, seconds: 1));

        // Back to sleep before the loss is final, and charged there.
        _tracker.Suspend(_now);
        Update(90, true, 3600);
        _tracker.Resume(_now);

        Update(90, seconds: 60);
        Sleep(1);
        Assert.Null(Update(88, true, 1));
    }

    [Fact]
    public void Without_a_battery_there_is_nothing_to_measure()
    {
        Update(-1);
        Sleep();

        Assert.Null(Update(-1, seconds: 20));
        Assert.Null(_tracker.Last);
    }
}
