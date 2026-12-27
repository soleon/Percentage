using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Percentage.App.Services;

/// <summary>
///     What one battery tells Windows about itself, read with the documented <c>IOCTL_BATTERY_QUERY_...</c>
///     control codes. Everything that the battery does not report is null.
/// </summary>
/// <remarks>
///     Left out: the unique ID, which Microsoft says is not meant to be shown, and the flags and step sizes
///     that only matter to drivers.
/// </remarks>
internal sealed partial class BatteryDetails
{
    // From poclass.h.
    private const int QueryTag = 0x294040;
    private const int QueryInformation = 0x294044;
    private const int QueryStatus = 0x29404C;
    private const uint IsSystemBattery = 0x80000000;
    private const uint IsCapacityRelative = 0x40000000;

    /// <summary>The device interface class of batteries, <c>GUID_DEVICE_BATTERY</c>.</summary>
    private static readonly Guid _batteryInterface = new("72631e54-78a4-11d0-bcf7-00aa00b7b32a");

    public double? Volts { get; init; }
    public double? Celsius { get; init; }
    public uint? CycleCount { get; init; }
    public string? Chemistry { get; init; }
    public string? Manufacturer { get; init; }
    public string? Model { get; init; }
    public string? SerialNumber { get; init; }
    public DateOnly? ManufactureDate { get; init; }
    public uint? LowLevelInMilliwattHours { get; init; }
    public uint? CriticalLevelInMilliwattHours { get; init; }
    public uint? ReservedCapacityInMilliwattHours { get; init; }

    /// <summary>Reads every battery that can run this PC. Can take a moment, so do not call it on the UI thread.</summary>
    public static List<BatteryDetails> ReadAll()
    {
        var batteries = new List<BatteryDetails>();
        if (GetInterfaceListSize(out var length, _batteryInterface, null, 0) != 0)
        {
            return batteries;
        }

        var paths = new char[length];
        if (GetInterfaceList(_batteryInterface, null, paths, length, 0) != 0)
        {
            return batteries;
        }

        foreach (var path in new string(paths).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                using var device = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (Read(device) is { } battery)
                {
                    batteries.Add(battery);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Removed a moment ago, or not readable: the same as a battery that reports nothing.
            }
        }

        return batteries;
    }

    private static unsafe BatteryDetails? Read(SafeFileHandle device)
    {
        // Every battery that is put into the slot gets a new tag. An empty slot has none.
        int noWait = 0, tag = 0;
        if (!DeviceIoControl(device, QueryTag, &noWait, sizeof(int), &tag, sizeof(int), out _, 0) ||
            !Query<Information>(device, tag, 0, out var information) ||
            (information.Capabilities & IsSystemBattery) == 0)
        {
            return null;
        }

        var waitStatus = stackalloc int[] { tag, 0, 0, 0, 0 };
        Status status;
        var hasStatus = DeviceIoControl(device, QueryStatus, waitStatus, 5 * sizeof(int), &status, sizeof(Status),
            out _, 0);
        var isRelative = (information.Capabilities & IsCapacityRelative) != 0;
        return new BatteryDetails
        {
            Volts = hasStatus ? GetNumber(status.Voltage) / 1000d : null,
            Celsius = Query<uint>(device, tag, 2, out var temperature) ? GetCelsius(temperature) : null,
            CycleCount = GetNumber(information.CycleCount),
            Chemistry = GetChemistry(new ReadOnlySpan<byte>(information.Chemistry, 4)),
            Manufacturer = QueryText(device, tag, 6),
            Model = QueryText(device, tag, 4),
            SerialNumber = QueryText(device, tag, 8),
            ManufactureDate = Query<Date>(device, tag, 5, out var date)
                ? GetDate(date.Day, date.Month, date.Year)
                : null,
            // Windows uses these two for its low and critical alarms. Manufacturers call them warning and low.
            LowLevelInMilliwattHours = isRelative ? null : GetNumber(information.DefaultAlert2),
            CriticalLevelInMilliwattHours = isRelative ? null : GetNumber(information.DefaultAlert1),
            ReservedCapacityInMilliwattHours = isRelative ? null : GetNumber(information.CriticalBias)
        };
    }

    /// <summary>Returns null for 0 and for the largest number, which both mean that the battery does not know.</summary>
    internal static uint? GetNumber(uint value) => value is 0 or uint.MaxValue ? null : value;

    internal static double? GetCelsius(uint tenthsOfKelvin) => GetNumber(tenthsOfKelvin) / 10d - 273.15;

    /// <summary>Spells out the letters that batteries use for lithium. Others, such as NiMH, stay as they are.</summary>
    internal static string? GetChemistry(ReadOnlySpan<byte> letters)
    {
        var text = Encoding.ASCII.GetString(letters).Trim('\0', ' ');
        return text.ToUpperInvariant() switch
        {
            "" => null,
            "LION" or "LI-I" => "Li-ion",
            "LIP" or "LIPO" or "LI-P" => "Li-polymer",
            _ => text
        };
    }

    /// <summary>
    ///     Returns null for a date that does not exist, such as day 0, and for years that cannot be right.
    ///     The Saudi calendar would throw for some of those.
    /// </summary>
    internal static DateOnly? GetDate(byte day, byte month, ushort year) =>
        year is >= 1980 and < 2077 && month is > 0 and <= 12 && day > 0 && day <= DateTime.DaysInMonth(year, month)
            ? new DateOnly(year, month, day)
            : null;

    private static unsafe bool Query<T>(SafeFileHandle device, int tag, int level, out T value) where T : unmanaged
    {
        var query = stackalloc int[] { tag, level, 0 };
        fixed (T* output = &value)
        {
            return DeviceIoControl(device, QueryInformation, query, 3 * sizeof(int), output, sizeof(T), out var size,
                0) && size == sizeof(T);
        }
    }

    private static unsafe string? QueryText(SafeFileHandle device, int tag, int level)
    {
        const int maxLength = 256;
        var query = stackalloc int[] { tag, level, 0 };
        var output = stackalloc char[maxLength];
        if (!DeviceIoControl(device, QueryInformation, query, 3 * sizeof(int), output,
                (maxLength - 1) * sizeof(char), out _, 0))
        {
            return null;
        }

        // Some batteries say "Unknown", for example that of a virtual machine.
        var text = new string(output).Trim();
        return text.Length == 0 || text.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ? null : text;
    }

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_List_SizeW",
        StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetInterfaceListSize(out int length, in Guid interfaceClass, string? deviceId,
        int flags);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_ListW",
        StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetInterfaceList(in Guid interfaceClass, string? deviceId, [Out] char[] buffer,
        int length, int flags);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool DeviceIoControl(SafeFileHandle device, int controlCode, void* input,
        int inputSize, void* output, int outputSize, out int size, nint overlapped);

    /// <summary>The Win32 <c>BATTERY_INFORMATION</c> structure.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct Information
    {
        public uint Capabilities;
        public uint Technology;
        public fixed byte Chemistry[4];
        public uint DesignedCapacity;
        public uint FullChargedCapacity;
        public uint DefaultAlert1;
        public uint DefaultAlert2;
        public uint CriticalBias;
        public uint CycleCount;
    }

    /// <summary>The Win32 <c>BATTERY_STATUS</c> structure.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Status
    {
        public uint PowerState;
        public uint Capacity;
        public uint Voltage;
        public int Rate;
    }

    /// <summary>The Win32 <c>BATTERY_MANUFACTURE_DATE</c> structure.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Date
    {
        public byte Day;
        public byte Month;
        public ushort Year;
    }
}
