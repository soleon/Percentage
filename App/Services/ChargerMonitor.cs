using Windows.System.Power;

namespace Percentage.App.Services;

/// <summary>What happened to the charger.</summary>
internal enum ChargerChange
{
    None,
    Connected,
    Disconnected,

    /// <summary>The charger cannot power the device. Reported once until it is disconnected.</summary>
    TooWeak
}

/// <summary>Watches whether the charger is connected and strong enough.</summary>
internal sealed class ChargerMonitor
{
    // Right after the charger is connected, and for short peaks of use, the battery may still drain.
    private static readonly TimeSpan SteadyTime = TimeSpan.FromMinutes(1);

    // Some batteries report a few milliwatts while they rest.
    private const int DrainingMilliwatts = -1000;

    private bool? _isConnected;
    private bool _isWeakReported;
    private DateTime? _weakSince;

    /// <summary>Call this with every battery change.</summary>
    /// <param name="supply">What Windows says about the charger.</param>
    /// <param name="chargeRateInMilliwatts">Negative while the battery drains.</param>
    /// <param name="reportsWeak">Whether the user wants to know about a weak charger.</param>
    /// <param name="now">The current time.</param>
    public ChargerChange Update(PowerSupplyStatus supply, int? chargeRateInMilliwatts, bool reportsWeak, DateTime now)
    {
        var wasConnected = _isConnected;
        var isConnected = supply != PowerSupplyStatus.NotPresent;
        _isConnected = isConnected;
        _weakSince = isConnected && (supply == PowerSupplyStatus.Inadequate || chargeRateInMilliwatts <= DrainingMilliwatts)
            ? _weakSince ?? now
            : null;
        if (isConnected != wasConnected)
        {
            _isWeakReported = false;
            if (wasConnected is not null)
            {
                return isConnected ? ChargerChange.Connected : ChargerChange.Disconnected;
            }
        }

        if (!reportsWeak || _isWeakReported || !(now - _weakSince >= SteadyTime))
        {
            return ChargerChange.None;
        }

        _isWeakReported = true;
        return ChargerChange.TooWeak;
    }
}
