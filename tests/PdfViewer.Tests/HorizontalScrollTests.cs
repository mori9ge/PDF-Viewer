using PdfViewer.Core.Layout;
using PdfViewer.Core.Scrolling;

namespace PdfViewer.Tests;

public class HorizontalScrollTests
{
    private const double Viewport = 800;

    // ---------------------------------------------------------------- range

    [Theory]
    [InlineData(-50, 0)]
    [InlineData(0, 0)]
    [InlineData(300, 300)]
    [InlineData(1200, 1200)]
    [InlineData(5000, 1200)]
    [InlineData(double.NaN, 0)]
    [InlineData(double.PositiveInfinity, 1200)]
    [InlineData(double.NegativeInfinity, 0)]
    public void Offset_is_clamped_to_the_content(double offset, double expected)
    {
        Assert.Equal(expected, HorizontalScroll.Clamp(offset, 2000, Viewport));
    }

    [Theory]
    [InlineData(800)]
    [InlineData(800.4)]
    [InlineData(500)]
    public void Content_that_fits_has_no_range(double content)
    {
        Assert.False(HorizontalScroll.CanScroll(content, Viewport));
        Assert.Equal(0, HorizontalScroll.MaxOffset(content, Viewport));
        Assert.Equal(0, HorizontalScroll.Clamp(300, content, Viewport));
    }

    [Fact]
    public void Wider_content_can_scroll()
    {
        Assert.True(HorizontalScroll.CanScroll(801, Viewport));
        Assert.Equal(1, HorizontalScroll.MaxOffset(801, Viewport), 9);
    }

    // ---------------------------------------------------------------- centering

    [Fact]
    public void Narrow_content_is_centered()
    {
        Assert.Equal(150, HorizontalScroll.CenteringShift(500, Viewport));
        Assert.Equal(0, HorizontalScroll.CenteringShift(800, Viewport));
        Assert.Equal(0, HorizontalScroll.CenteringShift(2000, Viewport));

        // The left edge of the content is at view x 150, its right edge at 650: equal margins.
        Assert.Equal(0, HorizontalScroll.ViewToLayout(150, 0, 500, Viewport));
        Assert.Equal(500, HorizontalScroll.ViewToLayout(650, 0, 500, Viewport));
    }

    [Fact]
    public void Centered_page_of_a_layout_has_equal_margins()
    {
        var layout = new DocumentLayout(new[] { new Core.SizeD(595, 842) }, 0.5);
        var page = layout.GetPageRect(0);
        var shift = HorizontalScroll.CenteringShift(layout.TotalWidth, Viewport);

        var left = page.Left + shift;
        var right = Viewport - (page.Right + shift);

        Assert.Equal(left, right, 6);
    }

    // ---------------------------------------------------------------- zoom anchor

    [Theory]
    [InlineData(320)]   // under the pointer
    [InlineData(400)]   // viewport center (toolbar zoom)
    [InlineData(790)]   // near the right edge
    public void Zoom_keeps_the_anchor_point_in_place(double anchorView)
    {
        // Before: content 2000, offset 600. The anchor's layout x is scaled by the zoom (margins of 12 DIP stay).
        const double margin = 12;
        var before = HorizontalScroll.ViewToLayout(anchorView, 600, 2000, Viewport);
        var factor = 1.5;
        var after = ((before - margin) * factor) + margin;
        var newContent = ((2000 - (2 * margin)) * factor) + (2 * margin);

        var offset = HorizontalScroll.AnchoredOffset(after, anchorView, newContent, Viewport);

        Assert.Equal(after, HorizontalScroll.ViewToLayout(anchorView, offset, newContent, Viewport), 6);
    }

    [Fact]
    public void Zooming_out_until_the_content_fits_centers_it()
    {
        var offset = HorizontalScroll.AnchoredOffset(anchorLayoutX: 250, anchorViewX: 700, contentWidth: 500, viewportWidth: Viewport);

        Assert.Equal(0, offset);
    }

    [Fact]
    public void Anchor_beyond_the_range_is_clamped()
    {
        // The anchor would need an offset beyond the content's end (pointer left of a point near the right edge).
        Assert.Equal(1200, HorizontalScroll.AnchoredOffset(anchorLayoutX: 1990, anchorViewX: 10, contentWidth: 2000, viewportWidth: Viewport));
        Assert.Equal(0, HorizontalScroll.AnchoredOffset(anchorLayoutX: 5, anchorViewX: 600, contentWidth: 2000, viewportWidth: Viewport));
    }

    // ---------------------------------------------------------------- wheel deltas

    [Theory]
    [InlineData(3, 48)]
    [InlineData(9, 144)]
    public void Tilt_notch_scrolls_as_far_as_a_vertical_notch(int lines, double expected)
    {
        Assert.Equal(expected, HorizontalScroll.ForHorizontalWheel(120, 100, lines, Viewport), 9);
        Assert.Equal(Math.Abs(ScrollSpeedCalculator.ForMainView(120, 100, lines, Viewport)), HorizontalScroll.ForHorizontalWheel(120, 100, lines, Viewport), 9);
    }

