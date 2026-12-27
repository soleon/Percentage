using System.Text.Json;
using System.Windows.Media;
using Percentage.App.Properties;

namespace Percentage.App.Tests;

public sealed class BatteryLevelSettingsTests
{
    [Fact]
    public void Old_default_settings_give_the_default_levels()
    {
        var settings = BatteryLevelSettings.FromOldSettings(new Settings());

        Assert.Equal([10, 20, 80, 100], settings.Levels.Select(level => level.Percent));
        Assert.All(settings.Levels, level => Assert.True(level.Notifies));
        Assert.Equal(App.DefaultTrayIconFontSize, settings.Global.FontSize);
        Assert.True(settings.Global.IsForegroundAuto);
        var expected = BatteryLevelSettings.CreateDefault();
        Assert.Equal(expected.Levels.Select(level => (level.Id, level.IsChargingLevel, level.UsesGlobalForeground)),
            settings.Levels.Select(level => (level.Id, level.IsChargingLevel, level.UsesGlobalForeground)));
        Assert.False(settings.Charging.UsesGlobalForeground);
        Assert.True(settings.Charging.UsesGlobalBackground);
    }

    [Fact]
    public void Old_custom_settings_are_kept()
    {
        var old = new Settings
        {
            TrayIconFontFamily = new FontFamily("Arial"), TrayIconFontSize = 12, TrayIconFontBold = true,
            TrayIconFontUnderline = true,
            IsAutoBatteryNormalColour = false, BatteryNormalColour = "#FF111111",
            IsAutoBatteryChargingColour = false, BatteryChargingColour = "#FF222222",
            BatteryCriticalNotificationValue = 5, BatteryCriticalNotification = false,
            IsAutoBatteryCriticalColour = true,
            IsAutoBatteryCriticalBackgroundColour = false, BatteryCriticalBackgroundColour = "#FF333333",
            BatteryLowNotificationValue = 25, BatteryHighNotificationValue = 90, BatteryFullNotification = false
        };

        var settings = BatteryLevelSettings.Parse(BatteryLevelSettings.FromOldSettings(old).ToJson());

        var global = settings.Global;
        Assert.Equal(("Arial", 12d, true, true),
            (global.FontFamily, global.FontSize, global.IsFontBold, global.IsFontUnderlined));
        Assert.Equal((false, "#FF111111"), (global.IsForegroundAuto, global.Foreground));
        Assert.Equal((false, "#FF222222"), (settings.Charging.IsForegroundAuto, settings.Charging.Foreground));
        Assert.Equal([(5, false), (25, true), (90, true), (100, false)],
            settings.Levels.Select(level => (level.Percent, level.Notifies)));
        var critical = settings.Levels[0];
        Assert.True(critical.UsesGlobalFont);
        // Automatic, but the global colour is not.
        Assert.Equal((false, true), (critical.UsesGlobalForeground, critical.IsForegroundAuto));
        Assert.Equal((false, false, "#FF333333"),
            (critical.UsesGlobalBackground, critical.IsBackgroundAuto, critical.Background));
    }

    [Fact]
    public void Old_level_that_another_one_hides_is_left_out()
    {
        var settings = BatteryLevelSettings.FromOldSettings(new Settings
        {
            BatteryCriticalNotificationValue = 20, BatteryLowNotificationValue = 20, BatteryHighNotificationValue = 100
        });

        Assert.Equal([BatteryLevel.CriticalId, BatteryLevel.FullId], settings.Levels.Select(level => level.Id));
    }

    [Fact]
    public void Levels_never_have_the_same_direction_and_percentage()
    {
        var settings = BatteryLevelSettings.CreateDefault();
        var added = settings.AddNew();
        Assert.Equal(50, added.Percent);

        added.Percent = 20;
        Assert.Equal(19, added.Percent);

        added.Percent = 80;
        added.IsChargingLevel = true;
        Assert.Equal((true, 79), (added.IsChargingLevel, added.Percent));
    }

    [Fact]
    public void Levels_with_a_time_do_not_share_percentages_with_the_others()
    {
        var settings = BatteryLevelSettings.CreateDefault();
        var (first, second) = (settings.AddNew(), settings.AddNew());
        first.Kind = BatteryLevelKind.TimeLeft;
        second.Kind = BatteryLevelKind.TimeLeft;
        Assert.Equal((30, 25), (first.Minutes, second.Minutes));
        second.Minutes = 60;
        settings.Sort();
        Assert.Equal([10, 20, 30, 60, 80, 100], settings.Levels.Select(level => level.Threshold));

        // Its old percentage is free again.
        Assert.Equal(50, settings.AddNew().Percent);

        first.Kind = BatteryLevelKind.ChargesTo;
        Assert.Equal((0, true, BatteryLevelKind.ChargesTo), (first.Minutes, first.IsChargingLevel, first.Kind));
        second.Kind = BatteryLevelKind.DropsTo;
        Assert.Equal([10, 20, 49, 50], settings.Levels.Where(level => level.Kind == BatteryLevelKind.DropsTo)
            .Select(level => level.Percent).Order());
    }

    [Fact]
    public void Changing_the_direction_ignores_the_levels_of_the_old_one()
    {
        var settings = BatteryLevelSettings.CreateDefault();
        var (low, high, full) = (settings.Levels[1], settings.Levels[2], settings.Levels[3]);
        (settings.Levels[0].Percent, low.Percent, high.Percent, full.Percent) = (49, 50, 48, 50);

        low.IsChargingLevel = true;

        Assert.Equal([48, 49, 50], new[] { low, high, full }.Select(level => level.Percent).Order());
    }

    [Fact]
    public void A_level_can_move_past_others_in_single_steps()
    {
        var settings = BatteryLevelSettings.CreateDefault();
        (settings.Levels[0].Percent, settings.Levels[1].Percent) = (10, 11);
        var moved = settings.AddNew();
        moved.Percent = 9;

        moved.Percent++;
        Assert.Equal(12, moved.Percent);
        moved.Percent--;
        Assert.Equal(9, moved.Percent);
    }

    [Fact]
    public void Levels_are_not_saved_while_the_old_settings_could_not_be_read()
    {
        Settings.Default.RequiresUpgrade = true;

        Assert.False(BatteryLevelSettings.Load());
        Assert.Equal("", Settings.Default.BatteryLevels);
    }

    [Theory]
    [InlineData("damaged")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"Global":{},"Charging":{},"Levels":null}""")]
    [InlineData("""{"Global":null,"Charging":{},"Levels":[]}""")]
    [InlineData("""{"Global":{},"Charging":{},"Levels":[null]}""")]
    public void Damaged_levels_are_reported(string json) =>
        Assert.ThrowsAny<JsonException>(() => BatteryLevelSettings.Parse(json));

    [Fact]
    public void Name_falls_back_to_the_predefined_one()
    {
        var level = BatteryLevelSettings.CreateDefault().Levels[0];
        Assert.Equal(level.DefaultName, level.DisplayName);

        level.Name = "Plug in!";
        Assert.Equal("Plug in!", level.DisplayName);

        level.Name = " ";
        Assert.Equal(level.DefaultName, level.DisplayName);
    }
}
