using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Text.Json;
using Percentage.App.Properties;

namespace Percentage.App.Services;

/// <summary>
///     The global look, the look while charging, and the battery levels. Stored as JSON in the
///     <c>BatteryLevels</c> setting.
/// </summary>
internal sealed class BatteryLevelSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { RespectNullableAnnotations = true };

    private readonly ObservableCollection<BatteryLevel> _levels = [];

    /// <summary>The settings in use.</summary>
    public static BatteryLevelSettings Current { get; private set; } = CreateDefault();

    public required BatteryLook Global { get; init; }

    /// <summary>Changes the global look while the battery is charging.</summary>
    public required BatteryLook Charging { get; init; }

    public required ObservableCollection<BatteryLevel> Levels
    {
        get => _levels;
        init
        {
            foreach (var level in value)
            {
                Add(level ?? throw new JsonException());
            }
        }
    }

    /// <summary>
    ///     Reads the levels, or creates them from the settings of version 2.3.0 and older.
    /// </summary>
    /// <returns>Whether the settings changed and must be saved.</returns>
    public static bool Load()
    {
        var json = Settings.Default.BatteryLevels;
        try
        {
            if (!string.IsNullOrEmpty(json))
            {
                Use(Parse(json));
                return false;
            }

            Use(FromOldSettings(Settings.Default));
            if (Settings.Default.RequiresUpgrade)
            {
                // The old settings could not be read. Saving now would stop the next start from using them.
                return false;
            }
        }
        catch (JsonException e)
        {
            App.SetAppError(e);
            Use(CreateDefault());
        }

        Save();
        return true;
    }

    /// <summary>Replaces all levels and looks with the ones that come with the app.</summary>
    public static void Reset()
    {
        Use(CreateDefault());
        Save();
    }

    public static BatteryLevelSettings Parse(string json) =>
        JsonSerializer.Deserialize<BatteryLevelSettings>(json, JsonOptions) ?? throw new JsonException();

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static BatteryLevelSettings CreateDefault() => new()
    {
        Global = new BatteryLook(),
        Charging = new BatteryLook
        {
            UsesGlobalForeground = false, IsForegroundAuto = false, Foreground = App.DefaultBatteryChargingColour
        },
        Levels =
        [
            new BatteryLevel
            {
                Id = BatteryLevel.CriticalId, Percent = 10,
                UsesGlobalForeground = false, IsForegroundAuto = false, Foreground = App.DefaultBatteryCriticalColour
            },
            new BatteryLevel
            {
                Id = BatteryLevel.LowId, Percent = 20,
                UsesGlobalForeground = false, IsForegroundAuto = false, Foreground = App.DefaultBatteryLowColour
            },
            new BatteryLevel { Id = BatteryLevel.HighId, IsChargingLevel = true, Percent = 80 },
            new BatteryLevel { Id = BatteryLevel.FullId, IsChargingLevel = true, Percent = 100 }
        ]
    };

    /// <summary>Creates the levels from the fixed settings that version 2.3.0 and older used.</summary>
    public static BatteryLevelSettings FromOldSettings(Settings old)
    {
        var result = new BatteryLevelSettings
        {
            Global = new BatteryLook
            {
                FontFamily = old.TrayIconFontFamily?.Source ?? App.DefaultTrayIconFontFamily,
                FontSize = old.TrayIconFontSize,
                IsFontBold = old.TrayIconFontBold,
                IsFontUnderlined = old.TrayIconFontUnderline
            },
            Charging = new BatteryLook(),
            Levels = []
        };
        SetColours(result.Global, old.IsAutoBatteryNormalColour, old.BatteryNormalColour,
            old.IsAutoBatteryNormalBackgroundColour, old.BatteryNormalBackgroundColour);
        SetColours(result.Charging, old.IsAutoBatteryChargingColour, old.BatteryChargingColour,
            old.IsAutoBatteryChargingBackgroundColour, old.BatteryChargingBackgroundColour);

        // The order decides which of two levels with the same percentage stays: the one that hid the other.
        var critical = new BatteryLevel
        {
            Id = BatteryLevel.CriticalId, Percent = old.BatteryCriticalNotificationValue,
            Notifies = old.BatteryCriticalNotification
        };
        SetColours(critical, old.IsAutoBatteryCriticalColour, old.BatteryCriticalColour,
            old.IsAutoBatteryCriticalBackgroundColour, old.BatteryCriticalBackgroundColour);
        result.Add(critical);

        var low = new BatteryLevel
        {
            Id = BatteryLevel.LowId, Percent = old.BatteryLowNotificationValue, Notifies = old.BatteryLowNotification
        };
        SetColours(low, old.IsAutoBatteryLowColour, old.BatteryLowColour,
            old.IsAutoBatteryLowBackgroundColour, old.BatteryLowBackgroundColour);
        result.Add(low);

        result.Add(new BatteryLevel
        {
            Id = BatteryLevel.FullId, IsChargingLevel = true, Percent = 100, Notifies = old.BatteryFullNotification
        });
        result.Add(new BatteryLevel
        {
            Id = BatteryLevel.HighId, IsChargingLevel = true, Percent = old.BatteryHighNotificationValue,
            Notifies = old.BatteryHighNotification
        });
        result.Sort();
        return result;

        // Automatic colours were the same for every level, so they can follow the global look when that
        // one is automatic too.
        void SetColours(BatteryLook look, bool isForegroundAuto, string foreground, bool isBackgroundAuto,
            string background)
        {
            look.IsForegroundAuto = isForegroundAuto;
            look.Foreground = foreground;
            look.UsesGlobalForeground = isForegroundAuto && old.IsAutoBatteryNormalColour;
            look.IsBackgroundAuto = isBackgroundAuto;
            look.Background = background;
            look.UsesGlobalBackground = isBackgroundAuto && old.IsAutoBatteryNormalBackgroundColour;
        }
    }

    /// <summary>Adds a new level near 50% that the user can then change.</summary>
    public BatteryLevel AddNew()
    {
        var level = new BatteryLevel { Id = Guid.NewGuid().ToString("N"), Percent = GetFreeThreshold(BatteryLevelKind.DropsTo, 50) };
        Add(level);
        return level;
    }

    /// <summary>Orders the levels by their kind, then from low to high.</summary>
    public void Sort()
    {
        var sorted = _levels.OrderBy(level => level.Kind).ThenBy(level => level.Threshold).ToList();
        for (var i = 0; i < sorted.Count; i++)
        {
            // Every move saves the settings, even one to the same place.
            if (_levels[i] != sorted[i])
            {
                _levels.Move(_levels.IndexOf(sorted[i]), i);
            }
        }
    }

    /// <summary>
    ///     The closest threshold to <paramref name="wanted" /> that no other level of this kind uses. It lies
    ///     beyond a used one, seen from the current threshold of <paramref name="moved" />, so that the arrow
    ///     keys can move a level past another one.
    /// </summary>
    public int GetFreeThreshold(BatteryLevelKind kind, int wanted, BatteryLevel? moved = null)
    {
        var isMovingUp = wanted > (moved?.Threshold ?? wanted);

        // Every percentage, or every 5 minutes up to 2 hours, like the sliders.
        var all = kind == BatteryLevelKind.TimeLeft
            ? Enumerable.Range(1, 24).Select(step => step * 5)
            : Enumerable.Range(0, 101);
        return all.Where(value => !_levels.Any(level => level != moved && level.Kind == kind &&
                                                        level.Threshold == value))
            .OrderBy(value => isMovingUp ? value < wanted : value > wanted)
            .ThenBy(value => Math.Abs(value - wanted))
            .FirstOrDefault(wanted);
    }

    // Skips a level that could never apply, because another one has the same threshold.
    private void Add(BatteryLevel level)
    {
        if (_levels.Any(other => other.Kind == level.Kind && other.Threshold == level.Threshold))
        {
            return;
        }

        level.Owner = this;
        _levels.Add(level);
    }

    private static void Use(BatteryLevelSettings settings)
    {
        Current = settings;
        settings.Global.PropertyChanged += (_, _) => Save();
        settings.Charging.PropertyChanged += (_, _) => Save();
        foreach (var level in settings.Levels)
        {
            level.PropertyChanged += (_, _) => Save();
        }

        settings.Levels.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Add)
            {
                foreach (BatteryLevel level in e.NewItems!)
                {
                    level.PropertyChanged += (_, _) => Save();
                }
            }

            Save();
        };
    }

    // Changing the setting also writes the settings file and refreshes the tray icon; see NotifyIconWindow.
    private static void Save() => Settings.Default.BatteryLevels = Current.ToJson();
}
