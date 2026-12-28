using System.Windows;

namespace Percentage.App.Tests;

public sealed class MainWindowTests
{
    [Theory]
    [InlineData(700, 819.2, 700, 3000)] // Not touched: the size that the user chose for a larger screen stays.
    [InlineData(700, 819.43, 700, 3000)] // Moved to a screen with another scale.
    [InlineData(480, 819.2, 480, 3000)] // Only the width changed.
    [InlineData(700, 600, 700, 600)]
    [InlineData(480, 600, 480, 600)]
    public void Only_a_side_that_the_user_changed_is_saved(double closedWidth, double closedHeight, double width,
        double height) =>
        Assert.Equal(new Size(width, height), MainWindow.GetChosenSize(new Size(700, 3000), new Size(700, 819.2),
            new Size(closedWidth, closedHeight)));
}
