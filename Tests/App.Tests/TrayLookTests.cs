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
    public void A_number_with_a_percent_sign_and_100_fit_into_the_icon()
    {
        var result = new List<(string Text, double Width)>();
        var thread = new Thread(() =>
        {
            var look = TrayLook.Resolve(BatteryLevelSettings.CreateDefault(), null, false);
            var textBlock = new TextBlock();
            var container = new Border();
            foreach (var (text, showsNumber, showsPercentSign) in ((string?, bool, bool)[])
                     [(null, true, false), (null, true, true), ("87", false, true), (null, false, true), ("❓", false, true)])
            {
                Settings.Default.ShowFullAsNumber = showsNumber;
                Settings.Default.ShowPercentSign = showsPercentSign;
                look.ApplyTo(textBlock, text);

                // Like the tray icon, which has no parent between two updates. WPF does not measure it then.
                container.Child = textBlock;
                container.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                result.Add((textBlock.Text, Math.Round(textBlock.DesiredSize.Width)));
                container.Child = null;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        const double full = NotifyIconExtensions.IconSize;
        Assert.Equal([("100", full), ("100%", full), ("87%", full), ("\uf5fc", full)], result[..4]);
        Assert.Equal("❓", result[4].Text);
    }
}
