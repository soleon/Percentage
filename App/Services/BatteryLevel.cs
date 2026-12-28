using System.Globalization;
using System.IO;
using System.Text.Json.Serialization;
using Percentage.App.Extensions;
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

    private bool _blinks;
    private bool _isAlarm;
    private bool _isChargingLevel;
    private int _minutes;
    private string? _name;
    private bool _notifies = true;
    private int _percent;
    private Guid? _powerMode;
    private string? _soundFile;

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
            SetValue(ref _percent, Owner?.GetFreeThreshold(
                    value ? BatteryLevelKind.ChargesTo : BatteryLevelKind.DropsTo, _percent, this) ?? _percent,
                nameof(Percent), nameof(Rule));
            SetValue(ref _isChargingLevel, value, nameof(IsChargingLevel), nameof(Rule));
        }
    }

    public int Percent
    {
        get => _percent;
        set
        {
            value = Math.Clamp(value, 0, 100);
            value = Owner?.GetFreeThreshold(Kind, value, this) ?? value;
            SetValue(ref _percent, value, nameof(Percent), nameof(Rule));
        }
    }

    /// <summary>
    ///     The level applies when the battery lasts at most this many minutes. 0 for a level with a percentage.
    /// </summary>
    public int Minutes
    {
        get => _minutes;
        set => SetValue(ref _minutes,
            value <= 0 ? 0 : Owner?.GetFreeThreshold(BatteryLevelKind.TimeLeft, value, this) ?? value,
            nameof(Minutes), nameof(Rule));
    }

    [JsonIgnore]
    public BatteryLevelKind Kind
    {
        get => Minutes > 0 ? BatteryLevelKind.TimeLeft
            : IsChargingLevel ? BatteryLevelKind.ChargesTo : BatteryLevelKind.DropsTo;
        set
        {
            const int newLevelMinutes = 30;
            IsChargingLevel = value == BatteryLevelKind.ChargesTo;
            Minutes = value == BatteryLevelKind.TimeLeft ? newLevelMinutes : 0;
            OnPropertyChanged();
        }
    }

    /// <summary>The number that the level waits for: minutes or a percentage.</summary>
    [JsonIgnore]
    public int Threshold => Minutes > 0 ? Minutes : Percent;

    /// <summary>The Windows power mode while the level applies, or <c>null</c> to leave it alone.</summary>
    public Guid? PowerMode
    {
        get => _powerMode;
        set => SetValue(ref _powerMode, value);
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

    /// <summary>
    ///     The path of the WAV file that the notification plays, or <c>null</c> for the sound of Windows.
    /// </summary>
    public string? SoundFile
    {
        get => _soundFile;
        set => SetValue(ref _soundFile, value, nameof(SoundFile), nameof(SoundName));
    }

    [JsonIgnore] public string? SoundName => Path.GetFileNameWithoutExtension(SoundFile);

    /// <summary>Whether the tray icon and the floating window blink while the level applies.</summary>
    public bool Blinks
    {
        get => _blinks;
        set => SetValue(ref _blinks, value);
    }

    /// <summary>The settings that this level is part of. They keep every threshold unique.</summary>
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
    public string Rule => Kind switch
    {
        BatteryLevelKind.TimeLeft => string.Format(CultureInfo.CurrentCulture,
            Strings.Tray_DischargingBodyTimeRemaining,
            ReadableExtensions.GetReadableTimeSpan(TimeSpan.FromMinutes(Minutes))),
        BatteryLevelKind.ChargesTo => string.Format(CultureInfo.CurrentCulture, Strings.Levels_ChargesToRule, Percent),
        _ => string.Format(CultureInfo.CurrentCulture, Strings.Levels_DropsToRule, Percent)
    };
}
