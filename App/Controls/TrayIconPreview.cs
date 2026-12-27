using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Percentage.App.Extensions;
using Percentage.App.Services;
using static Percentage.App.Properties.Settings;

namespace Percentage.App.Controls;

/// <summary>Shows the tray icon, at twice its size, in the <see cref="BatteryLook" /> of its data context.</summary>
internal sealed class TrayIconPreview : Border
{
    private readonly Border _icon = new()
    {
        Width = 16, Height = 16, ClipToBounds = true, CornerRadius = NotifyIconExtensions.IconCornerRadius
    };

    private readonly TextBlock _textBlock = new() { HorizontalAlignment = HorizontalAlignment.Center };

    public TrayIconPreview()
    {
        _icon.LayoutTransform = new ScaleTransform(2, 2);
        _icon.Child = _textBlock;
        Child = _icon;
        CornerRadius = new CornerRadius(4);
        Padding = new Thickness(4);
        VerticalAlignment = VerticalAlignment.Center;

        DataContextChanged += (_, _) => Update();

        // The settings live as long as the app, so listen only while the preview is shown.
        Loaded += (_, _) =>
        {
            StopListening();
            Default.PropertyChanged += OnSettingsChanged;
            BrushExtensions.TaskbarThemeRefreshed += OnTaskbarThemeRefreshed;
            Update();
        };
        Unloaded += (_, _) => StopListening();
    }

    private void StopListening()
    {
        Default.PropertyChanged -= OnSettingsChanged;
        BrushExtensions.TaskbarThemeRefreshed -= OnTaskbarThemeRefreshed;
    }

    private void OnTaskbarThemeRefreshed() => _ = Dispatcher.InvokeAsync(Update);

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Default.BatteryLevels))
        {
            Update();
        }
    }

    private void Update()
    {
        if (DataContext is not BatteryLook look)
        {
            return;
        }

        var settings = BatteryLevelSettings.Current;
        var level = look as BatteryLevel;
        var trayLook = TrayLook.Resolve(settings, level?.IsChargingLevel ?? look == settings.Charging, level);
        var percent = level is { Kind: not BatteryLevelKind.TimeLeft } ? level.Percent : 50;
        trayLook.ApplyTo(_textBlock, percent == 100 ? null : percent.ToString(CultureInfo.InvariantCulture));
        _icon.Background = trayLook.Background;
        Background = BrushExtensions.TaskbarBrush;
    }
}
