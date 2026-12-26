using System.Windows;

namespace Percentage.App.Tests;

public sealed class FloatingWindowTests
{
    [Fact]
    public void Small_touchpad_steps_add_up_to_one_step_of_a_mouse_wheel()
    {
        var start = new Rect(1000, 500, 90, 40);
        var bounds = start;
        for (var i = 0; i < 120; i++)
        {
            bounds = FloatingWindow.Resize(bounds, 1, 2.5);
        }

        Assert.Equal(44, bounds.Height, 6);
        Assert.Equal(99, bounds.Width, 6);
        Assert.Equal(start.X + start.Width * 2.5 / 2, bounds.X + bounds.Width * 2.5 / 2, 6);
        Assert.Equal(start.Y + start.Height * 2.5 / 2, bounds.Y + bounds.Height * 2.5 / 2, 6);
    }

    [Theory]
    [InlineData(100, 200, 100, 200)] // Already inside.
    [InlineData(1910, 200, 1840, 200)] // Over the right edge.
    [InlineData(-30, -20, 0, 0)] // Over the top left corner.
    [InlineData(100, 1190, 100, 1160)] // Over the bottom edge.
    public void The_window_stays_completely_on_its_screen(double left, double top, double newLeft, double newTop) =>
        Assert.Equal(new Point(newLeft, newTop),
            FloatingWindow.KeepInside(new Rect(left, top, 80, 40), new Rect(0, 0, 1920, 1200)));

    [Theory]
    [InlineData(120_000, 240)]
    [InlineData(-120_000, 16)]
    public void The_size_has_limits(int wheelDelta, double height) =>
        Assert.Equal(height, FloatingWindow.Resize(new Rect(0, 0, 90, 40), wheelDelta, 1).Height);
}
