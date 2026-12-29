using System.Text.Json;
using System.Text.Json.Serialization;
using OpenX56.Core.Input;

namespace OpenX56.Core.Configuration;

public enum CurveProfile { S, J }

/// <summary>Named settings that can be used on any axis. The stored center isn't included, because it's part of one axis's calibration.</summary>
public sealed record AxisPreset(string Name, CurveProfile Profile, int Deadband, int XSaturation, int YSaturation, int Curvature, bool IsBuiltIn = false)
{
    public AxisConfiguration WithCenter(int hallZero) => new(XSaturation, YSaturation, Deadband, Curvature, (byte)Profile, hallZero);

    public static AxisPreset From(string name, AxisConfiguration settings) => new(
        name, (CurveProfile)settings.Profile, settings.Deadband, settings.XSaturation, settings.YSaturation, settings.Curvature);

    /// <summary>The presets offered for every axis, after the one with the settings it originally had.</summary>
    public static IReadOnlyList<AxisPreset> BuiltInFor(X56Unit unit, AxisField axis) =>
    [
        Standard(unit, axis),
        new("Centered, straight", CurveProfile.S, 0, 1000, 1000, 500, true),
        new("Centered, gentle", CurveProfile.S, 0, 1000, 1000, 750, true),
        new("One-way, straight", CurveProfile.J, 0, 1000, 1000, 500, true),
        new("One-way, gentle", CurveProfile.J, 0, 1000, 1000, 750, true),
    ];

    // What the axes of one X56 (stick revision 0014, throttle 0015) had before we changed anything.
    private static AxisPreset Standard(X56Unit unit, AxisField axis)
    {
        var curvature = unit == X56Unit.Throttle ? 500 : axis.Name == "Rz" ? 800 : 586;
        var profile = unit == X56Unit.Throttle && axis.Name is ("X" or "Y" or "Z") ? CurveProfile.J : CurveProfile.S;
        return new("Standard for this axis", profile, 0, 1000, 1000, curvature, true);
    }
}

/// <summary>The user's own presets, each in its own JSON file. The file's name is the preset's name.</summary>
public sealed class PresetStore(string folder)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, RespectRequiredConstructorParameters = true, Converters = { new JsonStringEnumConverter(null, allowIntegerValues: false) },
    };

    private sealed record Contents(CurveProfile Profile, int Deadband, int XSaturation, int YSaturation, int Curvature);

    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "OpenX56", "Presets");

    public string Folder => folder;

    /// <returns>The presets by name, and the names of files that aren't usable presets.</returns>
    public (IReadOnlyList<AxisPreset> Presets, IReadOnlyList<string> Unusable) Load()
    {
        var presets = new List<AxisPreset>();
        var unusable = new List<string>();
        if (!Directory.Exists(folder)) return (presets, unusable);
        foreach (var path in Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.CurrentCultureIgnoreCase))
        {
            if (Read(path) is { } preset) presets.Add(preset); else unusable.Add(Path.GetFileName(path));
        }
        return (presets, unusable);
    }

    public bool Exists(string name) => File.Exists(PathFor(name));

    /// <returns>Null when a preset can have this name.</returns>
    public static string? FindNameProblem(string name) => NamedFiles.FindNameProblem(name, "preset");

    /// <exception cref="IOException">It couldn't be saved, or it exists and <paramref name="replace"/> is false.</exception>
    public void Save(AxisPreset preset, bool replace)
    {
        if (FindNameProblem(preset.Name) is { } problem) throw new ArgumentException(problem, nameof(preset));
        NamedFiles.Save(folder, preset.Name, JsonSerializer.Serialize(
            new Contents(preset.Profile, preset.Deadband, preset.XSaturation, preset.YSaturation, preset.Curvature), Options), replace);
    }

    private string PathFor(string name) => NamedFiles.PathFor(folder, name);

    private static AxisPreset? Read(string path)
    {
        try
        {
            if (JsonSerializer.Deserialize<Contents>(File.ReadAllText(path), Options) is not { } c) return null;
            var preset = new AxisPreset(Path.GetFileNameWithoutExtension(path), c.Profile, c.Deadband, c.XSaturation, c.YSaturation, c.Curvature);
            return ResponseTable.FindShapeProblem(preset.WithCenter(0)) is null ? preset : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }
}
