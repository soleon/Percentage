using System.Globalization;
using System.Text.Json.Serialization;
using Percentage.App.Resources;

namespace Percentage.App.Services;

/// <summary>A battery level that changes the tray icon and can notify the user.</summary>
/// <remarks>The property names are stored in the user's settings, so do not rename them.</remarks>
internal sealed class BatteryLevel : BatteryLook
{
    // The numbers that notifications of version 2.3.0 and older carry, so their Disable button still works.
    public const string CriticalId = "1";
    public const string LowId = "2";
    public const string HighId = "3";
    public const string FullId = "4";

    private bool _isAlarm;
    private bool _isChargingLevel;
    private string? _name;
    private bool _notifies = true;
    private int _percent;

    public required string Id { get; init; }

    /// <summary>The name that the user typed, or nothing for <see cref="DefaultName" />.</summary>
    public string? Name
    {
        get => _name;
        set => SetValue(ref _name, value, nameof(Name), nameof(DisplayName));
    }

    /// <summary>
    ///     <c>true</c> when the level applies at or above <see cref="Percent" /> while plugged in,
    ///     <c>false</c> when it applies at or below it while the battery is not charging.
    /// </summary>
    public bool IsChargingLevel
    {
        get => _isChargingLevel;
        set
        {
            // Not through the property, which looks for a free percentage in the old direction.
            SetValue(ref _percent, Owner?.GetFreePercent(value, _percent, this) ?? _percent, nameof(Percent),
                nameof(Rule));
            SetValue(ref _isChargingLevel, value, nameof(IsChargingLevel), nameof(Rule));
        }
    }

    public int Percent
    {
        get => _percent;
        set
        {
            value = Math.Clamp(value, 0, 100);
            value = Owner?.GetFreePercent(IsChargingLevel, value, this) ?? value;
            SetValue(ref _percent, value, nameof(Percent), nameof(Rule));
        }
    }

    public bool Notifies
    {
        get => _notifies;
        set => SetValue(ref _notifies, value);
    }

    /// <summary>Whether the notification rings and stays on the screen until the user reacts.</summary>
    public bool IsAlarm
    {
        get => _isAlarm;
        set => SetValue(ref _isAlarm, value);
    }

    /// <summary>The settings that this level is part of. They keep every percentage unique.</summary>
    [JsonIgnore]
    public BatteryLevelSettings? Owner { get; set; }

    [JsonIgnore]
    public string DefaultName => Id switch
    {
        CriticalId => Strings.Settings_LevelCritical,
        LowId => Strings.Settings_LevelLow,
        HighId => Strings.Settings_LevelHigh,
        FullId => Strings.Settings_LevelFull,
        _ => Strings.Levels_NewLevel
    };

    [JsonIgnore] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? DefaultName : Name;

    /// <summary>The name of the level, which screen readers read out for its card.</summary>
    public override string ToString() => DisplayName;

    [JsonIgnore]
    public string Rule => string.Format(CultureInfo.CurrentCulture,
        IsChargingLevel ? Strings.Levels_ChargesToRule : Strings.Levels_DropsToRule, Percent);
}
