using System.Globalization;
using Percentage.App.Resources;

namespace Percentage.App.Extensions;

/// <summary>Localised humanisation helpers for tooltip / notification body text.</summary>
internal static class ReadableExtensions
{
    /// <summary>
    ///     Formats a 0.0 - 1.0 fraction as a localised percentage, without the invisible Arabic letter
    ///     mark (U+061C) that .NET adds in Arabic, because WPF draws it as a box.
    /// </summary>
    internal static string GetReadablePercent(double fraction, string format = "P") =>
        fraction.ToString(format, CultureInfo.CurrentCulture).Replace("\u061C", string.Empty);

    /// <summary>
    ///     Formats a charge rate, without the Arabic letter mark that .NET adds before the minus sign.
    /// </summary>
    internal static string GetReadableChargeRate(int milliwatts) =>
        $"{milliwatts} mW".Replace("\u061C", string.Empty);

    /// <summary>
    ///     Adds when the battery is full or empty, such as "Empty at 18:10", but not when that is a day away or more,
    ///     because the time of day alone would be misleading.
    /// </summary>
    internal static string AddEndTime(string text, DateTime now, TimeSpan remainingTime, bool isCharging,
        CultureInfo clockCulture) =>
        remainingTime.TotalDays >= 1
            ? text
            : $"{text} \u00B7 " + string.Format(CultureInfo.CurrentCulture,
                isCharging ? Strings.Battery_FullAt : Strings.Battery_EmptyAt,
                (now + remainingTime).ToString("t", clockCulture));

    /// <summary>
    ///     Formats a <see cref="TimeSpan" /> as a localised "X hours Y minutes" string. Used by both
    ///     the battery evaluator and the Details page so they speak the same vocabulary.
    /// </summary>
    internal static string GetReadableTimeSpan(TimeSpan timeSpan)
    {
        if (timeSpan.TotalSeconds < 60)
        {
            return Strings.Readable_LessThanOneMinute;
        }

        var hours = (int)timeSpan.TotalHours;
        var minutes = timeSpan.Minutes;
        var culture = CultureInfo.CurrentCulture;

        var hoursPart = hours switch
        {
            0 => null,
            1 => Strings.Readable_HourSingular,
            _ => string.Format(culture, Strings.Readable_HourPlural, hours)
        };

        var minutesPart = minutes switch
        {
            0 => null,
            1 => Strings.Readable_MinuteSingular,
            _ => string.Format(culture, Strings.Readable_MinutePlural, minutes)
        };

        return (hoursPart, minutesPart) switch
        {
            (null, null) => Strings.Readable_LessThanOneMinute,
            (not null, null) => hoursPart,
            (null, not null) => minutesPart,
            _ => $"{hoursPart} {minutesPart}"
        };
    }
}
