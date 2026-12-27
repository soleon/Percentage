namespace Percentage.App.Services;

/// <summary>What a battery level waits for, in the order of the level list.</summary>
public enum BatteryLevelKind
{
    /// <summary>The battery drops to a percentage.</summary>
    DropsTo,

    /// <summary>The remaining time drops to a number of minutes.</summary>
    TimeLeft,

    /// <summary>The battery charges to a percentage.</summary>
    ChargesTo
}
