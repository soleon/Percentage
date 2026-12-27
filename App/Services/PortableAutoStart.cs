using System.IO;
using Windows.ApplicationModel;
using Microsoft.Win32;

namespace Percentage.App.Services;

/// <summary>
///     Starts the portable app when the user signs in, with an entry in the user's list of startup programs in the
///     registry. Windows shows it under "Startup apps" in its settings and in Task Manager. The Store version has a
///     <see cref="StartupTask" /> instead.
/// </summary>
internal sealed class PortableAutoStart(RegistryKey userRoot, string exe)
{
    // Every version finds the entry of older ones by this name, so it must not change.
    internal const string EntryName = "Battery Percentage Icon";
    internal const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string ApprovedPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    internal static PortableAutoStart Current { get; } = new(Registry.CurrentUser, Environment.ProcessPath!);

    private readonly string _command = $"\"{exe}\"";

    internal StartupTaskState GetState()
    {
        // The entry can also belong to another copy of the app, such as an older version in another folder.
        if (!_command.Equals(GetCommand(), StringComparison.OrdinalIgnoreCase))
        {
            return StartupTaskState.Disabled;
        }

        // Windows keeps the entry when the user turns it off, and remembers that with an odd first byte here.
        using var approved = userRoot.OpenSubKey(ApprovedPath);
        return approved?.GetValue(EntryName) is byte[] { Length: > 0 } state && state[0] % 2 == 1
            ? StartupTaskState.DisabledByUser
            : StartupTaskState.Enabled;
    }

    /// <summary>
    ///     Adds the entry. Returns <see cref="StartupTaskState.DisabledByUser" /> when the user has turned it off in
    ///     Windows, because only the user should turn it on again there.
    /// </summary>
    internal StartupTaskState Enable()
    {
        using (var run = userRoot.CreateSubKey(RunPath))
        {
            run.SetValue(EntryName, _command);
        }

        return GetState();
    }

    internal void Disable()
    {
        using var run = userRoot.OpenSubKey(RunPath, true);
        run?.DeleteValue(EntryName, false);
    }

    /// <summary>Corrects the entry after the user has moved the exe. An entry for another copy that exists stays.</summary>
    internal void UpdatePath()
    {
        if (GetCommand() is { } command && !File.Exists(command.Trim('"')))
        {
            Enable();
        }
    }

    private string? GetCommand()
    {
        using var run = userRoot.OpenSubKey(RunPath);
        return run?.GetValue(EntryName) as string;
    }
}
