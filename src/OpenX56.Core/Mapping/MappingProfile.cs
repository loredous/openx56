using System.Text.Json;
using System.Text.Json.Serialization;
using OpenX56.Core.Configuration;
using OpenX56.Core.Input;

namespace OpenX56.Core.Mapping;

/// <summary>Hold keeps the keys down for as long as the control is on. Tap presses them once, briefly.</summary>
public enum PressStyle { Hold, Tap }

/// <param name="Control">The control's name from <see cref="MappableControls"/>.</param>
/// <param name="Keys">Names of <see cref="OutputKey"/>s, in the order they're pressed.</param>
public sealed record ControlMapping(X56Unit Unit, string Control, IReadOnlyList<string> Keys, PressStyle Press = PressStyle.Hold);

public sealed record MappingProfile(string Name, IReadOnlyList<ControlMapping> Mappings)
{
    /// <returns>Null when every mapping can be used.</returns>
    public string? FindProblem()
    {
        var seen = new HashSet<(X56Unit, string)>();
        foreach (var m in Mappings)
        {
            if (m is null || !Enum.IsDefined(m.Unit) || !Enum.IsDefined(m.Press) || m.Control is null || !MappableControls.For(m.Unit).Contains(m.Control)) return "It has a control that isn't known.";
            if (!seen.Add((m.Unit, m.Control))) return $"{m.Control} is in it twice.";
            if (m.Keys is not { Count: > 0 } || m.Keys.Any(k => k is null || OutputKey.Find(k) is null)) return $"{m.Control} has a key that isn't known.";
        }
        return null;
    }
}

/// <summary>The controls that can press keys: every named button except the Mode switch, and the POV hat's four directions.</summary>
public static class MappableControls
{
    /// <summary>Clockwise from up.</summary>
    internal static IReadOnlyList<string> PovNames { get; } = ["POV up", "POV right", "POV down", "POV left"];

    public static IReadOnlyList<string> For(X56Unit unit)
    {
        var layout = ReportLayout.For(unit);
        return [.. layout.ButtonNames.OfType<string>().Where(IsMappable), .. layout.Hat is null ? [] : PovNames];
    }

    private static bool IsMappable(string name) => ModeSwitch.FromControl(name) is null;

    /// <summary>What's on now. A diagonal on the POV counts as both of its directions.</summary>
    public static IReadOnlySet<string> Pressed(ControllerState state)
    {
        var on = state.PressedButtons.Select(b => state.Layout.ButtonNames[b - 1]).OfType<string>().Where(IsMappable).ToHashSet();
        if (state.Hat is HatDirection.Up or HatDirection.UpLeft or HatDirection.UpRight) on.Add(PovNames[0]);
        if (state.Hat is HatDirection.Right or HatDirection.UpRight or HatDirection.DownRight) on.Add(PovNames[1]);
        if (state.Hat is HatDirection.Down or HatDirection.DownLeft or HatDirection.DownRight) on.Add(PovNames[2]);
        if (state.Hat is HatDirection.Left or HatDirection.UpLeft or HatDirection.DownLeft) on.Add(PovNames[3]);
        return on;
    }
}

/// <summary>Mapping profiles, each in its own JSON file. The file's name is the profile's name.</summary>
public sealed class ProfileStore(string folder)
{
    private const int Version = 1;

    // A file from a later version may mean something this one doesn't understand, so unknown parts make it unusable.
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(null, allowIntegerValues: false) },
    };

    private sealed record Contents(int Version, IReadOnlyList<ControlMapping> Mappings);

    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "OpenX56", "Profiles");

    public static string? FindNameProblem(string name) => NamedFiles.FindNameProblem(name, "profile");

    public bool Exists(string name) => File.Exists(NamedFiles.PathFor(folder, name));

    /// <returns>The profiles, last changed first, and the names of files that aren't usable profiles.</returns>
    public (IReadOnlyList<MappingProfile> Profiles, IReadOnlyList<string> Unusable) Load()
    {
        var profiles = new List<MappingProfile>();
        var unusable = new List<string>();
        if (!Directory.Exists(folder)) return (profiles, unusable);
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc))
        {
            if (Read(file.FullName) is { } profile) profiles.Add(profile); else unusable.Add(file.Name);
        }
        return (profiles, unusable);
    }

    /// <exception cref="IOException">It couldn't be saved, or it exists and <paramref name="replace"/> is false.</exception>
    public void Save(MappingProfile profile, bool replace)
    {
        if ((FindNameProblem(profile.Name) ?? profile.FindProblem()) is { } problem) throw new ArgumentException(problem, nameof(profile));
        NamedFiles.Save(folder, profile.Name, JsonSerializer.Serialize(new Contents(Version, profile.Mappings), Options), replace);
    }

    private static MappingProfile? Read(string path)
    {
        try
        {
            if (JsonSerializer.Deserialize<Contents>(File.ReadAllText(path), Options) is not { Version: Version, Mappings: not null } c) return null;
            var profile = new MappingProfile(Path.GetFileNameWithoutExtension(path), c.Mappings);
            return profile.FindProblem() is null ? profile : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }
}
