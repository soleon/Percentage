using System.Configuration;
using System.Text.Json;
using Percentage.App.Properties;

namespace Percentage.App.Services;

/// <summary>Turns the settings into a file that the user can keep or take to another PC, and back.</summary>
internal static class SettingsFile
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    // The state of this PC, and the consent to send error reports, which only the user can give.
    private static readonly string[] LeftOut =
    [
        nameof(Settings.RequiresUpgrade), nameof(Settings.PowerModeChange), nameof(Settings.AnnouncedVersion),
        nameof(Settings.DownloadedDigest), nameof(Settings.MainWindowSize), nameof(Settings.BatteryHealthHistory),
        nameof(Settings.SendErrorReports)
    ];

    public static string Export(Settings settings) => JsonSerializer.Serialize(
        GetProperties(settings).ToDictionary(property => property.Name, property =>
        {
            // Reading the setting loads it into the list of values.
            _ = settings[property.Name];
            return settings.PropertyValues[property.Name].SerializedValue as string;
        }), JsonOptions);

    /// <summary>
    ///     Uses the settings from <paramref name="json" />. Settings that it does not have, for example because an
    ///     older version wrote it, stay as they are.
    /// </summary>
    /// <exception cref="JsonException">It is not from <see cref="Export" />. Nothing has changed.</exception>
    public static void Import(string json, Settings settings)
    {
        var values = JsonSerializer.Deserialize<Dictionary<string, string?>>(json) ?? throw new JsonException();
        _ = BatteryLevelSettings.Parse(values.GetValueOrDefault(nameof(Settings.BatteryLevels)) ??
                                       throw new JsonException());
        foreach (var property in GetProperties(settings))
        {
            if (values.TryGetValue(property.Name, out var value))
            {
                // An unusable value becomes the default one.
                settings[property.Name] = new SettingsPropertyValue(property) { SerializedValue = value }.PropertyValue;
            }
        }
    }

    private static IEnumerable<SettingsProperty> GetProperties(Settings settings) => settings.Properties
        .Cast<SettingsProperty>().Where(property => !LeftOut.Contains(property.Name)).OrderBy(property => property.Name);
}
