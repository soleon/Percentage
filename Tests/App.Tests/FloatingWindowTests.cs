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

    [Theory]
    [InlineData(45, 20, 0)]
    [InlineData(10, 20, 0)]
    [InlineData(9, 20, 1)]
    [InlineData(89, 20, 2)]
    [InlineData(45, 9, 3)]
    [InlineData(12, 1, 4)] // Corners reach further along the edges.
    [InlineData(89, 10, 5)]
    [InlineData(45, 39, 6)]
    [InlineData(1, 39, 7)]
    [InlineData(89, 39, 8)]
    public void Edges_and_corners_have_the_numbers_of_Windows(double x, double y, int edge) =>
        Assert.Equal(edge, FloatingWindow.GetEdge(new Point(x, y), new Size(90, 40)));

    [Theory]
    [InlineData(11, 25, 1)]
    [InlineData(11, 23, 4)]
    [InlineData(12, 100, 0)]
    public void The_edges_of_a_large_window_do_not_grow_with_it(double x, double y, int edge) =>
        Assert.Equal(edge, FloatingWindow.GetEdge(new Point(x, y), new Size(500, 200)));

    [Fact]
    public void Corners_of_a_small_window_reach_to_the_middle_of_its_side() =>
        Assert.Equal(4, FloatingWindow.GetEdge(new Point(5, 11), new Size(54, 24)));

    [Fact]
    public void The_smallest_window_can_still_be_moved() =>
        Assert.Equal(0, FloatingWindow.GetEdge(new Point(18, 8), new Size(36, 16)));

    [Theory]
    [InlineData(0, 3, -2, 0, 0, 3, -2)] // Moving.
    [InlineData(6, -2, 0, 5, 2, 0, 2)] // Bottom edge: the width follows the proportions.
    [InlineData(2, 0, -1, 2, 1, 2, 0)] // Right edge: the height follows.
    [InlineData(8, 0, 0, 0, 2, 0, 2)] // Corner: both directions belong to the mouse.
    public void Only_the_way_of_the_mouse_counts_as_dragged(int edge, double left, double top, double wider,
        double higher, double x, double y) =>
        Assert.Equal(new Vector(x, y), FloatingWindow.GetDragDistance(new Rect(1000, 500, 90, 40),
            new Point(1000 + left, 500 + top), new Vector(90 + wider, 40 + higher), edge));

    [Fact]
    public void The_limits_of_a_drag_grow_with_the_display_scale() =>
        Assert.Equal(600,
            FloatingWindow.Resize(new Rect(1000, 500, 225, 100), new Vector(5000, 3000), 8, 2.5).Height, 6);

    [Theory]
    [InlineData(30, 30, 30, 30)] // The closest corner of the screen is the top left one.
    [InlineData(1800, 30, 1710, 30)] // Top right.
    [InlineData(30, 1130, 30, 1090)] // Bottom left.
    [InlineData(1800, 1130, 1710, 1090)] // Bottom right.
    public void A_new_size_keeps_the_distance_to_the_closest_corner(double left, double top, double newLeft,
        double newTop) => Assert.Equal(new Rect(newLeft, newTop, 180, 80),
        FloatingWindow.KeepCorner(new Rect(left, top, 90, 40), new Size(180, 80), new Rect(0, 0, 1920, 1200)));

    [Theory]
    [InlineData(1, 180, 40, 910, 480, 180, 80)] // Left edge: the right one stays, both others grow alike.
    [InlineData(2, 180, 40, 1000, 480, 180, 80)]
    [InlineData(3, 90, 80, 955, 460, 180, 80)]
    [InlineData(6, 90, 80, 955, 500, 180, 80)]
    [InlineData(4, 180, 50, 910, 460, 180, 80)] // Corners: the larger way counts.
    [InlineData(8, 100, 80, 1000, 500, 180, 80)]
    [InlineData(8, -500, -300, 1000, 500, 36, 16)] // Over the opposite corner.
    [InlineData(8, 5000, 3000, 1000, 500, 540, 240)]
    public void Dragging_an_edge_keeps_the_proportions(int edge, double width, double height, double newLeft,
        double newTop, double newWidth, double newHeight)
    {
        var area = FloatingWindow.Resize(new Rect(1000, 500, 90, 40), new Vector(width, height), edge, 1);
        Assert.Equal(newLeft, area.X, 6);
        Assert.Equal(newTop, area.Y, 6);
        Assert.Equal(newWidth, area.Width, 6);
        Assert.Equal(newHeight, area.Height, 6);
    }
}
