using System.Buffers.Binary;
using System.IO;
using OpenX56.Core.Configuration;
using OpenX56.Core.Input;

namespace OpenX56.Tests;

public class ResponseTableTests
{
    private static readonly AxisConfiguration Default = new(1000, 1000, 0, 500, 0, 0);
    private static readonly AxisField StickX = ReportLayout.Stick.Axes[0], StickY = ReportLayout.Stick.Axes[1];
    private static readonly AxisField Twist = ReportLayout.Stick.Axes.Single(a => a.Usage == 0x35);
    private static readonly AxisConfiguration TwistDefault = new(1000, 1000, 0, 800, 0, 0);
    private static readonly AxisConfiguration StickDefault = new(1000, 1000, 0, 586, 0, 31762);
    private static AxisField Throttle(string name) => ReportLayout.Throttle.Axes.Single(a => a.Name == name);

    /// <summary>Reads a table that the Logitech profiler sent to a real throttle.</summary>
    private static byte[] Recorded(int deadband)
    {
        using var stream = typeof(ResponseTableTests).Assembly.GetManifestResourceStream("throttle-dial-tables.txt")!;
        var lines = new StreamReader(stream).ReadToEnd().Split('\n', StringSplitOptions.TrimEntries).ToList();
        return Convert.FromHexString(string.Concat(lines.Skip(lines.IndexOf($"deadband={deadband}") + 1).Take(4)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(29)]
    public void Matches_the_profilers_tables_within_one_step(int deadband)
    {
        var recorded = Recorded(deadband);
        var built = ResponseTable.Build(Throttle("Dial"), Default with { Deadband = deadband });
        Assert.Equal(recorded.Length, built.Length);
        Assert.All(recorded.Zip(built), pair => Assert.InRange(pair.First - pair.Second, -1, 1));
    }

    [Fact]
    public void No_deadband_reports_every_position_as_it_is() =>
        Assert.Equal(Enumerable.Range(0, 256).Select(i => (byte)i), ResponseTable.Build(Throttle("Dial"), Default));

    [Fact]
    public void Every_deadband_reaches_both_ends_and_never_goes_backwards()
    {
        for (var deadband = 0; deadband <= ResponseTable.MaximumDeadband; deadband++)
        {
            var table = ResponseTable.Build(Throttle("Dial"), Default with { Deadband = deadband });
            Assert.Equal((0, 127, 255), (table[0], table[127], table[255]));
            Assert.All(table.Zip(table.Skip(1)), pair => Assert.True(pair.First <= pair.Second));
            Assert.InRange(table.Count(v => v == 127), 255 * deadband / 1000, 255 * deadband / 1000 + 4);
        }
    }

    private static int[] BuildStick(AxisField axis, AxisConfiguration settings) =>
        [.. ResponseTable.Build(axis, settings).Chunk(2).Select(b => (int)BinaryPrimitives.ReadUInt16BigEndian(b))];

    [Theory]
    [InlineData(0)]
    [InlineData(159)]
    public void Twist_matches_the_profilers_tables_within_4_of_4095(int deadband)
    {
        using var stream = typeof(ResponseTableTests).Assembly.GetManifestResourceStream("stick-twist-tables.txt")!;
        var lines = new StreamReader(stream).ReadToEnd().Split('\n', StringSplitOptions.TrimEntries).ToList();
        // Every 16th entry, then the last.
        var recorded = lines[lines.IndexOf($"deadband={deadband}") + 1].Split(',').Select(int.Parse).ToArray();
        Assert.Equal(257, recorded.Length);

        var built = BuildStick(Twist, TwistDefault with { Deadband = deadband });
        Assert.All(recorded.Index(), r => Assert.InRange(r.Item - built[Math.Min(r.Index * 16, 4095)], -4, 4));
    }

    [Fact]
    public void Twist_tables_reach_both_ends_never_go_backwards_and_rest_in_the_middle()
    {
        foreach (var deadband in new[] { 0, 1, 50, 500, ResponseTable.MaximumDeadband })
        {
            var table = BuildStick(Twist, TwistDefault with { Deadband = deadband });
            Assert.Equal((4096, 0, 2047, 2047, 4095), (table.Length, table[0], table[2047], table[2048], table[4095]));
            Assert.All(table.Zip(table.Skip(1)), pair => Assert.True(pair.First <= pair.Second));
            // The flat part is at least as wide as the deadband, and it ends.
            Assert.InRange(table.Count(v => v == 2047), 4095 * deadband / 1000, 4095 * deadband / 1000 + 10);
        }
    }

    [Fact]
    public void Twist_plan_matches_what_the_profiler_sent()
    {
        var plan = AxisChange.Build(Twist, TwistDefault with { Deadband = 159 });
        Assert.Equal([0x0B, 0x03, 0x00, 0x35], plan.Start.Bytes.Take(4));
        Assert.Equal(8192, plan.Table.Length);
        Assert.Equal([0x0B, 0x04, 0x00, 0x35], plan.End.Bytes.Take(4));
        Assert.Equal(Convert.FromHexString("0b0100350001003503e803e8009f032000000000"), plan.Settings.Bytes.Take(20));
        Assert.Equal([0x01, 0x01], plan.Finish.Bytes.Take(2));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(148)]
    [InlineData(449)]
    public void Stick_matches_the_profilers_tables_within_8_of_65535(int deadband)
    {
        using var stream = typeof(ResponseTableTests).Assembly.GetManifestResourceStream("stick-x-tables.txt")!;
        var lines = new StreamReader(stream).ReadToEnd().Split('\n', StringSplitOptions.TrimEntries).ToList();
        // Every 256th entry, then the last.
        var recorded = lines[lines.IndexOf($"deadband={deadband}") + 1].Split(',').Select(int.Parse).ToArray();
        Assert.Equal(257, recorded.Length);

        var built = BuildStick(StickX, StickDefault with { Deadband = deadband });
        Assert.All(recorded.Index(), r => Assert.InRange(r.Item - built[Math.Min(r.Index * 256, 65535)], -8, 8));
    }

    [Fact]
    public void Stick_tables_reach_both_ends_never_go_backwards_and_rest_around_the_stored_center()
    {
        foreach (var (axis, center) in new[] { (StickX, 31762), (StickY, 31434), (StickX, 0x4000), (StickX, 0xBFFF) })
            foreach (var deadband in new[] { 0, 1, 50, 500, ResponseTable.MaximumDeadband })
            {
                var table = BuildStick(axis, StickDefault with { Deadband = deadband, HallZero = center });
                Assert.Equal((65536, 0, 32767, 65535), (table.Length, table[0], table[center], table[65535]));
                for (var i = 1; i < table.Length; i++)
                    if (table[i] < table[i - 1]) Assert.Fail($"Goes backwards at {i} with deadband {deadband}.");
                int below = center - center * deadband / 1000, above = center + (65535 - center) * deadband / 1000;
                Assert.Equal((32767, 32767), (table[below], table[above]));
                Assert.True(table[below - 50] < 32767 && table[above + 50] > 32767);
            }
    }

    [Fact]
    public void Stick_plan_follows_the_profilers_order()
    {
        // The settings message is exactly what the profiler sent with its first recorded table.
        var plan = AxisChange.Build(StickX, StickDefault with { Deadband = 449 });
        Assert.Equal([0x0B, 0x03, 0x00, 0x30], plan.Start.Bytes.Take(4));
        Assert.Equal(131072, plan.Table.Length);
        Assert.Equal([0x0B, 0x04, 0x00, 0x30], plan.End.Bytes.Take(4));
        Assert.Equal(Convert.FromHexString("0b0100300001003003e803e801c1024a007c1200"), plan.Settings.Bytes.Take(20));
        Assert.Equal([0x01, 0x01], plan.Finish.Bytes.Take(2));
    }

    // Profile J, as the levers had originally.
    private static readonly AxisConfiguration LeverDefault = new(1000, 1000, 0, 500, 1, 0);

    [Theory]
    [InlineData(0)]
    [InlineData(199)]
    public void Lever_matches_the_profilers_tables_within_2_of_1023(int deadband)
    {
        using var stream = typeof(ResponseTableTests).Assembly.GetManifestResourceStream("throttle-lever-tables.txt")!;
        var lines = new StreamReader(stream).ReadToEnd().Split('\n', StringSplitOptions.TrimEntries).ToList();
        var recorded = lines[lines.IndexOf($"deadband={deadband}") + 1].Split(',').Select(int.Parse).ToArray();

        var built = BuildStick(Throttle("X"), LeverDefault with { Deadband = deadband });
        Assert.Equal((1024, 1024), (recorded.Length, built.Length));
        Assert.All(recorded.Zip(built), pair => Assert.InRange(pair.First - pair.Second, -2, 2));
        Assert.InRange(built.Count(v => v == 0) - recorded.Count(v => v == 0), 0, 1); // The flat part ends in the same place.
    }

    [Fact]
    public void Lever_deadband_is_at_the_start_and_the_line_never_goes_backwards()
    {
        for (var deadband = 0; deadband <= ResponseTable.MaximumDeadband; deadband++)
        {
            var table = BuildStick(Throttle("Y"), LeverDefault with { Deadband = deadband });
            Assert.Equal((0, 1023), (table[0], table[1023]));
            Assert.All(table.Zip(table.Skip(1)), pair => Assert.True(pair.First <= pair.Second));
            Assert.InRange(table.Count(v => v == 0), 1023 * deadband / 1000 + 1, 1023 * deadband / 1000 + 3);
        }
        Assert.Equal(Enumerable.Range(0, 1024), BuildStick(Throttle("X"), LeverDefault));
    }

    [Theory]
    [InlineData("X", "30")]
    [InlineData("Y", "31")]
    public void Lever_plan_matches_what_the_profiler_sent(string name, string id)
    {
        // Recorded for X. Y differs only in its ID.
        var plan = AxisChange.Build(Throttle(name), LeverDefault with { Deadband = 199 });
        Assert.Equal(Convert.FromHexString($"0b0300{id}"), plan.Start.Bytes.Take(4));
        Assert.Equal(2048, plan.Table.Length);
        Assert.Equal(Convert.FromHexString($"0b0400{id}"), plan.End.Bytes.Take(4));
        Assert.Equal(Convert.FromHexString($"0b0100{id}000100{id}03e803e800c701f401000000"), plan.Settings.Bytes.Take(20));
        Assert.Equal([0x01, 0x01], plan.Finish.Bytes.Take(2));
    }

    [Theory]
    [InlineData("Z")]
    [InlineData("Rz")]
    [InlineData("Slider")]
    [InlineData("Dial")]
    public void Plan_follows_the_profilers_order(string name)
    {
        var axis = Throttle(name);
        var plan = AxisChange.Build(axis, Default with { Deadband = 29 });
        Assert.Equal([0x0B, 0x03, 0x00, (byte)axis.Usage], plan.Start.Bytes.Take(4));
        Assert.Equal(256, plan.Table.Length);
        Assert.Equal([0x0B, 0x04, 0x00, (byte)axis.Usage], plan.End.Bytes.Take(4));
        Assert.Equal([0x0B, 0x01, 0x00, (byte)axis.Usage, 0, 1, 0, (byte)axis.Usage, 3, 0xE8, 3, 0xE8, 0, 0x1D, 1, 0xF4], plan.Settings.Bytes.Take(16));
        Assert.Equal([0x01, 0x01], plan.Finish.Bytes.Take(2));
        Assert.All(plan.Messages, m => Assert.Equal(64, m.Bytes.Count));
    }

    [Fact]
    public void Refuses_settings_that_would_make_an_axis_useless()
    {
        var dial = Throttle("Dial");
        Assert.NotNull(ResponseTable.FindProblem(Throttle("Rx"), Default)); // A mini-stick.
        Assert.NotNull(ResponseTable.FindProblem(dial, Default with { Deadband = 901 }));
        Assert.NotNull(ResponseTable.FindProblem(dial, Default with { XSaturation = 49 }));
        Assert.NotNull(ResponseTable.FindProblem(dial, Default with { YSaturation = 99 }));
        Assert.NotNull(ResponseTable.FindProblem(dial, Default with { Curvature = 1001 }));
        Assert.NotNull(ResponseTable.FindProblem(dial, Default with { Deadband = 500, XSaturation = 549 }));
        Assert.Null(ResponseTable.FindProblem(dial, Default with { Deadband = 500, XSaturation = 550, YSaturation = 100 }));
        // The stored center only matters when the curve starts there.
        Assert.NotNull(ResponseTable.FindProblem(StickX, StickDefault with { HallZero = 0 }));
        Assert.Null(ResponseTable.FindProblem(StickX, StickDefault with { HallZero = 0, Profile = 1 }));
    }

    [Fact]
    public void Every_axis_takes_any_curve_without_going_backwards_or_out_of_range()
    {
        var axes = ReportLayout.Stick.Axes.Concat(ReportLayout.Throttle.Axes).Where(AxisMessages.IsDocumented);
        foreach (var axis in axes)
            foreach (byte profile in new byte[] { 0, 1 })
                foreach (var (x, y, deadband, curvature) in new[] { (1000, 1000, 0, 0), (1000, 1000, 0, 1000), (600, 700, 200, 300), (950, 100, 900, 800), (50, 1000, 0, 500) })
                {
                    var settings = new AxisConfiguration(x, y, deadband, curvature, profile, axis.BitSize == 16 ? 31762 : 0);
                    var bytes = ResponseTable.Build(axis, settings);
                    var table = axis.BitSize == 8 ? [.. bytes.Select(b => (int)b)] : BuildStick(axis, settings);
                    Assert.Equal(axis.Maximum + 1, table.Length);
                    for (var i = 1; i < table.Length; i++)
                        if (table[i] < table[i - 1]) Assert.Fail($"{axis.Label} goes backwards at {i} with {settings}.");
                    var low = profile == 1 ? 0 : axis.Maximum * (1000 - y) / 2000.0;
                    var high = profile == 1 ? axis.Maximum * y / 1000.0 : axis.Maximum * (1000 + y) / 2000.0;
                    Assert.InRange(table[0], low - 2, low + 2);
                    Assert.InRange(table[^1], high - 2, high + 2);
                }
    }

    [Fact]
    public void Input_saturation_reaches_the_end_early_and_curvature_bends_the_right_way()
    {
        var lever = Throttle("X");
        double At(AxisConfiguration settings, double x) => ResponseTable.Position(lever, settings, x * 1023) / 1023;
        Assert.Equal(1, At(LeverDefault with { XSaturation = 800 }, 0.8), 6);
        Assert.True(At(LeverDefault with { XSaturation = 800 }, 0.79) < 1);
        Assert.Equal(0.5, At(LeverDefault, 0.5), 6);
        Assert.True(At(LeverDefault with { Curvature = 750 }, 0.25) < 0.25); // Gentler at first.
        Assert.True(At(LeverDefault with { Curvature = 250 }, 0.25) > 0.25); // Quicker at first.
        Assert.Equal(0.6, At(LeverDefault with { YSaturation = 600 }, 1), 6);
    }

    [Fact]
    public void Rotary_deadband_is_at_the_start_with_profile_J()
    {
        var rotary = Throttle("Z");
        Assert.Equal(Enumerable.Range(0, 256).Select(i => (byte)i), ResponseTable.Build(rotary, Default with { Profile = 1 }));
        for (var deadband = 0; deadband <= ResponseTable.MaximumDeadband; deadband++)
        {
            var table = ResponseTable.Build(rotary, Default with { Deadband = deadband, Profile = 1 });
            Assert.Equal((256, 0, 255), (table.Length, table[0], table[255]));
            Assert.All(table.Zip(table.Skip(1)), pair => Assert.True(pair.First <= pair.Second));
            Assert.InRange(table.Count(v => v == 0), 255 * deadband / 1000 + 1, 255 * deadband / 1000 + 11);
        }
    }
}
