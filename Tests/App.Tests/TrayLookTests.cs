using System.Windows.Media;
using Percentage.App.Extensions;

namespace Percentage.App.Tests;

public sealed class TrayLookTests
{
    private static Color Foreground(BatteryLook? level, bool isCharging, BatteryLevelSettings settings) =>
        ((SolidColorBrush)TrayLook.Resolve(settings, level, isCharging).Foreground).Color;

    [Fact]
    public void A_look_without_its_own_part_uses_the_next_one()
    {
        var settings = BatteryLevelSettings.CreateDefault();
        settings.Global.IsForegroundAuto = false;
        settings.Global.Foreground = "#FF0000FF";
        settings.Charging.Foreground = "#FF00FF00";
        var level = settings.Levels[2];

        Assert.Equal(Colors.Blue, Foreground(null, false, settings));
        Assert.Equal(Colors.Lime, Foreground(null, true, settings));
        Assert.Equal(Colors.Blue, Foreground(level, false, settings));
        Assert.Equal(Colors.Lime, Foreground(level, true, settings));

        (level.UsesGlobalForeground, level.IsForegroundAuto, level.Foreground) = (false, false, "#FFFF0000");
        Assert.Equal(Colors.Red, Foreground(level, true, settings));
        Assert.Same(settings.Global, TrayLook.Resolve(settings, level, true).Font);
    }
}
