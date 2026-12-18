using PdfViewer.Core.Scrolling;
using Xunit;

namespace PdfViewer.Tests;

public class ScrollSpeedCalculatorTests
{
    private const double Viewport = 800;

    [Theory]
    [InlineData(3, 48)]
    [InlineData(9, 144)]
    [InlineData(1, 16)]
    public void One_notch_scrolls_wheel_lines_times_16_dip(int lines, double expected)
    {
        Assert.Equal(expected, ScrollSpeedCalculator.ForMainView(-120, 100, lines, Viewport), 6);
        Assert.Equal(-expected, ScrollSpeedCalculator.ForMainView(120, 100, lines, Viewport), 6);
    }

    [Fact]
    public void Wheel_away_from_user_scrolls_up()
    {
        Assert.True(ScrollSpeedCalculator.ForMainView(120, 100, 3, Viewport) < 0);
        Assert.True(ScrollSpeedCalculator.ForSidebar(120, 100, 3, Viewport, 200) < 0);
    }

    [Fact]
    public void Touchpad_deltas_are_proportional_and_add_up_to_a_notch()
    {
        var notch = ScrollSpeedCalculator.ForMainView(-120, 100, 3, Viewport);
        var sum = 0.0;
        for (var i = 0; i < 10; i++)
        {
            sum += ScrollSpeedCalculator.ForMainView(-12, 100, 3, Viewport);
        }

        Assert.Equal(notch, sum, 9);
        Assert.Equal(notch / 10, ScrollSpeedCalculator.ForMainView(-12, 100, 3, Viewport), 9);
    }

    [Fact]
    public void Tiny_delta_has_no_minimum_step()
    {
        var one = ScrollSpeedCalculator.ForMainView(-1, 100, 3, Viewport);
        Assert.Equal(48.0 / 120, one, 9);

        // Uneven deltas accumulate exactly: 7 + 113 = one notch.
        var sum = ScrollSpeedCalculator.ForMainView(-7, 100, 3, Viewport) + ScrollSpeedCalculator.ForMainView(-113, 100, 3, Viewport);
        Assert.Equal(48, sum, 9);
    }

    [Fact]
    public void Notch_detection_separates_wheels_from_touchpads()
    {
        Assert.True(ScrollSpeedCalculator.IsNotch(120));
        Assert.True(ScrollSpeedCalculator.IsNotch(-240));
        Assert.False(ScrollSpeedCalculator.IsNotch(12));
        Assert.False(ScrollSpeedCalculator.IsNotch(-130));
        Assert.False(ScrollSpeedCalculator.IsNotch(0));
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(uint.MaxValue)]
    public void Page_mode_scrolls_one_screen_per_notch(long lines)
    {
        Assert.True(ScrollSpeedCalculator.IsPageMode(lines));
        Assert.Equal(Viewport * 0.9, ScrollSpeedCalculator.ForMainView(-120, 100, lines, Viewport), 6);
        Assert.Equal(Viewport * 0.9, ScrollSpeedCalculator.ForSidebar(-120, 100, lines, Viewport, 200), 6);
    }

    [Fact]
    public void Page_mode_is_not_a_huge_line_count()
    {
        // Without the special case uint.MaxValue lines would be 68 billion DIPs per notch.
        Assert.True(Math.Abs(ScrollSpeedCalculator.ForMainView(-120, 300, uint.MaxValue, Viewport)) <= Viewport * 3);
    }

    [Fact]
    public void Zero_lines_disable_wheel_scrolling()
    {
        Assert.Equal(0, ScrollSpeedCalculator.ForMainView(-120, 100, 0, Viewport));
        Assert.Equal(0, ScrollSpeedCalculator.ForSidebar(-120, 100, 0, Viewport, 200));
    }

    [Theory]
    [InlineData(100, 100)]
    [InlineData(25, 25)]
    [InlineData(300, 300)]
    [InlineData(10, 25)]
    [InlineData(0, 25)]
    [InlineData(-50, 25)]
    [InlineData(1000, 300)]
    [InlineData(double.NaN, 100)]
    [InlineData(double.PositiveInfinity, 100)]
    public void Factor_is_clamped_to_25_to_300_percent(double percent, double effective)
    {
        Assert.Equal(effective, ScrollSpeedCalculator.ClampPercent(percent));
        Assert.Equal(48 * effective / 100, ScrollSpeedCalculator.ForMainView(-120, percent, 3, Viewport), 6);
    }

