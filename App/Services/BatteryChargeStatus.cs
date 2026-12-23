namespace Percentage.App.Services;

/// <summary>
///     Battery charge status flags, as reported in the <c>BatteryFlag</c> field of the Win32
///     <c>SYSTEM_POWER_STATUS</c> structure.
/// </summary>
[Flags]
internal enum BatteryChargeStatus
{
    /// <summary>More than 66 percent.</summary>
    High = 1,

    /// <summary>Less than 33 percent.</summary>
    Low = 2,

    /// <summary>Less than 5 percent.</summary>
    Critical = 4,

    /// <summary>Charging.</summary>
    Charging = 8,

    /// <summary>The device has no battery.</summary>
    NoSystemBattery = 128,

    /// <summary>Windows cannot read the battery flags.</summary>
    Unknown = 255
}
