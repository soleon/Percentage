using System.Configuration;
using System.IO;
using System.Xml.Linq;

namespace Percentage.App.Tests;

public sealed class SettingsMigrationTests : IDisposable
{
    private readonly string _path = Path.GetTempFileName();

    public void Dispose() => File.Delete(_path);

    [Theory]
    [InlineData("missing.config")] // The portable version.
    [InlineData("Percentage.App.dll.config")] // The Store version, which declares the section here too.
    public void DeclareSettingsSection_makes_the_settings_of_the_Store_version_readable(string exeConfig)
    {
        var document = XDocument.Parse("""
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

        App.DeclareSettingsSection(document);
        // Later copies already have the declaration.
        App.DeclareSettingsSection(document);
        document.Save(_path);

        Assert.Equal(exeConfig != "missing.config", File.Exists(Path.Combine(AppContext.BaseDirectory, exeConfig)));
        var configuration = ConfigurationManager.OpenMappedExeConfiguration(new ExeConfigurationFileMap
        {
            ExeConfigFilename = Path.Combine(AppContext.BaseDirectory, exeConfig),
            RoamingUserConfigFilename = _path + ".missing",
            LocalUserConfigFilename = _path
        }, ConfigurationUserLevel.PerUserRoamingAndLocal);
        var section = Assert.IsType<ClientSettingsSection>(
            configuration.GetSection("userSettings/Percentage.App.Properties.Settings"));
        Assert.Equal("de", section.Settings.Get("Language").Value.ValueXml.InnerText);
    }
}
