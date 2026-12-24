using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;

namespace Percentage.App.Tests;

public sealed class NotificationGateTests
{
    private const PowerLineStatus Plugged = PowerLineStatus.Online;
    private const PowerLineStatus Battery = PowerLineStatus.Offline;
    private readonly NotificationGate _gate = new();
    private readonly ObservableCollection<BatteryLevel> _levels = BatteryLevelSettings.CreateDefault().Levels;

    // The percentage of the level that is shown, or null for no notification.
    private int? Notify(int percent, PowerLineStatus line, bool isCharging = false)
    {
        var decision = BatteryEvaluator.Evaluate(
            new BatteryReadings(isCharging ? BatteryChargeStatus.Charging : BatteryChargeStatus.High, line,
                percent / 100f, 0, null, null, null, null), _levels, CultureInfo.InvariantCulture);
        return _gate.ShouldNotify(decision, line == Plugged, _levels) ? decision.Level!.Percent : null;
    }

    [Fact]
    public void Charge_level_is_shown_again_after_the_battery_was_used_below_it()
    {
        Assert.Equal(80, Notify(80, Plugged, true));
        Assert.Null(Notify(81, Plugged, true));
        Assert.Null(Notify(79, Battery));
        Assert.Equal(80, Notify(80, Plugged, true));
    }

    [Fact]
    public void Charge_level_is_not_repeated_at_a_charge_limit()
    {
        Assert.Equal(80, Notify(80, Plugged));
        Assert.Null(Notify(79, Plugged));
        Assert.Null(Notify(80, Plugged, true));
    }

    [Fact]
    public void Passed_charge_level_is_not_shown_by_top_ups_or_on_the_way_down()
    {
        Assert.Equal(80, Notify(80, Plugged, true));
        Assert.Equal(100, Notify(100, Plugged));
        Assert.Null(Notify(97, Plugged, true));
        Assert.Null(Notify(100, Plugged));
        Assert.Null(Notify(90, Battery));
        Assert.Null(Notify(91, Plugged, true));
        Assert.Equal(100, Notify(100, Plugged));
    }

    [Fact]
    public void Charge_levels_are_shown_again_after_the_battery_drained_during_sleep()
    {
        Assert.Equal(100, Notify(100, Plugged));
        Assert.Null(Notify(62, Plugged, true));
        Assert.Equal(80, Notify(80, Plugged, true));
        Assert.Equal(100, Notify(100, Plugged));
    }

    [Fact]
    public void Charge_level_is_shown_at_a_raised_percentage()
    {
        Assert.Equal(80, Notify(80, Plugged, true));
        _levels[2].Percent = 90;
        Assert.Null(Notify(85, Plugged, true));
        Assert.Equal(90, Notify(90, Plugged, true));
    }

    [Fact]
    public void Drop_levels_are_shown_once_when_the_percentage_flickers()
    {
        Assert.Equal(20, Notify(20, Battery));
        Assert.Null(Notify(21, Battery));
        Assert.Null(Notify(20, Battery));
        Assert.Equal(10, Notify(10, Battery));
        Assert.Null(Notify(11, Battery));
        Assert.Null(Notify(10, Battery));
        Assert.Null(Notify(3, Battery));
    }

    [Fact]
    public void Drop_level_is_shown_again_after_charging_above_it()
    {
        Assert.Equal(10, Notify(9, Battery));
        Assert.Null(Notify(12, Plugged, true));
        Assert.Null(Notify(12, Battery)); // The higher level was passed before.
        Assert.Equal(10, Notify(10, Battery));
        Assert.Null(Notify(21, Plugged, true));
        Assert.Equal(20, Notify(20, Battery));
    }

    [Fact]
    public void Changing_the_percentage_of_a_shown_level_does_not_show_it_again()
    {
        var level = _levels[1];
        level.Percent = 50;
        Assert.Equal(50, Notify(40, Battery));
        level.Percent = 45;
        Assert.Null(Notify(40, Battery));
        level.Percent = 30;
        Assert.Null(Notify(40, Battery));
        level.Percent = 42;
        Assert.Null(Notify(40, Battery));
        level.Percent = 30;
        Assert.Equal(30, Notify(30, Battery));
    }

