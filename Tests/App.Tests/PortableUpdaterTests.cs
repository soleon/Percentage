using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Percentage.App.Tests;

public sealed class PortableUpdaterTests : IDisposable
{
    private static readonly string _appExe = Path.Combine(AppContext.BaseDirectory, "Percentage.App.exe");

    private readonly string _exe;
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("PercentageUpdater");

    public PortableUpdaterTests()
    {
        _exe = Path.Combine(_folder.FullName, "Percentage.App.x64.exe");
        File.WriteAllText(_exe, "old");
        File.WriteAllText(PortableUpdater.GetNewPath(_exe), "new");
    }

    public void Dispose() => _folder.Delete(true);

    [Theory]
    [InlineData(UpdateMode.Off, false, false, false, UpdateStep.None)]
    [InlineData(UpdateMode.Off, true, false, false, UpdateStep.None)]
    [InlineData(UpdateMode.Notify, false, false, true, UpdateStep.Notify)]
    [InlineData(UpdateMode.Notify, false, true, false, UpdateStep.None)]
    [InlineData(UpdateMode.Download, false, false, true, UpdateStep.Download)]
    [InlineData(UpdateMode.Download, true, false, true, UpdateStep.AskToRestart)]
    [InlineData(UpdateMode.Download, true, true, false, UpdateStep.None)]
    [InlineData(UpdateMode.Automatic, false, false, true, UpdateStep.Download)]
    [InlineData(UpdateMode.Automatic, true, false, true, UpdateStep.None)]
    [InlineData(UpdateMode.Automatic, true, false, false, UpdateStep.Install)]
    // A version that failed is not downloaded again.
    [InlineData(UpdateMode.Download, false, true, false, UpdateStep.None)]
    [InlineData(UpdateMode.Automatic, false, true, false, UpdateStep.None)]
    internal void Every_mode_takes_its_next_step(UpdateMode mode, bool isDownloaded, bool isAnnounced,
        bool isInUse, UpdateStep expected) =>
        Assert.Equal(expected, PortableUpdater.GetStep(mode, isDownloaded, isAnnounced, isInUse));

    [Fact]
    public void A_release_has_the_exe_for_this_processor()
    {
        const string json = """
                            {
                              "tag_name": "v2.10.0", "draft": false,
                              "assets": [
                                { "name": "Percentage.App.arm64.exe", "digest": "sha256:aa", "browser_download_url": "https://github.com/arm64.exe" },
                                { "name": "Percentage.App.x64.exe", "digest": "sha256:bb", "browser_download_url": "https://github.com/x64.exe" }
                              ]
                            }
                            """;

        Assert.Equal(new Release(new Version(2, 10, 0), new Uri("https://github.com/arm64.exe"), "sha256:aa"),
            PortableUpdater.ParseRelease(json, Architecture.Arm64));
        Assert.Equal(new Release(new Version(2, 10, 0), new Uri("https://github.com/x64.exe"), "sha256:bb"),
            PortableUpdater.ParseRelease(json, Architecture.X64));
        Assert.Null(PortableUpdater.ParseRelease(json, Architecture.X86));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{ "tag_name": "v3.0.0", "assets": [] }""")]
    [InlineData("""{ "tag_name": "v3.0.0", "assets": [{ "name": "Percentage.App.x64.exe", "digest": null, "browser_download_url": "https://github.com/x64.exe" }] }""")]
    [InlineData("""{ "tag_name": "next", "assets": [{ "name": "Percentage.App.x64.exe", "digest": "sha256:aa", "browser_download_url": "https://github.com/x64.exe" }] }""")]
    [InlineData("""{ "tag_name": "v3.0", "assets": [{ "name": "Percentage.App.x64.exe", "digest": "sha256:aa", "browser_download_url": "https://github.com/x64.exe" }] }""")]
    public void An_unusable_release_does_not_count(string json) =>
        Assert.Null(PortableUpdater.ParseRelease(json, Architecture.X64));

    [Fact]
    public void Released_versions_know_these_names() => Assert.Equal(
        ["--probe", "--updated", "--silent", @"C:\Percentage.App.x64.update.exe", @"C:\Percentage.App.x64.replaced.exe"],
        [
            PortableUpdater.ProbeArgument, PortableUpdater.UpdatedArgument, PortableUpdater.SilentArgument,
            PortableUpdater.GetNewPath(@"C:\Percentage.App.x64.exe"),
            PortableUpdater.GetOldPath(@"C:\Percentage.App.x64.exe")
        ]);

    [Fact]
    public void The_new_exe_gets_the_name_of_the_old_one()
    {
        Assert.True(PortableUpdater.Replace(_exe, () => Assert.Equal("new", File.ReadAllText(_exe))));

        Assert.Equal("old", File.ReadAllText(PortableUpdater.GetOldPath(_exe)));
        Assert.False(File.Exists(PortableUpdater.GetNewPath(_exe)));
    }

    [Fact]
    public void The_old_exe_comes_back_when_the_new_one_does_not_start()
    {
        Assert.False(PortableUpdater.Replace(_exe, () => throw new Win32Exception(4551)));

        Assert.Equal("old", File.ReadAllText(_exe));
    }

    [Fact]
    public void Only_an_update_can_move_a_held_exe()
    {
        PortableUpdater.Hold(_exe);

        Assert.Equal("old", File.ReadAllText(_exe));
        Assert.Throws<IOException>(() => File.Move(_exe, _exe + ".moved"));
        Assert.True(PortableUpdater.Replace(_exe, () => { }));
    }

    [Fact]
    public void An_exe_that_cannot_run_replaces_nothing()
    {
        // Windows refuses to start it.
        Assert.False(PortableUpdater.Install(_exe, GetNewDigest(_exe)));
        Assert.Equal("old", File.ReadAllText(_exe));

        // It starts but ends with an error, as without the right .NET: its dll is missing here.
        File.Copy(_appExe, PortableUpdater.GetNewPath(_exe), true);
        Assert.False(PortableUpdater.Install(_exe, GetNewDigest(_exe), "--probe"));
        Assert.Equal("old", File.ReadAllText(_exe));
    }

    [Fact]
    public void The_app_answers_while_an_older_version_runs_and_then_replaces_it()
    {
        // The exe finds its dll here under every name.
        var exe = Path.Combine(AppContext.BaseDirectory, "UpdaterTest.exe");
        File.WriteAllText(exe, "old");
        File.Copy(_appExe, PortableUpdater.GetNewPath(exe), true);
        using var olderVersion = new Mutex(true, App.Id);
        try
        {
            Assert.False(PortableUpdater.Install(exe, "sha256:00", "--probe"));
            Assert.Equal("old", File.ReadAllText(exe));

            Assert.True(PortableUpdater.Install(exe, GetNewDigest(exe), "--probe"));
            Assert.Equal(File.ReadAllBytes(_appExe), File.ReadAllBytes(exe));
        }
        finally
        {
            foreach (var process in Process.GetProcessesByName("UpdaterTest"))
            {
                process.WaitForExit();
            }

            File.Delete(exe);
            File.Delete(PortableUpdater.GetNewPath(exe));
            File.Delete(PortableUpdater.GetOldPath(exe));
        }
    }

    private static string GetNewDigest(string exe) =>
        "sha256:" + Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(PortableUpdater.GetNewPath(exe))));
}
