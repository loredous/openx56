using System.IO;
using OpenX56.Core.Configuration;
using OpenX56.Core.Input;

namespace OpenX56.Tests;

public class ResponseTableTests
{
    private static readonly AxisConfiguration Default = new(1000, 1000, 0, 500, 0, 0);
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
    public void Refuses_what_we_cannot_build_yet()
    {
        var dial = Throttle("Dial");
        Assert.NotNull(ResponseTable.FindProblem(ReportLayout.Stick.Axes[0], Default));
        Assert.NotNull(ResponseTable.FindProblem(Throttle("X"), Default));
        Assert.NotNull(ResponseTable.FindProblem(Throttle("Rx"), Default));
        Assert.NotNull(ResponseTable.FindProblem(dial, Default with { Curvature = 501 }));
        Assert.NotNull(ResponseTable.FindProblem(dial, Default with { XSaturation = 999 }));
        Assert.NotNull(ResponseTable.FindProblem(dial, Default with { Deadband = 901 }));
        Assert.NotNull(ResponseTable.FindProblem(dial, Default with { Deadband = 1, Profile = 1 }));
        Assert.Null(ResponseTable.FindProblem(dial, Default with { Profile = 1 })); // Restores an original J axis.
    }
}