    [Fact]
    public void Shift_triples_the_factor_also_beyond_the_setting_limit()
    {
        Assert.Equal(144, ScrollSpeedCalculator.ForMainView(-120, 100, 3, Viewport, fast: true), 6);
        Assert.Equal(48 * 9, ScrollSpeedCalculator.ForMainView(-120, 300, 3, Viewport, fast: true), 6);
        Assert.Equal(200, ScrollSpeedCalculator.ForSidebar(-120, 100, 3, Viewport, 200, fast: true), 6);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(9)]
    public void Sidebar_notch_is_a_third_of_a_cell_independent_of_wheel_lines(int lines)
    {
        Assert.Equal(70, ScrollSpeedCalculator.ForSidebar(-120, 100, lines, Viewport, 210), 6);
        Assert.Equal(35, ScrollSpeedCalculator.ForSidebar(-120, 50, lines, Viewport, 210), 6);
    }

    [Fact]
    public void Custom_line_height_is_used()
    {
        Assert.Equal(60, ScrollSpeedCalculator.ForMainView(-120, 100, 3, Viewport, lineHeight: 20), 6);
    }
}

public class ScrollAnimationTests
{
    private static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms);

    [Fact]
    public void Ends_exactly_on_target_and_stops()
    {
        var a = new ScrollAnimation(Ms(120));
        Assert.True(a.Add(100, 48, 0, 10_000, Ms(0)));
        Assert.True(a.IsRunning);
        var mid = a.Evaluate(Ms(60));
        Assert.InRange(mid, 100, 148);
        Assert.Equal(148, a.Evaluate(Ms(120)));
        Assert.False(a.IsRunning);
    }

    [Fact]
    public void Ease_out_moves_fast_first_and_monotonically()
    {
        var a = new ScrollAnimation(Ms(120));
        a.Add(0, 100, 0, 1000, Ms(0));
        var previous = 0.0;
        for (var t = 10; t <= 120; t += 10)
        {
            var v = a.Evaluate(Ms(t));
            Assert.True(v >= previous);
            previous = v;
        }

        Assert.True(ScrollAnimation.Ease(0.25) > 0.25); // ahead of linear: immediate response
    }

    [Fact]
    public void Quick_notches_add_up_to_one_target_without_overtaking()
    {
        var a = new ScrollAnimation(Ms(120));
        a.Add(0, 48, 0, 10_000, Ms(0));
        var p1 = a.Evaluate(Ms(20));
        a.Add(p1, 48, 0, 10_000, Ms(20));
        var p2 = a.Evaluate(Ms(40));
        a.Add(p2, 48, 0, 10_000, Ms(40));
        Assert.Equal(144, a.Target);

        // The position never passes the target and arrives there exactly.
        var last = p2;
        for (var t = 50; t <= 200; t += 10)
        {
            var v = a.Evaluate(Ms(t));
            Assert.InRange(v, last, 144);
            last = v;
        }

        Assert.Equal(144, last);
    }

    [Fact]
    public void Direction_change_extends_from_the_running_target()
    {
        var a = new ScrollAnimation(Ms(120));
        a.Add(500, 100, 0, 10_000, Ms(0));
        var p = a.Evaluate(Ms(30));
        a.Add(p, -150, 0, 10_000, Ms(30));
        Assert.Equal(450, a.Target);
        Assert.Equal(450, a.Evaluate(Ms(500)));
    }

    [Fact]
    public void Target_is_clamped_to_the_scroll_range()
    {
        var a = new ScrollAnimation(Ms(120));
        a.Add(950, 200, 0, 1000, Ms(0));
        Assert.Equal(1000, a.Target);
        a.Add(a.Evaluate(Ms(10)), -5000, 0, 1000, Ms(10));
        Assert.Equal(0, a.Target);
    }

    [Fact]
    public void No_animation_when_already_at_the_end()
    {
        var a = new ScrollAnimation(Ms(120));
        Assert.False(a.Add(1000, 48, 0, 1000, Ms(0)));
        Assert.False(a.IsRunning);
    }
}
