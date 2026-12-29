using OpenX56.App.ViewModels;
using OpenX56.Core;
using OpenX56.Core.Configuration;

namespace OpenX56.Tests;

public class AxisSettingsTabTests
{
    private static readonly AxisConfiguration Sample = new(1000, 900, 5, 586, 0, 31762);

    [Fact]
    public async Task Reads_each_documented_axis_once_and_only_when_asked()
    {
        var asked = new List<(X56Unit, string)>();
        var view = new AxisSettingsViewModel((unit, axis) => { asked.Add((unit, axis.Name)); return Task.FromResult(new AxisReading(Sample, null)); });
        Assert.Empty(asked);

        await view.ReadCommand.RunAsync(null);
        Assert.Equal(9, asked.Count);
        Assert.Equal(9, asked.Distinct().Count());
        Assert.StartsWith("Read 9 axes", view.Status);
        var row = view.Groups[0].Rows[0];
        Assert.Equal(("1000 / 900", "5", "586", "S", "31762"), (row.Saturation, row.Deadband, row.Curvature, row.Profile, row.HallZero));
    }

    [Fact]
    public async Task Stops_at_the_first_problem_and_clears_old_values()
    {
        var calls = 0;
        var failAt = int.MaxValue;
        var view = new AxisSettingsViewModel((_, _) =>
            Task.FromResult(++calls == failAt ? new AxisReading(null, "No reply arrived.") : new AxisReading(Sample, null)));
        await view.ReadCommand.RunAsync(null);

        (calls, failAt) = (0, 2);
        await view.ReadCommand.RunAsync(null);
        Assert.Equal(2, calls);
        Assert.Equal("Stopped at Stick Y. No reply arrived.", view.Status);
        Assert.Equal(["586", "–", "–", "–", "–", "–", "–", "–", "–"], view.Groups.SelectMany(g => g.Rows).Select(r => r.Curvature));
    }
}
