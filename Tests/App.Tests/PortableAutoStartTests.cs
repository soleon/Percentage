using System.Globalization;
using Windows.ApplicationModel;
using Microsoft.Win32;
using Percentage.App.Localization;
using Percentage.App.Resources;

namespace Percentage.App.Tests;

public sealed class PortableAutoStartTests : IDisposable
{
    private readonly string _path = $@"Software\PercentageTests-{Guid.NewGuid()}";
    private readonly RegistryKey _root;

    public PortableAutoStartTests() => _root = Registry.CurrentUser.CreateSubKey(_path);

    public void Dispose()
    {
        _root.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_path);
    }

    [Fact]
    public void The_switch_adds_and_removes_the_entry()
    {
        var autoStart = new PortableAutoStart(_root, @"C:\My Apps\Percentage.App.x64.exe");
        Assert.Equal(StartupTaskState.Disabled, autoStart.GetState());

        Assert.Equal(StartupTaskState.Enabled, autoStart.Enable());
        Assert.Equal("\"C:\\My Apps\\Percentage.App.x64.exe\"", GetCommand());

        autoStart.Disable();
        Assert.Equal(StartupTaskState.Disabled, autoStart.GetState());
        Assert.Null(GetCommand());
    }

    [Theory]
    [InlineData(2, StartupTaskState.Enabled)]
    [InlineData(6, StartupTaskState.Enabled)]
    [InlineData(1, StartupTaskState.DisabledByUser)]
    [InlineData(3, StartupTaskState.DisabledByUser)]
    public void What_the_user_chose_in_Windows_stays(byte approved, StartupTaskState expected)
    {
        using (var key = _root.CreateSubKey(PortableAutoStart.ApprovedPath))
        {
            key.SetValue("Battery Percentage Icon", new byte[] { approved, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
        }

        Assert.Equal(expected, new PortableAutoStart(_root, @"C:\Percentage.App.x64.exe").Enable());
    }

    [Fact]
    public void Only_an_entry_for_a_missing_exe_gets_the_new_path()
    {
        var existing = Environment.ProcessPath!;
        var moved = new PortableAutoStart(_root, @"C:\New\Percentage.App.x64.exe");

        moved.UpdatePath();
        Assert.Null(GetCommand());

        new PortableAutoStart(_root, existing).Enable();
        moved.UpdatePath();
        Assert.Equal($"\"{existing}\"", GetCommand());
        Assert.Equal(StartupTaskState.Disabled, moved.GetState());

        new PortableAutoStart(_root, @"C:\Missing\Percentage.App.x64.exe").Enable();
        moved.UpdatePath();
        Assert.Equal("\"C:\\New\\Percentage.App.x64.exe\"", GetCommand());
    }

    [Fact]
    public void The_dialog_contains_the_name_that_the_page_replaces_in_every_language() => Assert.All(
        SupportedLanguages.All.Select(language => CultureInfo.GetCultureInfo(language.CultureName)),
        culture => Assert.Contains(Strings.ResourceManager.GetString(nameof(Strings.Main_WindowTitle), culture)!,
            Strings.ResourceManager.GetString(nameof(Strings.Settings_AutoStartDisabledByUserDialogContent), culture)!));

    private string? GetCommand()
    {
        using var run = _root.OpenSubKey(PortableAutoStart.RunPath);
        return run?.GetValue("Battery Percentage Icon") as string;
    }
}
