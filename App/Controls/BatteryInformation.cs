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
///     Details-page control that renders the live battery readout (capacity, charge rate, time
///     remaining, time when full, design / full / remaining capacity, status, health) as a list of
///     <c>KeyValuePair</c> rows. Refreshes (debounced) on battery report changes and on language switches; no
///     dependency properties because every value is computed from
///     <see cref="SystemBatterySource" /> + <c>Battery.AggregateBattery</c>.
/// </summary>
#pragma warning disable CA1001 // _updateSubject is a Subject<bool> whose only Dispose effect is OnCompleted; this control's lifetime is bounded by the host page (DetailsPage).
public class BatteryInformation : KeyValueItemsControl
#pragma warning restore CA1001
{
    private readonly BatteryInformationObservableValue _batteryHealth =
        new(SymbolRegular.BatterySaver20, () => Strings.Battery_Health);

    private readonly BatteryInformationObservableValue _batteryLifePercent =
        new(SymbolRegular.Battery520, () => Strings.Battery_Capacity);

    private readonly BatteryInformationObservableValue _batteryStatus =
        new(SymbolRegular.CommentLightning20, () => Strings.Battery_Status);

    private readonly BatteryInformationObservableValue _batteryTime =
        new(SymbolRegular.Clock20, () => Strings.Battery_Time);

    private readonly BatteryInformationObservableValue _batteryTimeWhenFull =
        new(SymbolRegular.Timer20, () => Strings.Battery_TimeWhenFull);

    private readonly BatteryInformationObservableValue _chargeRate =
        new(SymbolRegular.BatteryCharge20, () => Strings.Battery_ChargeRate);

    private readonly BatteryInformationObservableValue _designCapacity =
        new(SymbolRegular.BatteryCheckmark20, () => Strings.Battery_DesignCapacity);

    private readonly BatteryInformationObservableValue _fullChargeCapacity =
        new(SymbolRegular.Battery1020, () => Strings.Battery_FullChargeCapacity);

    private readonly BatteryInformationObservableValue _powerLineStatus =
        new(SymbolRegular.LineStyle20, () => Strings.Battery_PowerLineStatus);

    private readonly BatteryInformationObservableValue _remainingChargeCapacity =
        new(SymbolRegular.Battery020, () => Strings.Battery_RemainingChargeCapacity);

    private readonly Subject<bool> _updateSubject = new();

    // Battery.AggregateBattery returns a new object on every access; hold one so the
    // ReportUpdated subscription lives as long as this control.
    private readonly Battery _battery = Battery.AggregateBattery;

    static BatteryInformation()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(BatteryInformation),
            new FrameworkPropertyMetadata(typeof(BatteryInformation)));
    }

    /// <summary>
    ///     Wires the control to a debounced 500ms refresh subject driven by
    ///     <see cref="Battery.ReportUpdated" /> plus language-change events, and unsubscribes on
    ///     <see cref="FrameworkElement.Unloaded" />.
    /// </summary>
    public BatteryInformation()
    {
        IDisposable? updateSubscription = null;
        Loaded += (_, _) =>
        {
            // WPF can raise Loaded twice in a row, so drop any earlier subscriptions first.
            Unsubscribe();

            // try/catch so a transient battery/WMI failure surfaces through SetAppError
            // instead of terminating the Rx chain and silently freezing this control.
            updateSubscription = _updateSubject.Throttle(TimeSpan.FromMilliseconds(500))
                .ObserveOn(AsyncOperationManager.SynchronizationContext)
                .Subscribe(_ =>
                {
                    try
                    {
                        Update();
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        App.SetAppError(ex);
                    }
                });

            _updateSubject.OnNext(false);

            // ReportUpdated fires when the battery's charge, current or status changes, which
            // covers every row here (charge rate and capacities change more often than the
            // percentage, so this is finer-grained than the tray icon's PowerManager events).
            _battery.ReportUpdated += OnBatteryReportUpdated;

            // Rebuild row labels and re-run Update() on language switches so both the keys
            // (rendered as headers) and the values (e.g. "Unknown", "Connected") refresh live.
            LocalizationManager.Instance.PropertyChanged += OnLocalizationChanged;

            RebuildItemsSource();
        };

        Unloaded += (_, _) =>
        {
            Unsubscribe();

            // WPF keeps bound KeyValuePair rows in a static table, and each row holds an icon that
            // refers to the whole window. Without this, every closed window stays in memory.
            ItemsSource = null;
        };
        return;

        void Unsubscribe()
        {
            updateSubscription?.Dispose();
            _battery.ReportUpdated -= OnBatteryReportUpdated;
            LocalizationManager.Instance.PropertyChanged -= OnLocalizationChanged;
        }
    }

    private void OnBatteryReportUpdated(Battery sender, object args) => _updateSubject.OnNext(false);

    private void OnLocalizationChanged(object? sender, PropertyChangedEventArgs e)
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            RebuildItemsSource();
            _updateSubject.OnNext(false);
        });
    }

    private void RebuildItemsSource()
    {
        BatteryInformationObservableValue[] ordered =
        [
            _batteryLifePercent,
            _chargeRate,
            _powerLineStatus,
            _batteryTime,
            _batteryTimeWhenFull,
            _designCapacity,
            _fullChargeCapacity,
            _remainingChargeCapacity,
            _batteryStatus,
            _batteryHealth
        ];

        // Not a dictionary: a translation can give two rows the same name, which would drop one of them.
        ItemsSource = Array.ConvertAll(ordered, entry => new KeyValuePair<string, object>(entry.Name, entry));
    }

    /// <summary>
    ///     Pushes through the debounce so callers (e.g. <c>DetailsPage</c>) can force the next
    ///     visible refresh after an external event.
    /// </summary>
    internal void RequestUpdate() => _updateSubject.OnNext(false);

    private void Update()
    {
        var readings = SystemBatterySource.Read();

        _batteryLifePercent.Value = readings.ChargeStatus is BatteryChargeStatus.NoSystemBattery or BatteryChargeStatus.Unknown
            ? Strings.Battery_ValueUnknown
            : ReadableExtensions.GetReadablePercent(readings.BatteryLifePercent);

        var rate = readings.ChargeRateInMilliwatts;
        var full = readings.FullChargeCapacityInMilliwattHours;
        var remaining = readings.RemainingCapacityInMilliwattHours;

        switch (rate)
        {
            case null:
                _batteryTime.Value = _chargeRate.Value = Strings.Battery_ValueUnknown;
                break;
            case 0:
                _batteryTime.Value = Strings.Battery_ValueUnknown;
                _chargeRate.Value = Strings.Battery_ValueNotCharging;
                break;
            default:
                if (rate > 0)
                {
                    _batteryTime.Value = full is { } f && remaining is { } r
                        ? string.Format(CultureInfo.CurrentCulture, Strings.Battery_TimeUntilFull,
                            ReadableExtensions.GetReadableTimeSpan(TimeSpan.FromHours((f - r) / (double)rate.Value)))
                        : Strings.Battery_ValueUnknown;
                }
                else
                {
                    _batteryTime.Value = readings.BatteryLifeRemainingSeconds > 0
                        ? string.Format(CultureInfo.CurrentCulture, Strings.Battery_TimeRemaining,
                            ReadableExtensions.GetReadableTimeSpan(
                                TimeSpan.FromSeconds(readings.BatteryLifeRemainingSeconds)))
                        : Strings.Battery_ValueUnknown;
                }

                _chargeRate.Value = ReadableExtensions.GetReadableChargeRate(rate.Value);
                break;
        }

        // The mark keeps the number in front of "hours" in Arabic and Hebrew.
        _batteryTimeWhenFull.Value = readings.TimeWhenFull is { } timeWhenFull
            ? (CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft ? "\u200F" : null) +
              ReadableExtensions.GetReadableTimeSpan(timeWhenFull)
            : Strings.Battery_ValueUnknown;

        _powerLineStatus.Value = readings.LineStatus switch
        {
            PowerLineStatus.Online => Strings.Battery_ValueConnected,
            PowerLineStatus.Offline => Strings.Battery_ValueDisconnected,
            _ => Strings.Battery_ValueUnknown
        };

        _designCapacity.Value = readings.DesignCapacityInMilliwattHours is { } designCapacity
            ? designCapacity + " mWh"
            : Strings.Battery_ValueUnknown;
        _fullChargeCapacity.Value = full is { } fc ? fc + " mWh" : Strings.Battery_ValueUnknown;
        _remainingChargeCapacity.Value = remaining is { } rc ? rc + " mWh" : Strings.Battery_ValueUnknown;

        _batteryHealth.Value = readings.Health is { } health
            ? ReadableExtensions.GetReadablePercent(health)
            : Strings.Battery_ValueUnknown;

        // Not exposed via BatteryReadings because the evaluator uses BatteryChargeStatus instead;
        // this single direct call is cheap.
        _batteryStatus.Value = Battery.AggregateBattery.GetReport().Status switch
        {
            BatteryStatus.Charging => Strings.Battery_StatusCharging,
            BatteryStatus.Discharging => Strings.Battery_StatusDischarging,
            BatteryStatus.Idle => Strings.Battery_ValueNotCharging,
            _ => Strings.Tray_NoBattery
        };
    }

    // One row. Its value fires its own PropertyChanged, so an update does not rebuild the whole list.
    private sealed class BatteryInformationObservableValue(SymbolRegular symbol, Func<string> nameProvider)
        : NotificationObject
    {
        internal string Name => nameProvider();

        public SymbolIcon SymbolIcon { get; } = new(symbol);

        public string? Value
        {
            get;
            set => SetValue(ref field, value);
        }

        public override string? ToString() => Value;
    }
}
