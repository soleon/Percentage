using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Percentage.App.Extensions;
using Percentage.App.Localization;
using Percentage.App.Resources;

namespace Percentage.App.Controls;

/// <summary>
///     About-page control listing app-version + runtime-version + runtime-architecture as
///     <c>KeyValuePair</c> rows. Rebuilt on language change so the localised row labels stay in
///     sync.
/// </summary>
public sealed class ApplicationInformation : ItemsControl
{
    static ApplicationInformation()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(ApplicationInformation),
            new FrameworkPropertyMetadata(typeof(ApplicationInformation)));
    }

    /// <summary>
    ///     Subscribes to <see cref="LocalizationManager" /> while the control is loaded and rebuilds
    ///     the items source on language change.
    /// </summary>
    public ApplicationInformation()
    {
        RebuildItemsSource();

        // Rebuild on Loaded too: the host page may use NavigationCacheMode="Enabled", so the
        // language could have changed while this control was detached and unsubscribed.
        Loaded += (_, _) =>
        {
            // Inside a CardExpander, Loaded is raised twice but Unloaded only once.
            LocalizationManager.Instance.PropertyChanged -= OnLocalizationChanged;
            LocalizationManager.Instance.PropertyChanged += OnLocalizationChanged;
            RebuildItemsSource();
        };
        Unloaded += (_, _) => LocalizationManager.Instance.PropertyChanged -= OnLocalizationChanged;
    }

    /// <summary>Returns the rows as <c>Key: Value</c> lines, for the <see cref="CopyButton" />.</summary>
    public override string ToString() => string.Join(Environment.NewLine,
        ((IEnumerable<KeyValuePair<string, object>>)ItemsSource).Select(pair => $"{pair.Key}: {pair.Value}"));

    private void OnLocalizationChanged(object? sender, PropertyChangedEventArgs e) =>
        _ = Dispatcher.InvokeAsync(RebuildItemsSource);

    private void RebuildItemsSource()
    {
        ItemsSource = new Dictionary<string, object>
        {
            { Strings.AppInfo_Version, VersionExtensions.GetAppVersion() },
            { Strings.AppInfo_RuntimeVersion, RuntimeInformation.FrameworkDescription },
            { Strings.AppInfo_RuntimeArchitecture, RuntimeInformation.RuntimeIdentifier }
        };
    }
}
