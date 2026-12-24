using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Percentage.App.Extensions;

namespace Percentage.App.Controls;

/// <summary>Lets the font list show a font whose file is missing without throwing.</summary>
public sealed class UsableFontConverter : IValueConverter
{
    /// <summary>The shared instance used from XAML.</summary>
    public static UsableFontConverter Instance { get; } = new();

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value as FontFamily).OrDefault(FontWeights.Normal);

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
