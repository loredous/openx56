using OpenX56.Core;
using OpenX56.Core.Input;

namespace OpenX56.Tests;

public class InputTests
{
    // Reports captured from a real X56 at rest.
    private const string StickAtRest = "00-A5-80-39-82-FF-07-00-00-00-7F-80";
    private const string ThrottleAtRest = "00-F9-E7-0F-00-00-00-00-7F-80-7F-80-00-00";

    private static byte[] Bytes(string hex) => Convert.FromHexString(hex.Replace("-", ""));

    private static byte[] WithBit(string hex, int bit)
    {
        var report = Bytes(hex);
        report[bit / 8] |= (byte)(1 << (bit % 8));
        return report;
    }

    [Fact]
    public void Decodes_captured_stick_report()
    {
        var state = ReportLayout.Stick.Decode(Bytes(StickAtRest));
        Assert.Equal([0x80A5, 0x8239, 0x7FF, 0x7F, 0x80], state.Axes);
        Assert.Equal(HatDirection.Centered, state.Hat);
        Assert.Empty(state.PressedButtons);
    }

    [Fact]
    public void Decodes_captured_throttle_report()
    {
        var state = ReportLayout.Throttle.Decode(Bytes(ThrottleAtRest));
        Assert.Equal([1017, 1017, 0x7F, 0x7F, 0, 0, 0x80, 0x80], state.Axes);
        Assert.Empty(state.PressedButtons);
    }

    [Theory]
    [InlineData(X56Unit.Stick, StickAtRest, 56, 17)]
    [InlineData(X56Unit.Throttle, ThrottleAtRest, 28, 36)]
    public void Each_button_bit_maps_to_one_button_and_leaves_axes_alone(X56Unit unit, string atRest, int firstBit, int count)
    {
        var layout = ReportLayout.For(unit);
        var rest = layout.Decode(Bytes(atRest));
        for (var i = 0; i < count; i++)
        {
            var state = layout.Decode(WithBit(atRest, firstBit + i));
            Assert.Equal([i + 1], state.PressedButtons);
            Assert.Equal(rest.Axes, state.Axes);
            Assert.Equal(rest.Hat, state.Hat);
        }
    }

    [Theory]
    [InlineData(0, HatDirection.Centered)]
    [InlineData(1, HatDirection.Up)]
    [InlineData(3, HatDirection.Right)]
    [InlineData(8, HatDirection.UpLeft)]
    [InlineData(15, HatDirection.Centered)]
    public void Decodes_hat(int value, HatDirection expected)
    {
        var report = Bytes(StickAtRest);
        report[6] = (byte)(report[6] & 0x0F | value << 4);
        var state = ReportLayout.Stick.Decode(report);
        Assert.Equal(expected, state.Hat);
        Assert.Equal(0x7FF, state.Axes[2]); // Twist shares this byte.
    }

    [Fact]
    public void Rejects_reports_it_does_not_understand()
    {
        Assert.Throws<ArgumentException>(() => ReportLayout.Stick.Decode(Bytes(ThrottleAtRest)));
        var wrongId = Bytes(StickAtRest);
        wrongId[0] = 1;
        Assert.Throws<ArgumentException>(() => ReportLayout.Stick.Decode(wrongId));
    }

    [Fact]
    public void Fields_do_not_overlap_and_fit_the_report()
    {
        foreach (var layout in new[] { ReportLayout.Stick, ReportLayout.Throttle })
        {
            var bits = layout.Axes.SelectMany(a => Enumerable.Range(a.BitOffset, a.BitSize))
                .Concat(layout.Hat is { } hat ? Enumerable.Range(hat.BitOffset, hat.BitSize) : [])
                .Concat(Enumerable.Range(layout.ButtonBitOffset, layout.ButtonCount)).ToList();
            Assert.Equal(bits.Count, bits.Distinct().Count());
            Assert.All(bits, b => Assert.InRange(b, 8, layout.ReportLength * 8 - 1));
        }
    }

    [Fact]
    public void Tracker_reports_buttons_and_ignores_jitter()
    {
        var tracker = new ChangeTracker();
        Assert.Empty(tracker.Update(ReportLayout.Stick.Decode(Bytes(StickAtRest))));

        var jitter = Bytes(StickAtRest);
        jitter[1] ^= 0x07;
        Assert.Empty(tracker.Update(ReportLayout.Stick.Decode(jitter)));

        Assert.Equal(["Button 1 (Trigger) pressed"], tracker.Update(ReportLayout.Stick.Decode(WithBit(StickAtRest, 56))));
        Assert.Equal(["Button 1 (Trigger) released"], tracker.Update(ReportLayout.Stick.Decode(Bytes(StickAtRest))));
    }

    // Expected names come from recording each physical control on a real X56.
    [Theory]
    [InlineData(X56Unit.Stick, 5, "Button 5 (D)")]
    [InlineData(X56Unit.Stick, 14, "Button 14 (H2 left)")]
    [InlineData(X56Unit.Stick, 15, "Button 15")]
    [InlineData(X56Unit.Throttle, 4, "Button 4 (I)")]
    [InlineData(X56Unit.Throttle, 5, "Button 5 (H)")]
    [InlineData(X56Unit.Throttle, 6, "Button 6 (SW1)")]
    [InlineData(X56Unit.Throttle, 12, "Button 12 (TGL1 up)")]
    [InlineData(X56Unit.Throttle, 19, "Button 19 (TGL4 down)")]
    [InlineData(X56Unit.Throttle, 20, "Button 20 (H3 up)")]
    [InlineData(X56Unit.Throttle, 27, "Button 27 (H4 left)")]
    [InlineData(X56Unit.Throttle, 33, "Button 33 (Slide)")]
    [InlineData(X56Unit.Throttle, 36, "Button 36 (Mode M3)")]
    public void Names_buttons(X56Unit unit, int button, string expected) =>
        Assert.Equal(expected, ReportLayout.For(unit).DescribeButton(button));

    [Fact]
    public void Tracker_notices_slow_axis_movement()
    {
        var tracker = new ChangeTracker();
        var events = new List<string>();
        for (var value = 0x7F; value <= 0x9F; value++) // One count at a time, about 13% in total.
        {
            var report = Bytes(StickAtRest);
            report[10] = (byte)value;
            events.AddRange(tracker.Update(ReportLayout.Stick.Decode(report)));
        }
        Assert.Equal(2, events.Count);
        Assert.All(events, e => Assert.StartsWith("Axis Rx", e));
    }
}