    [Fact]
    public void Lowered_level_is_shown_when_the_battery_reaches_it()
    {
        Assert.Equal(20, Notify(15, Battery));
        Assert.Null(Notify(19, Plugged, true));
        _levels[1].Percent = 15;
        Assert.Null(Notify(19, Plugged, true));
        Assert.Null(Notify(17, Battery));
        Assert.Equal(15, Notify(15, Battery));
    }

    [Fact]
    public void Shown_level_can_be_changed_after_the_battery_moved_on()
    {
        Assert.Equal(20, Notify(20, Battery));
        Assert.Null(Notify(18, Battery));
        _levels[1].Percent = 19;
        Assert.Null(Notify(18, Battery));
        Assert.Null(Notify(17, Battery));

        Assert.Equal(80, Notify(80, Plugged, true));
        Assert.Null(Notify(85, Plugged, true));
        _levels[2].Percent = 84;
        Assert.Null(Notify(85, Plugged, true));
        Assert.Null(Notify(86, Plugged, true));
    }

    [Fact]
    public void Raised_level_is_not_shown_again_when_the_percentage_flickers()
    {
        Assert.Equal(20, Notify(20, Battery));
        _levels[1].Percent = 22;
        Assert.Null(Notify(21, Battery));
        Assert.Null(Notify(23, Battery));
        Assert.Null(Notify(22, Battery));
    }

    [Fact]
    public void Level_moved_to_a_charge_limit_is_not_shown_again_by_top_ups()
    {
        _levels[2].Percent = 75;
        Assert.Equal(75, Notify(75, Plugged, true));
        Assert.Null(Notify(80, Plugged));
        _levels[2].Percent = 80;
        Assert.Null(Notify(80, Plugged));
        Assert.Null(Notify(79, Plugged));
        Assert.Null(Notify(80, Plugged, true));
    }

    [Fact]
    public void Deleted_level_that_a_reset_brings_back_is_shown()
    {
        var low = _levels[1];
        Assert.Equal(20, Notify(20, Battery));
        _levels.Remove(low);
        Assert.Null(Notify(60, Plugged, true));
        Assert.Null(Notify(15, Battery));
        _levels.Add(low);
        Assert.Equal(20, Notify(15, Battery));
    }

    [Fact]
    public void Level_with_a_changed_direction_is_shown_in_the_new_one()
    {
        var level = _levels[1];
        level.Percent = 50;
        Assert.Equal(50, Notify(45, Battery));
        level.IsChargingLevel = true;
        Assert.Null(Notify(45, Plugged, true));
        Assert.Null(Notify(46, Plugged, true));
        Assert.Equal(50, Notify(50, Plugged, true));
    }

    [Fact]
    public void New_level_is_shown_in_place_of_a_shown_one()
    {
        Assert.Equal(20, Notify(20, Battery));
        _levels.RemoveAt(1);
        _levels.Add(new BatteryLevel { Id = "new", Percent = 50 });
        Assert.Equal(50, Notify(18, Battery));
        Assert.Null(Notify(17, Battery));
    }

    [Theory]
    [InlineData(99, true)]
    [InlineData(100, false)] // A full battery does not leave this level.
    public void Drop_level_near_full_is_shown_again_after_a_full_charge(int percent, bool isShownAgain)
    {
        (_levels[2].Notifies, _levels[3].Notifies) = (false, false);
        _levels[1].Percent = percent;
        Assert.Equal(percent, Notify(percent, Battery));
        Assert.Null(Notify(98, Battery));
        Assert.Null(Notify(99, Plugged, true));
        Assert.Null(Notify(100, Plugged));
        Assert.Equal(isShownAgain ? percent : null, Notify(percent, Battery));
    }

    [Fact]
    public void Level_without_notification_is_not_shown()
    {
        _levels[1].Notifies = false;
        Assert.Null(Notify(20, Battery));
    }

    [Fact]
    public void Missing_battery_changes_nothing()
    {
        Assert.Equal(20, Notify(20, Battery));
        var unknown = BatteryEvaluator.Evaluate(
            new BatteryReadings(BatteryChargeStatus.Unknown, Battery, 0, 0, null, null, null, null), _levels,
            CultureInfo.InvariantCulture);
        Assert.False(_gate.ShouldNotify(unknown, false, _levels));
        Assert.Null(Notify(20, Battery));
    }
}
