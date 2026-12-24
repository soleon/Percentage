using System.Windows;
using static Percentage.App.Services.BatteryNotificationCategory;

namespace Percentage.App.Tests;

public sealed class NotificationGateTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly NotificationGate _gate = new();

    private bool Notify(BatteryNotificationCategory category, int percent, PowerLineStatus line, int minutes = 0) =>
        _gate.ShouldNotify(category, percent, line, 80, Start.AddMinutes(minutes));

    [Fact]
    public void High_is_shown_again_after_the_battery_was_used_below_the_threshold()
    {
        Assert.True(Notify(High, 80, PowerLineStatus.Online));
        Assert.False(Notify(High, 81, PowerLineStatus.Online, 10));
        Assert.False(Notify(None, 50, PowerLineStatus.Offline, 100));
        Assert.True(Notify(High, 80, PowerLineStatus.Online, 200));
    }

    [Fact]
    public void High_is_not_repeated_while_plugged_in_or_when_draining_through_the_threshold()
    {
        Assert.True(Notify(High, 80, PowerLineStatus.Online));
        Assert.False(Notify(None, 79, PowerLineStatus.Online, 10));
        Assert.False(Notify(High, 80, PowerLineStatus.Online, 20));
        Assert.False(Notify(None, 85, PowerLineStatus.Offline, 30));
        Assert.False(Notify(High, 80, PowerLineStatus.Offline, 40));
    }

    [Fact]
    public void Full_is_shown_again_after_the_battery_was_used()
    {
        Assert.True(Notify(Full, 100, PowerLineStatus.Online));
        Assert.False(Notify(Full, 100, PowerLineStatus.Offline, 10));
        Assert.False(Notify(None, 95, PowerLineStatus.Offline, 20));
        Assert.True(Notify(Full, 100, PowerLineStatus.Online, 30));
    }

    [Fact]
    public void High_and_Full_are_not_repeated_by_top_ups_or_on_the_way_down()
    {
        Assert.True(Notify(High, 80, PowerLineStatus.Online));
        Assert.True(Notify(Full, 100, PowerLineStatus.Online, 60));
        Assert.False(Notify(High, 97, PowerLineStatus.Online, 120));
        Assert.False(Notify(Full, 100, PowerLineStatus.Online, 130));
        Assert.False(Notify(None, 90, PowerLineStatus.Offline, 200));
        Assert.False(Notify(High, 80, PowerLineStatus.Offline, 260));
    }

    [Fact]
    public void High_and_Full_are_shown_again_after_the_battery_drained_during_sleep()
    {
        Assert.True(Notify(Full, 100, PowerLineStatus.Online));
        Assert.False(Notify(None, 62, PowerLineStatus.Online, 600));
        Assert.True(Notify(High, 80, PowerLineStatus.Online, 630));
        Assert.True(Notify(Full, 100, PowerLineStatus.Online, 660));
    }

    [Fact]
    public void Low_is_shown_after_the_clock_was_set_back()
    {
        Assert.True(Notify(Low, 20, PowerLineStatus.Offline, 480));
        Assert.True(Notify(Low, 19, PowerLineStatus.Offline));
    }

    [Fact]
    public void High_is_shown_at_a_raised_threshold()
    {
        Assert.True(_gate.ShouldNotify(High, 80, PowerLineStatus.Online, 80, Start));
        Assert.False(_gate.ShouldNotify(None, 85, PowerLineStatus.Online, 90, Start));
        Assert.True(_gate.ShouldNotify(High, 90, PowerLineStatus.Online, 90, Start));
    }

    [Fact]
    public void Critical_interrupts_Low_once_when_the_percentage_flickers()
    {
        Assert.True(Notify(Low, 11, PowerLineStatus.Offline));
        Assert.True(Notify(Critical, 10, PowerLineStatus.Offline, 1));
        Assert.False(Notify(Low, 11, PowerLineStatus.Offline, 2));
        Assert.False(Notify(Critical, 10, PowerLineStatus.Offline, 3));
        Assert.True(Notify(Critical, 9, PowerLineStatus.Offline, 7));
    }

    [Fact]
    public void Low_repeats_only_after_the_reminder_interval()
    {
        Assert.True(Notify(Low, 20, PowerLineStatus.Offline));
        Assert.False(Notify(None, 21, PowerLineStatus.Offline, 1));
        Assert.False(Notify(Low, 20, PowerLineStatus.Offline, 5));
        Assert.True(Notify(Low, 20, PowerLineStatus.Offline, 6));
    }
}
