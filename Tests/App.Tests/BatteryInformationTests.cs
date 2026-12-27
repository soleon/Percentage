using System.Windows.Controls;
using Percentage.App.Controls;
using Percentage.App.Resources;

namespace Percentage.App.Tests;

public sealed class BatteryInformationTests
{
    [Fact]
    public void Each_battery_gets_a_group_and_unreported_values_are_unknown()
    {
        string none = "", one = "", three = "";
        object? group = null, sameGroup = null;
        var thread = new Thread(() =>
        {
            var control = new BatteryInformation();
            var groups = ((ItemsControl)control.FindName("GroupList")).Items;
            control.UpdateDetails([
                new BatteryDetails { Model = "A1", CycleCount = 312 }, new BatteryDetails(),
                new BatteryDetails { Model = "B2" }
            ]);
            three = control.ToString();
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

        Assert.EndsWith(GetGroup(GetTitle(1), "A1", "312") +
                        GetGroup(GetTitle(2)) +
                        GetGroup(GetTitle(3), "B2"), three);
        Assert.EndsWith(GetGroup(Strings.Battery_GroupAbout, "C3"), one);
        Assert.EndsWith(GetGroup(Strings.Battery_GroupAbout), none);
        Assert.DoesNotContain(GetTitle(1), one);

        // A new object would close the group that the user opened.
        Assert.NotNull(group);
        Assert.Same(group, sameGroup);
        Assert.Equal(Strings.Battery_GroupAbout, group.ToString());
    }

    private static string GetTitle(int number) => Strings.Battery_GroupNumbered.Replace("{0}", $"{number}");

    private static string GetGroup(string title, string? model = null, string? cycleCount = null)
    {
        var unknown = Strings.Battery_ValueUnknown;
        string[] lines =
        [
            "", "", title, $"{Strings.Battery_Chemistry}: {unknown}", $"{Strings.Battery_Manufacturer}: {unknown}",
            $"{Strings.Battery_Model}: {model ?? unknown}", $"{Strings.Battery_SerialNumber}: {unknown}",
            $"{Strings.Battery_ManufactureDate}: {unknown}", $"{Strings.Battery_CycleCount}: {cycleCount ?? unknown}",
            $"{Strings.Battery_Voltage}: {unknown}", $"{Strings.Battery_Temperature}: {unknown}",
            $"{Strings.Battery_LowLevel}: {unknown}", $"{Strings.Battery_CriticalLevel}: {unknown}",
            $"{Strings.Battery_ReservedCapacity}: {unknown}"
        ];
        return string.Join(Environment.NewLine, lines);
    }
}
