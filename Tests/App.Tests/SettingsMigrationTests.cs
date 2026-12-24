using System.Configuration;
using System.IO;

namespace Percentage.App.Tests;

public sealed class SettingsMigrationTests : IDisposable
{
    private readonly string _path = Path.GetTempFileName();

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void DeclareSettingsSection_makes_the_settings_of_the_Store_version_readable()
    {
        File.WriteAllText(_path, """
                                 <?xml version="1.0" encoding="utf-8"?>
                                 <configuration>
                                     <userSettings>
                                         <Percentage.App.Properties.Settings>
                                             <setting name="Language" serializeAs="String">
                                                 <value>de</value>
                                             </setting>
                                         </Percentage.App.Properties.Settings>
                                     </userSettings>
                                 </configuration>
                                 """);

        App.DeclareSettingsSection(_path);
        // Later copies already have the declaration.
        App.DeclareSettingsSection(_path);

        var configuration = ConfigurationManager.OpenMappedExeConfiguration(
            new ExeConfigurationFileMap { ExeConfigFilename = _path }, ConfigurationUserLevel.None);
        var section = Assert.IsType<ClientSettingsSection>(
            configuration.GetSection("userSettings/Percentage.App.Properties.Settings"));
        Assert.Equal("de", section.Settings.Get("Language").Value.ValueXml.InnerText);
    }
}