    [Fact]
    public void Small_touchpad_deltas_add_up_to_a_notch()
    {
        var notch = HorizontalScroll.ForHorizontalWheel(120, 100, 3, Viewport);
        var tens = 0.0;
        var ones = 0.0;
        for (var i = 0; i < 10; i++)
        {
            tens += HorizontalScroll.ForHorizontalWheel(12, 100, 3, Viewport);
        }

        for (var i = 0; i < 120; i++)
        {
            ones += HorizontalScroll.ForHorizontalWheel(1, 100, 3, Viewport);
        }

        Assert.Equal(notch, tens, 9);
        Assert.Equal(notch, ones, 9);
        Assert.Equal(0.4, HorizontalScroll.ForHorizontalWheel(1, 100, 3, Viewport), 9); // no minimum step, nothing rounded away
    }

    [Fact]
    public void Opposite_deltas_cancel_out()
    {
        var sum = 0.0;
        foreach (var d in new[] { 12, -5, 7, -14, 3, -3 })
        {
            sum += HorizontalScroll.ForHorizontalWheel(d, 100, 3, Viewport);
        }

        Assert.Equal(0, sum, 9);
    }

    [Fact]
    public void Direction_follows_the_system()
    {
        // WM_MOUSEHWHEEL: positive = to the right.
        Assert.True(HorizontalScroll.ForHorizontalWheel(120, 100, 3, Viewport) > 0);
        Assert.True(HorizontalScroll.ForHorizontalWheel(-120, 100, 3, Viewport) < 0);

        // Shift+wheel: wheel away from the user (positive) = to the left.
        Assert.True(HorizontalScroll.ForShiftWheel(120, 100, 3, Viewport) < 0);
        Assert.True(HorizontalScroll.ForShiftWheel(-120, 100, 3, Viewport) > 0);
    }

    [Fact]
    public void Diagonal_gesture_keeps_its_angle()
    {
        // Windows sends a diagonal swipe as interleaved vertical and horizontal deltas of the same scale.
        var dy = ScrollSpeedCalculator.ForMainView(-30, 100, 3, Viewport);
        var dx = HorizontalScroll.ForHorizontalWheel(30, 100, 3, Viewport);

        Assert.Equal(Math.Abs(dy), Math.Abs(dx), 9);
    }

    [Theory]
    [InlineData(25)]
    [InlineData(200)]
    [InlineData(300)]
    public void Same_speed_factor_as_vertical(double percent)
    {
        Assert.Equal(
            Math.Abs(ScrollSpeedCalculator.ForMainView(120, percent, 3, Viewport)),
            HorizontalScroll.ForHorizontalWheel(120, percent, 3, Viewport),
            9);
    }

    [Fact]
    public void Page_mode_scrolls_most_of_the_viewport_width()
    {
        Assert.Equal(0.9 * 600, HorizontalScroll.ForHorizontalWheel(120, 100, -1, 600), 9);
        Assert.Equal(0.9 * 600, HorizontalScroll.ForHorizontalWheel(120, 100, uint.MaxValue, 600), 9);
    }

    [Fact]
    public void Zero_lines_disable_the_wheel()
    {
        Assert.Equal(0, HorizontalScroll.ForHorizontalWheel(120, 100, 0, Viewport));
        Assert.Equal(0, HorizontalScroll.ForShiftWheel(120, 100, 0, Viewport), 9);
    }

    // ---------------------------------------------------------------- hook parameters

    [Theory]
    [InlineData(120)]
    [InlineData(-120)]
    [InlineData(12)]
    [InlineData(-3)]
    [InlineData(short.MinValue)]
    public void Hook_delta_is_the_signed_high_word(int delta)
    {
        var wParam = (long)(uint)((delta & 0xFFFF) << 16);

        Assert.Equal(delta, WheelMessage.Decode(wParam, 0).Delta);
    }

    [Fact]
    public void Hook_key_state_is_the_low_word()
    {
        var m = WheelMessage.Decode(((long)(uint)(120 << 16)) | WheelMessage.KeyShift, 0);

        Assert.True(m.Shift);
        Assert.False(m.Control);
        Assert.Equal(120, m.Delta);
    }

    [Theory]
    [InlineData(100, 200)]
    [InlineData(-1500, 300)]   // monitor left of the primary one
    [InlineData(2500, -20)]    // monitor above
    [InlineData(-32000, -1)]
    public void Hook_position_is_signed_screen_pixels(int x, int y)
    {
        var lParam = (long)((uint)((y & 0xFFFF) << 16) | (uint)(x & 0xFFFF));

        var m = WheelMessage.Decode(0, lParam);

        Assert.Equal(x, m.ScreenX);
        Assert.Equal(y, m.ScreenY);
    }

    [Fact]
    public void Sign_extended_64_bit_parameters_are_read_from_the_low_32_bits()
    {
        // wParam with a negative delta and lParam with a negative y, sign-extended into the upper half.
        long wParam = unchecked((int)0xFF880000); // delta -120
        long lParam = unchecked((int)0xFFEC0064); // x 100, y -20

        var m = WheelMessage.Decode(wParam, lParam);

        Assert.Equal(-120, m.Delta);
        Assert.Equal(100, m.ScreenX);
        Assert.Equal(-20, m.ScreenY);
    }
}
