using System.Globalization;
using Percentage.App.Extensions;
using Percentage.App.Localization;
using Percentage.App.Resources;

namespace Percentage.App.Tests;

public sealed class ReadableExtensionsTests
{
    [Fact]
    public void GetReadableTimeSpan_counts_days_as_hours() =>
        Assert.StartsWith("33 ", ReadableExtensions.GetReadableTimeSpan(TimeSpan.FromHours(33)));

    [Fact]
    public void Percentages_and_charge_rates_leave_out_the_Arabic_letter_mark()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar");
            Assert.DoesNotContain('\u061C', ReadableExtensions.GetReadablePercent(0.8));
            Assert.DoesNotContain('\u061C', ReadableExtensions.GetReadableChargeRate(-8000));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void Battery_status_and_health_have_different_names_in_every_language() =>
        Assert.All(SupportedLanguages.All, language =>
        {
            var culture = CultureInfo.GetCultureInfo(language.CultureName);
            Assert.NotEqual(
                Strings.ResourceManager.GetString(nameof(Strings.Battery_Status), culture),
                Strings.ResourceManager.GetString(nameof(Strings.Battery_Health), culture));
        });
}
