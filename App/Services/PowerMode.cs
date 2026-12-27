using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.System.Power;

namespace Percentage.App.Services;

/// <summary>
///     Reads and sets the Windows power mode. Windows keeps one for when the device is plugged in and one
///     for when it runs on battery.
/// </summary>
internal static partial class PowerMode
{
    public static readonly Guid Balanced = Guid.Empty;
    public static readonly Guid BestEfficiency = new("961cc777-2547-4f9d-8174-7d86181b8a7a");
    public static readonly Guid BestPerformance = new("ded574b5-45a0-4f42-8737-46345c09c238");

    private static readonly Guid _noSubgroup = new("fea3413e-7e05-4911-9a71-700331f1c294");
    private static readonly Guid _planType = new("245d8541-3943-4422-b025-13a784f679b7");

    /// <summary>Which of the two power modes applies now.</summary>
    public static bool IsOnBattery => PowerManager.PowerSupplyStatus == PowerSupplyStatus.NotPresent;

    /// <summary>Returns the power mode that the user chose, or null when power modes do not work on this PC.</summary>
    public static Guid? Get(bool isOnBattery)
    {
        if (!IsPlanBalanced())
        {
            return null;
        }

        try
        {
            var error = isOnBattery
                ? PowerGetUserConfiguredDCPowerMode(out var mode)
                : PowerGetUserConfiguredACPowerMode(out mode);
            return error == 0 ? mode : null;
        }
        catch (EntryPointNotFoundException)
        {
            // The Windows SDK declares these functions only from NTDDI_WIN11_GA on, which is newer than Windows 11 22H2.
            return null;
        }
    }

    /// <exception cref="Win32Exception">Windows did not accept the power mode.</exception>
    public static void Set(bool isOnBattery, Guid mode)
    {
        var error = isOnBattery
            ? PowerSetUserConfiguredDCPowerMode(mode)
            : PowerSetUserConfiguredACPowerMode(mode);
        if (error != 0)
        {
            throw new Win32Exception(error);
        }
    }

    /// <summary>
    ///     Returns whether the power plan is "Balanced" or based on it. With other plans, such as "High
    ///     performance", Windows accepts a power mode without an error but ignores it.
    /// </summary>
    private static bool IsPlanBalanced()
    {
        const int balanced = 2;
        if (PowerGetActiveScheme(0, out var plan) != 0)
        {
            return false;
        }

        try
        {
            return PowerReadACValueIndex(0, plan, _noSubgroup, _planType, out var type) == 0 && type == balanced;
        }
        finally
        {
            Marshal.FreeHGlobal(plan);
        }
    }

    [LibraryImport("powrprof.dll")]
    private static partial int PowerGetActiveScheme(nint rootKey, out nint plan);

    [LibraryImport("powrprof.dll")]
    private static partial int PowerGetUserConfiguredACPowerMode(out Guid mode);

    [LibraryImport("powrprof.dll")]
    private static partial int PowerGetUserConfiguredDCPowerMode(out Guid mode);

    [LibraryImport("powrprof.dll")]
    private static partial int PowerReadACValueIndex(nint rootKey, nint plan, in Guid subgroup, in Guid setting,
        out int value);

    [LibraryImport("powrprof.dll")]
    private static partial int PowerSetUserConfiguredACPowerMode(in Guid mode);

    [LibraryImport("powrprof.dll")]
    private static partial int PowerSetUserConfiguredDCPowerMode(in Guid mode);
}
