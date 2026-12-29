using System.IO;
using OpenX56.Core;
using OpenX56.Core.Configuration;
using OpenX56.Core.Input;

namespace OpenX56.Tests;

public sealed class PresetTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"openx56-presets-{Guid.NewGuid():N}");
    private readonly PresetStore _store;
    private static readonly AxisPreset Sample = new("Landing", CurveProfile.J, 125, 900, 800, 650);

    public PresetTests() => _store = new(_folder);

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    [Fact]
    public void Saves_and_loads_exactly_and_creates_nothing_until_then()
    {
        Assert.Empty(_store.Load().Presets);
        Assert.False(Directory.Exists(_folder));

        _store.Save(Sample, false);
        Assert.Equal([Sample], _store.Load().Presets);
        Assert.Equal(["Landing.json"], Directory.EnumerateFiles(_folder).Select(Path.GetFileName)); // No temporary file is left.
    }

    [Fact]
    public void Replaces_only_when_told_to()
    {
        _store.Save(Sample, false);
        Assert.True(_store.Exists(" landing "));
        Assert.ThrowsAny<IOException>(() => _store.Save(Sample with { Deadband = 0 }, false));
        Assert.Equal([Sample], _store.Load().Presets);
        Assert.Single(Directory.EnumerateFiles(_folder));

        _store.Save(Sample with { Deadband = 0 }, true);
        Assert.Equal(0, _store.Load().Presets.Single().Deadband);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{ "Profile": "S", "Deadband": 0 }""")]
    [InlineData("""{ "Profile": "Q", "Deadband": 0, "XSaturation": 1000, "YSaturation": 1000, "Curvature": 500 }""")]
    [InlineData("""{ "Profile": 7, "Deadband": 0, "XSaturation": 1000, "YSaturation": 1000, "Curvature": 500 }""")]
    [InlineData("""{ "Profile": "S", "Deadband": 5000, "XSaturation": 1000, "YSaturation": 1000, "Curvature": 500 }""")]
    public void Reports_files_it_cannot_use_and_keeps_the_rest(string contents)
    {
        _store.Save(Sample, false);
        File.WriteAllText(Path.Combine(_folder, "bad.json"), contents);
        var (presets, unusable) = _store.Load();
        Assert.Equal([Sample], presets);
        Assert.Equal(["bad.json"], unusable);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(@"..\escape")]
    [InlineData("a/b")]
    [InlineData("C:x")]
    [InlineData("..")]
    [InlineData("con")]
    [InlineData("LPT1.old")]
    public void Refuses_names_that_are_not_safe_file_names(string name)
    {
        Assert.NotNull(PresetStore.FindNameProblem(name));
        Assert.Throws<ArgumentException>(() => _store.Save(Sample with { Name = name }, true));
        Assert.False(Directory.Exists(_folder));
    }

    [Theory]
    [InlineData("Dogfight 2")]
    [InlineData("Con artist")]
    [InlineData("COMfy")]
    [InlineData("Über v1.5")]
    public void Accepts_ordinary_names(string name)
    {
        _store.Save(Sample with { Name = name }, false);
        Assert.Equal(name, _store.Load().Presets.Single().Name);
    }

    [Fact]
    public void Built_in_presets_work_on_every_axis_and_start_with_its_original_settings()
    {
        foreach (var unit in X56Ids.AllUnits)
            foreach (var axis in ReportLayout.For(unit).Axes.Where(AxisMessages.IsDocumented))
            {
                var presets = AxisPreset.BuiltInFor(unit, axis);
                Assert.All(presets, p => Assert.Null(ResponseTable.FindProblem(axis, p.WithCenter(axis.BitSize == 16 ? 31762 : 0))));
                Assert.Equal(AxisSettingsTabTests.Original(unit, axis), presets[0].WithCenter(AxisSettingsTabTests.Original(unit, axis).HallZero));
            }
    }
}
