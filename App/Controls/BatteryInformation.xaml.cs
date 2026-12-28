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
using static Percentage.App.Properties.Settings;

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

        // Until the batteries answer, which can take a moment.
        UpdateDetails([]);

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
        var hasPercent =
            readings.ChargeStatus is not (BatteryChargeStatus.NoSystemBattery or BatteryChargeStatus.Unknown);
        var full = readings.FullChargeCapacityInMilliwattHours;
        var remaining = readings.RemainingCapacityInMilliwattHours;
        var time = readings.ChargeRateInMilliwatts switch
        {
            > 0 and var rate when full is { } f && remaining is { } r => RightToLeftMark + GetReadableTime(
                Strings.Battery_TimeUntilFull, TimeSpan.FromHours(Math.Max(0, f - r) / (double)rate), true),
            < 0 when readings.TimeRemaining is { } left => GetReadableTime(Strings.Battery_TimeRemaining, left, false),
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

        PercentText.Text = hasPercent
            ? ReadableExtensions.GetReadablePercent(readings.BatteryLifePercent, "P0")
            : Strings.Battery_ValueUnknown;
        PercentBar.Value = readings.BatteryLifePercent;
        PercentBar.Visibility = hasPercent ? Visibility.Visible : Visibility.Collapsed;
        StatusText.Text = status;
        _summary =
        [
            new(Strings.Battery_Capacity, PercentText.Text),
            new(Strings.Battery_Status, status),
            new(Strings.Battery_Time, time)
        ];
        TimeText.Text = time ?? _summary[^1].ToString();

        var chargeRate = new Row(Strings.Battery_ChargeRate, readings.ChargeRateInMilliwatts switch
        {
            null => null,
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
                _ => null
            }),
            new(Strings.Battery_PowerSupply, PowerManager.PowerSupplyStatus switch
            {
                PowerSupplyStatus.Adequate => Strings.Battery_PowerSupplySufficient,
                PowerSupplyStatus.Inadequate => Strings.Battery_PowerSupplyTooWeak,
                PowerSupplyStatus.NotPresent => Strings.Battery_ValueDisconnected,
                _ => null
            }),
            new(Strings.Battery_EnergySaver, PowerManager.EnergySaverStatus == EnergySaverStatus.On
                ? Strings.Battery_EnergySaverOn
                : Strings.Battery_EnergySaverOff),
            new(Strings.Battery_LastSleep, Application.Current.GetNotifyIconWindow().LastSleep is { } sleep
                ? RightToLeftMark + ReadableExtensions.GetReadablePercent(-sleep.Percent / 100d, "P0") + " \u00B7 " +
                  ReadableExtensions.GetReadableTimeSpan(sleep.Duration)
                : null)
        ]);

        var health = new Row(Strings.Battery_Health,
            readings.Health is { } fraction ? ReadableExtensions.GetReadablePercent(fraction) : null);
        _capacity.Update(Strings.Battery_GroupCapacity, health.Summary,
        [
            health,
            new(Strings.Battery_EarlierHealth, BatteryHealthHistory.FindEarlier(Default.BatteryHealthHistory,
                readings.DesignCapacityInMilliwattHours, DateOnly.FromDateTime(DateTime.Today)) is { } earlier
                ? RightToLeftMark + ReadableExtensions.GetReadablePercent(earlier.Health) + " \u00B7 " +
                  earlier.Date.ToString(CultureInfo.CurrentCulture)
                : null),
            new(Strings.Battery_TimeWhenFull, readings.TimeWhenFull is { } timeWhenFull
                ? RightToLeftMark + ReadableExtensions.GetReadableTimeSpan(timeWhenFull)
                : null),
            new(Strings.Battery_RemainingChargeCapacity, GetReadableCapacity(remaining)),
            new(Strings.Battery_FullChargeCapacity, GetReadableCapacity(full)),
            new(Strings.Battery_DesignCapacity, GetReadableCapacity(readings.DesignCapacityInMilliwattHours))
        ]);
    }

    /// <summary>Shows one group for each battery, or an unknown battery if there is none.</summary>
    internal void UpdateDetails(List<BatteryDetails> batteries)
    {
        const int firstBattery = 2;
        if (batteries.Count == 0)
        {
            batteries = [new BatteryDetails()];
        }

        for (var i = 0; i < batteries.Count; i++)
        {
            if (_groups.Count == firstBattery + i)
            {
                _groups.Add(new Group(SymbolRegular.Info20));
            }

            var battery = batteries[i];
            var cycleCount = new Row(Strings.Battery_CycleCount,
                battery.CycleCount?.ToString(CultureInfo.CurrentCulture));
            string?[] summary =
            [
                battery.Manufacturer, battery.Model, battery.CycleCount is null ? null : cycleCount.Summary
            ];
            _groups[firstBattery + i].Update(
                batteries.Count == 1
                    ? Strings.Battery_GroupAbout
                    : string.Format(CultureInfo.CurrentCulture, Strings.Battery_GroupNumbered, i + 1),
                string.Join(" \u00B7 ", summary.OfType<string>()), GetRows(battery, cycleCount));
        }

        while (_groups.Count > firstBattery + batteries.Count)
        {
            _groups.RemoveAt(_groups.Count - 1);
        }
    }

    private static Row[] GetRows(BatteryDetails battery, Row cycleCount) =>
    [
        new(Strings.Battery_Chemistry, battery.Chemistry),
        new(Strings.Battery_Manufacturer, battery.Manufacturer),
        new(Strings.Battery_Model, battery.Model),
        new(Strings.Battery_SerialNumber, battery.SerialNumber),
        new(Strings.Battery_ManufactureDate, battery.ManufactureDate is { } date
            ? RightToLeftMark + date.ToString(CultureInfo.CurrentCulture)
            : null),
        cycleCount,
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
        /// <summary>"Unknown" if Windows or the battery does not report it.</summary>
        public string? Value { get; } = Value ?? Strings.Battery_ValueUnknown;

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

        /// <param name="rows">Always the same number of rows.</param>
        public void Update(string title, string summary, Row[] rows)
        {
            (Title, Summary) = (title, summary);

            // Only what changed, so that a screen reader does not lose its place.
            for (var i = 0; i < rows.Length; i++)
            {
                if (i == Rows.Count)
                {
                    Rows.Add(rows[i]);
                }
                else if (Rows[i] != rows[i])
                {
                    Rows[i] = rows[i];
                }
            }
        }
    }
}
