using System.Configuration;
using System.IO;
using System.Runtime.ExceptionServices;
using Percentage.App.Properties;

namespace Percentage.App.Tests;

// Not at the same time as other tests, because they read the same settings file.
[CollectionDefinition(nameof(SettingsSaveTests), DisableParallelization = true)]
[Collection(nameof(SettingsSaveTests))]
public sealed class SettingsSaveTests
{
    [Fact]
    public void A_failed_save_names_the_cause_and_the_next_one_writes_all_settings_again()
    {
        var path = ConfigurationManager.OpenExeConfiguration(ConfigurationUserLevel.PerUserRoamingAndLocal).FilePath;
        try
        {
            var settings = new Settings { Language = "de" };
            settings.Save();

            // Another program reads the file, so that Windows cannot replace it.
            settings.HideAtStartup = true;
            var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            AppDomain.CurrentDomain.FirstChanceException += RemoveFile;
            var error = Record.Exception(settings.Save);
            AppDomain.CurrentDomain.FirstChanceException -= RemoveFile;
            reader.Dispose();

            Assert.IsType<ConfigurationErrorsException>(error);
            Assert.Contains("0x80070020", error.Message);
            Assert.False(File.Exists(path));
            settings.Save();

            var saved = new Settings();
            Assert.Equal("de", saved.Language);
            Assert.True(saved.HideAtStartup);

            // Windows can remove the file when it fails to replace it. .NET tries for 10 seconds while it exists.
            void RemoveFile(object? sender, FirstChanceExceptionEventArgs e)
            {
                if (e.Exception is IOException && reader.CanRead)
                {
                    reader.Dispose();
                    File.Delete(path);
                }
            }
        }
        finally
        {
            File.Delete(path);
        }
    }
}
