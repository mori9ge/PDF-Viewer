using PdfViewer.Core;
using PdfViewer.Core.Sessions;

namespace PdfViewer.Tests;

/// <summary>Phase J5: where a window carrying a dragged tab goes (physical pixels, any monitor scaling).</summary>
public class TabWindowPlacementTests
{
    private static readonly RectD Work = new(0, 0, 1920, 1040);

    [Theory]
    [InlineData(1.0, 900, 360)]
    [InlineData(1.5, 850, 340)] // the same DIP anchor is 1.5 times as far in pixels on a 150 % monitor
    public void The_grabbed_point_lies_under_the_pointer(double scale, double x, double y)
    {
        var topLeft = TabWindowPlacement.UnderPointer(new PointD(1000, 400), new PointD(100, 40), scale); // anchor in DIP

        Assert.Equal(x, topLeft.X, 6);
        Assert.Equal(y, topLeft.Y, 6);
    }

    [Theory]
    [InlineData(50, 100, 220, 110)] // the middle of a narrow tab is the middle of the wide one
    [InlineData(0, 100, 220, 0)]
    [InlineData(150, 100, 220, 220)] // outside the old tab: clamped to the new one
    [InlineData(30, 0, 220, 30)] // unknown old width: kept, clamped
    public void The_grab_keeps_its_relative_place_on_a_wider_tab(double grab, double oldWidth, double newWidth, double expected) =>
        Assert.Equal(expected, TabWindowPlacement.ScaleGrab(grab, oldWidth, newWidth), 6);

    [Fact]
    public void While_dragging_the_title_bar_never_goes_above_the_work_area()
    {
        Assert.Equal(new PointD(300, 0), TabWindowPlacement.KeepTitleBarOnScreen(new PointD(300, -25), Work));
        Assert.Equal(new PointD(300, 40), TabWindowPlacement.KeepTitleBarOnScreen(new PointD(300, 40), Work));
        Assert.Equal(new PointD(-500, -300), TabWindowPlacement.KeepTitleBarOnScreen(new PointD(-500, -300), RectD.Empty));
    }

    [Fact]
    public void A_dropped_window_inside_the_work_area_stays()
    {
        var frame = new RectD(100, 100, 1000, 800);

        Assert.Equal(frame, TabWindowPlacement.KeepVisible(frame, Work, 120));
        Assert.Equal(new RectD(1700, 100, 1000, 800), TabWindowPlacement.KeepVisible(new RectD(1700, 100, 1000, 800), Work, 120)); // 220 px visible
    }

    [Theory]
    [InlineData(-950, 100, -880, 100)] // only 50 px left visible: 120 px come back
    [InlineData(1850, 100, 1800, 100)] // only 70 px visible on the right
    [InlineData(300, -40, 300, 0)] // title bar above the screen
    [InlineData(300, 1000, 300, 920)] // title bar too low
    public void A_dropped_window_is_moved_back_into_view_without_resizing(double left, double top, double expectedLeft, double expectedTop)
    {
        var kept = TabWindowPlacement.KeepVisible(new RectD(left, top, 1000, 800), Work, 120);

        Assert.Equal(new RectD(expectedLeft, expectedTop, 1000, 800), kept);
    }

    [Fact]
    public void A_window_on_another_monitor_is_kept_on_that_monitor()
    {
        var right = new RectD(1920, 0, 2560, 1400); // second monitor right of the first

        Assert.Equal(new RectD(4360, 50, 1000, 800), TabWindowPlacement.KeepVisible(new RectD(4400, 50, 1000, 800), right, 120));
    }
}
