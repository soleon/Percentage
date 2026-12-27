using System.Windows.Controls;
using Percentage.App.Controls;
using Percentage.App.Resources;

namespace Percentage.App.Tests;

public sealed class BatteryInformationTests
{
    [Fact]
    public void Each_battery_gets_a_group_with_only_the_values_it_reports()
    {
        string none = "", one = "", two = "";
        object? group = null, sameGroup = null;
        var thread = new Thread(() =>
        {
            var control = new BatteryInformation();
            var groups = ((ItemsControl)control.FindName("GroupList")).Items;
            control.UpdateDetails([
                new BatteryDetails { Model = "A1", CycleCount = 312 }, new BatteryDetails(),
                new BatteryDetails { Model = "B2" }
            ]);
            two = control.ToString();
            group = groups[2];
            control.UpdateDetails([new BatteryDetails { Model = "C3" }]);
            one = control.ToString();
            sameGroup = groups[2];
            control.UpdateDetails([]);
            none = control.ToString();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.EndsWith(Lines(Strings.Battery_GroupNumbered.Replace("{0}", "1"), $"{Strings.Battery_Model}: A1",
            $"{Strings.Battery_CycleCount}: 312", "", Strings.Battery_GroupNumbered.Replace("{0}", "2"),
            $"{Strings.Battery_Model}: B2"), two);
        Assert.EndsWith(Lines(Strings.Battery_GroupAbout, $"{Strings.Battery_Model}: C3"), one);
        Assert.DoesNotContain(Strings.Battery_Model, none);

        // A new object would close the group that the user opened.
        Assert.NotNull(group);
        Assert.Same(group, sameGroup);
        Assert.Equal(Strings.Battery_GroupAbout, group.ToString());
    }

    private static string Lines(params string[] lines) =>
        Environment.NewLine + string.Join(Environment.NewLine, lines);
}
