using System.Text.Json;
using System.Windows;
using Percentage.App.Properties;

namespace Percentage.App.Tests;

public sealed class SettingsFileTests
{
    [Fact]
    public void Exported_settings_are_the_same_after_the_import()
    {
        var levels = BatteryLevelSettings.CreateDefault();
        levels.AddNew().Minutes = 45;
        levels.Levels[0].PowerMode = PowerMode.BestEfficiency;
        levels.Levels[1].SoundFile = @"C:\Windows\Media\Alarm02.wav";
        levels.Levels[1].Blinks = true;
        var source = new Settings
        {
            BatteryDisplay = BatteryDisplay.Both, FloatingWindowBounds = new Rect(1.5, -2, 30, 40),
            FloatingWindowShortcut = "Ctrl+Alt+B", HideAtStartup = true, Language = "de",
            MainWindowSize = new Size(700.5, 900),
            BatteryLevels = levels.ToJson(), SendErrorReports = true, PowerModeChange = "x",
            UpdateMode = UpdateMode.Automatic, AnnouncedVersion = "2.7.0", DownloadedDigest = "sha256:aa",
            BatteryHealthHistory = "[]"
        };

        var target = new Settings { ShowPercentSign = true };
        SettingsFile.Import(SettingsFile.Export(source), target);

        Assert.Equal((BatteryDisplay.Both, new Rect(1.5, -2, 30, 40), "Ctrl+Alt+B", true, "de", false),
            (target.BatteryDisplay, target.FloatingWindowBounds, target.FloatingWindowShortcut, target.HideAtStartup,
                target.Language, target.ShowPercentSign));
        var imported = BatteryLevelSettings.Parse(target.BatteryLevels);
        Assert.Equal((45, PowerMode.BestEfficiency), (imported.Levels[4].Minutes, imported.Levels[0].PowerMode));

        Assert.Equal((@"C:\Windows\Media\Alarm02.wav", "Alarm02", true),
            (imported.Levels[1].SoundFile, imported.Levels[1].SoundName, imported.Levels[1].Blinks));
        Assert.Equal((null, false), (imported.Levels[0].SoundFile, imported.Levels[0].Blinks));

        Assert.Equal(UpdateMode.Automatic, target.UpdateMode);

        // Not from a file: only the user can agree to reports, and the others belong to the other PC.
        Assert.Equal((false, "", "", "", Size.Empty, ""), (target.SendErrorReports, target.PowerModeChange,
            target.AnnouncedVersion, target.DownloadedDigest, target.MainWindowSize, target.BatteryHealthHistory));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{ "Language": "de" }""")]
    [InlineData("""{ "Language": "de", "BatteryLevels": "damaged" }""")]
    [InlineData("""{ "Language": "de", "BatteryLevels": 1 }""")]
    public void Another_file_changes_nothing(string json)
    {
        var settings = new Settings();

        Assert.ThrowsAny<JsonException>(() => SettingsFile.Import(json, settings));
        Assert.Equal("", settings.Language);
    }

    [Fact]
    public void Missing_settings_stay_and_unusable_ones_become_the_default()
    {
        var json = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            [nameof(Settings.BatteryLevels)] = BatteryLevelSettings.CreateDefault().ToJson(),
            [nameof(Settings.BatteryDisplay)] = "Nowhere",
            [nameof(Settings.SendErrorReports)] = "True"
        });
        var settings = new Settings { BatteryDisplay = BatteryDisplay.Both, HideAtStartup = true };

        SettingsFile.Import(json, settings);

        Assert.Equal((App.DefaultBatteryDisplay, true, false),
            (settings.BatteryDisplay, settings.HideAtStartup, settings.SendErrorReports));
    }
}
