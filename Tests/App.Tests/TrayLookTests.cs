using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Percentage.App.Extensions;
using Percentage.App.Properties;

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

    [Fact]
    public void A_full_battery_is_a_symbol_or_a_number_that_fits_into_the_icon()
    {
        var result = new List<(string Text, double Width)>();
        var thread = new Thread(() =>
        {
            var look = TrayLook.Resolve(BatteryLevelSettings.CreateDefault(), null, false);
            var textBlock = new TextBlock();
            foreach (var showsNumber in (bool[])[true, false])
            {
                Settings.Default.ShowFullAsNumber = showsNumber;
                look.ApplyTo(textBlock, null);
                textBlock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                result.Add((textBlock.Text, Math.Round(textBlock.DesiredSize.Width)));
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Equal([("100", NotifyIconExtensions.IconSize), ("\uf5fc", NotifyIconExtensions.IconSize)], result);
    }
}
