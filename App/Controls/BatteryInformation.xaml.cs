using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Windows;
using Windows.Devices.Power;
using Windows.System.Power;
using Codify.System.ComponentModel;
using Percentage.App.Extensions;
using Percentage.App.Localization;
using Percentage.App.Resources;
using Percentage.App.Services;
using Wpf.Ui.Controls;

namespace Percentage.App.Controls;

/// <summary>
///     Details-page control that renders the live battery readout: a card with the charge, the status and the
///     remaining time, and groups of rows that open and close. The first two groups are about the whole PC. After
///     them comes one group for each battery, with the <see cref="BatteryDetails" /> that it reports.
///     Refreshes (debounced) on battery report changes and on language switches.
/// </summary>
#pragma warning disable CA1001 // _updateSubject is a Subject<bool> whose only Dispose effect is OnCompleted; this control's lifetime is bounded by the host page (DetailsPage).
internal partial class BatteryInformation
#pragma warning restore CA1001
{
    // Shared by all windows that the user opens one after the other.
    private static Task<List<BatteryDetails>>? _detailsTask;

    // Battery.AggregateBattery returns a new object on every access; hold one so the
    // ReportUpdated subscription lives as long as this control.
    private readonly Battery _battery = Battery.AggregateBattery;

    private readonly Group _power = new(SymbolRegular.Flash20) { IsExpanded = true };
    private readonly Group _capacity = new(SymbolRegular.BatterySaver20) { IsExpanded = true };
    private readonly ObservableCollection<Group> _groups;
    private readonly Subject<bool> _updateSubject = new();
    private Row[] _summary = [];

    /// <summary>
    ///     Wires the control to a debounced 500ms refresh subject driven by
    ///     <see cref="Battery.ReportUpdated" /> plus language-change events, and unsubscribes on
    ///     <see cref="FrameworkElement.Unloaded" />.
    /// </summary>
    public BatteryInformation()
    {
        InitializeComponent();
        GroupList.ItemsSource = _groups = [_power, _capacity];

        IDisposable? updateSubscription = null;
        Loaded += (_, _) =>
        {
            // WPF can raise Loaded twice in a row, so drop any earlier subscriptions first.
            Unsubscribe();

            updateSubscription = _updateSubject.Throttle(TimeSpan.FromMilliseconds(500))
                .ObserveOn(AsyncOperationManager.SynchronizationContext)
                .Select(_ =>
                {
                    Try(Update);

                    // One at a time, so that a battery driver that never answers costs one thread at most.
                    return _detailsTask = _detailsTask is { IsCompleted: false } ? _detailsTask : Task.Run(ReadDetails);
                })
                .Switch()
                .ObserveOn(AsyncOperationManager.SynchronizationContext)
                .Subscribe(details => Try(() => UpdateDetails(details)));

            // At once, so that the page does not open empty.
            Try(Update);
            _updateSubject.OnNext(false);

            // ReportUpdated fires when the battery's charge, current or status changes, which
            // covers the changing rows here (charge rate and capacities change more often than the
            // percentage, so this is finer-grained than the tray icon's PowerManager events).
            // Voltage and temperature have no event of their own; each update reads them again.
            _battery.ReportUpdated += OnChanged;
            PowerManager.EnergySaverStatusChanged += OnChanged;
            PowerManager.PowerSupplyStatusChanged += OnChanged;
            LocalizationManager.Instance.PropertyChanged += OnChanged;
        };
        Unloaded += (_, _) => Unsubscribe();
        return;

        void Unsubscribe()
        {
            updateSubscription?.Dispose();
            _battery.ReportUpdated -= OnChanged;
            PowerManager.EnergySaverStatusChanged -= OnChanged;
            PowerManager.PowerSupplyStatusChanged -= OnChanged;
            LocalizationManager.Instance.PropertyChanged -= OnChanged;
        }
    }

    /// <summary>Keeps a number in front of the words after it in Arabic and Hebrew.</summary>
    private static string? RightToLeftMark => CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft ? "\u200F" : null;

    /// <summary>Returns all rows, also those of closed groups, for the <see cref="CopyButton" />.</summary>
    public override string ToString() => string.Join(Environment.NewLine,
        [.. _summary, .. _groups.SelectMany(group => (object[])["", group.Title, .. group.Rows])]);

    /// <summary>
    ///     Pushes through the debounce so callers (e.g. <c>DetailsPage</c>) can force the next
    ///     visible refresh after an external event.
    /// </summary>
    internal void RequestUpdate() => _updateSubject.OnNext(false);

    private void OnChanged(object? sender, object args) => RequestUpdate();

    // A transient battery failure surfaces through SetAppError instead of ending the updates for good.
    private static void Try(Action update)
    {
        try
        {
            update();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            App.SetAppError(ex);
        }
    }

    private static List<BatteryDetails> ReadDetails()
    {
        List<BatteryDetails> details = [];
        Try(() => details = BatteryDetails.ReadAll());
        return details;
    }

    private void Update()
    {
        var readings = SystemBatterySource.Read();
        var unknown = Strings.Battery_ValueUnknown;
        var hasPercent =
            readings.ChargeStatus is not (BatteryChargeStatus.NoSystemBattery or BatteryChargeStatus.Unknown);
        var full = readings.FullChargeCapacityInMilliwattHours;
        var remaining = readings.RemainingCapacityInMilliwattHours;
        var time = readings.ChargeRateInMilliwatts switch
        {
            > 0 and var rate when full is { } f && remaining is { } r => RightToLeftMark + GetReadableTime(
                Strings.Battery_TimeUntilFull, TimeSpan.FromHours(Math.Max(0, f - r) / (double)rate), true),
            < 0 when readings.BatteryLifeRemainingSeconds > 0 => GetReadableTime(
                Strings.Battery_TimeRemaining, TimeSpan.FromSeconds(readings.BatteryLifeRemainingSeconds), false),
            _ => null
        };

        // Not exposed via BatteryReadings because the evaluator uses BatteryChargeStatus instead;
        // this single direct call is cheap.
        var status = Battery.AggregateBattery.GetReport().Status switch
        {
            BatteryStatus.Charging => Strings.Battery_StatusCharging,
            BatteryStatus.Discharging => Strings.Battery_StatusDischarging,
            BatteryStatus.Idle => Strings.Battery_ValueNotCharging,
            _ => Strings.Tray_NoBattery
        };

        PercentText.Text = hasPercent ? ReadableExtensions.GetReadablePercent(readings.BatteryLifePercent, "P0") : "";
        PercentBar.Value = readings.BatteryLifePercent;
        PercentText.Visibility = PercentBar.Visibility = hasPercent ? Visibility.Visible : Visibility.Collapsed;
        StatusText.Text = status;
        TimeText.Text = time;
        TimeText.Visibility = time is null ? Visibility.Collapsed : Visibility.Visible;
        _summary =
        [
            new(Strings.Battery_Capacity, hasPercent ? PercentText.Text : unknown),
            new(Strings.Battery_Status, status),
            new(Strings.Battery_Time, time ?? unknown)
        ];

        var chargeRate = new Row(Strings.Battery_ChargeRate, readings.ChargeRateInMilliwatts switch
        {
            null => unknown,
            0 => Strings.Battery_ValueNotCharging,
            { } rate => ReadableExtensions.GetReadableChargeRate(rate)
        });
        _power.Update(Strings.Battery_GroupPower, chargeRate.Summary,
        [
            chargeRate,
            new(Strings.Battery_PowerLineStatus, readings.LineStatus switch
            {
                PowerLineStatus.Online => Strings.Battery_ValueConnected,
                PowerLineStatus.Offline => Strings.Battery_ValueDisconnected,
                _ => unknown
            }),
            new(Strings.Battery_PowerSupply, PowerManager.PowerSupplyStatus switch
            {
                PowerSupplyStatus.Adequate => Strings.Battery_PowerSupplySufficient,
                PowerSupplyStatus.Inadequate => Strings.Battery_PowerSupplyTooWeak,
                _ => null
            }),
            new(Strings.Battery_EnergySaver, PowerManager.EnergySaverStatus == EnergySaverStatus.On
                ? Strings.Battery_EnergySaverOn
                : Strings.Battery_EnergySaverOff)
        ]);

        var health = new Row(Strings.Battery_Health,
            readings.Health is { } fraction ? ReadableExtensions.GetReadablePercent(fraction) : unknown);
        _capacity.Update(Strings.Battery_GroupCapacity, health.Summary,
        [
            health,
            new(Strings.Battery_TimeWhenFull, readings.TimeWhenFull is { } timeWhenFull
                ? RightToLeftMark + ReadableExtensions.GetReadableTimeSpan(timeWhenFull)
                : unknown),
            new(Strings.Battery_RemainingChargeCapacity, GetReadableCapacity(remaining) ?? unknown),
            new(Strings.Battery_FullChargeCapacity, GetReadableCapacity(full) ?? unknown),
            new(Strings.Battery_DesignCapacity,
                GetReadableCapacity(readings.DesignCapacityInMilliwattHours) ?? unknown)
        ]);
    }

    /// <summary>Shows one group for each battery. Rows without a value and groups without a row stay hidden.</summary>
    internal void UpdateDetails(List<BatteryDetails> batteries)
    {
        const int firstBattery = 2;
        var reported = batteries.Select(battery => (Battery: battery, Rows: GetRows(battery)))
            .Where(item => item.Rows.Any(row => row.Value is not null))
            .ToList();
        for (var i = 0; i < reported.Count; i++)
        {
            if (_groups.Count == firstBattery + i)
            {
                _groups.Add(new Group(SymbolRegular.Info20));
            }

            var (battery, rows) = reported[i];
            string?[] summary =
            [
                battery.Manufacturer, battery.Model,
                rows.First(row => row.Name == Strings.Battery_CycleCount) is { Value: not null } row ? row.Summary : null
            ];
            _groups[firstBattery + i].Update(
                reported.Count == 1
                    ? Strings.Battery_GroupAbout
                    : string.Format(CultureInfo.CurrentCulture, Strings.Battery_GroupNumbered, i + 1),
                string.Join(" \u00B7 ", summary.OfType<string>()), rows);
        }

        while (_groups.Count > firstBattery + reported.Count)
        {
            _groups.RemoveAt(_groups.Count - 1);
        }
    }

    private static Row[] GetRows(BatteryDetails battery) =>
    [
        new(Strings.Battery_Chemistry, battery.Chemistry),
        new(Strings.Battery_Manufacturer, battery.Manufacturer),
        new(Strings.Battery_Model, battery.Model),
        new(Strings.Battery_SerialNumber, battery.SerialNumber),
        new(Strings.Battery_ManufactureDate, battery.ManufactureDate is { } date
            ? RightToLeftMark + date.ToString(CultureInfo.CurrentCulture)
            : null),
        new(Strings.Battery_CycleCount, battery.CycleCount?.ToString(CultureInfo.CurrentCulture)),
        new(Strings.Battery_Voltage, battery.Volts is { } volts ? $"{volts:0.00} V" : null),
        // Without the Arabic letter mark that .NET adds before a minus sign, because WPF draws it as a box.
        new(Strings.Battery_Temperature, battery.Celsius is { } celsius
            ? $"{celsius:0.0} °C".Replace("\u061C", string.Empty)
            : null),
        new(Strings.Battery_LowLevel, GetReadableCapacity(battery.LowLevelInMilliwattHours)),
        new(Strings.Battery_CriticalLevel, GetReadableCapacity(battery.CriticalLevelInMilliwattHours)),
        new(Strings.Battery_ReservedCapacity, GetReadableCapacity(battery.ReservedCapacityInMilliwattHours))
    ];

    private static string GetReadableTime(string format, TimeSpan time, bool isCharging) =>
        ReadableExtensions.AddEndTime(
            string.Format(CultureInfo.CurrentCulture, format, ReadableExtensions.GetReadableTimeSpan(time)),
            DateTime.Now, time, isCharging, LocalizationManager.RegionalCulture);

    private static string? GetReadableCapacity(long? milliwattHours) =>
        milliwattHours is null ? null : $"{milliwattHours} mWh";

    private sealed record Row(string Name, string? Value)
    {
        /// <summary>The row in one line. The mark keeps a number and its unit together after an Arabic or Hebrew name.</summary>
        public string Summary => $"{Name}: \u200E{Value}";

        public override string ToString() => $"{Name}: {Value}";
    }

    // Stays the same object through all updates, so that it stays open or closed.
    private sealed class Group(SymbolRegular symbol) : NotificationObject
    {
        public SymbolRegular Symbol => symbol;

        public bool IsExpanded
        {
            get;
            set => SetValue(ref field, value);
        }

        public string Title
        {
            get;
            private set => SetValue(ref field, value);
        } = "";

        public string Summary
        {
            get;
            private set => SetValue(ref field, value);
        } = "";

        public ObservableCollection<Row> Rows { get; } = [];

        // Read out by screen readers.
        public override string ToString() => Title;

        public void Update(string title, string summary, IEnumerable<Row> rows)
        {
            (Title, Summary) = (title, summary);

            // Only what changed, so that a screen reader does not lose its place.
            var count = 0;
            foreach (var row in rows.Where(row => row.Value is not null))
            {
                if (count == Rows.Count)
                {
                    Rows.Add(row);
                }
                else if (Rows[count] != row)
                {
                    Rows[count] = row;
                }

                count++;
            }

            while (Rows.Count > count)
            {
                Rows.RemoveAt(count);
            }
        }
    }
}
