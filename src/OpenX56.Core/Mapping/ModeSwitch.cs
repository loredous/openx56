using System.Text.Json;
using System.Text.Json.Serialization;
using OpenX56.Core.Configuration;
using OpenX56.Core.Input;

namespace OpenX56.Core.Mapping;

/// <summary>The positions of the throttle's Mode switch, named as on the hardware.</summary>
public enum ModePosition { M1, M2, S1 }

/// <summary>The Mode switch chooses which profile is in use, so it can't press keys itself.</summary>
public static class ModeSwitch
{
    public static IReadOnlyList<ModePosition> Positions { get; } = Enum.GetValues<ModePosition>();

    /// <returns>Null for any other control.</returns>
    public static ModePosition? FromControl(string control) => control switch
    {
        "Mode M1" => ModePosition.M1,
        "Mode M2" => ModePosition.M2,
        "Mode M3" => ModePosition.S1,
        _ => null,
    };

    /// <returns>Null on the stick, and while the switch is between two positions.</returns>
    public static ModePosition? Read(ControllerState state) =>
        state.PressedButtons.Select(b => state.Layout.ButtonNames[b - 1]).OfType<string>().Select(FromControl).FirstOrDefault(p => p is not null);
}

/// <summary>Remembers the name of the profile that each position of the Mode switch uses.</summary>
public sealed class ModeStore(string folder)
{
    private const int Version = 1;
    private const string Name = "Mode switch";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private sealed record Contents(int Version, string? M1, string? M2, string? S1);

    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "OpenX56");

    /// <returns>Null when nothing has been saved, or it can't be used.</returns>
    public (IReadOnlyDictionary<ModePosition, string>? Profiles, string? Problem) Load()
    {
        var path = NamedFiles.PathFor(folder, Name);
        if (!File.Exists(path)) return (null, null);
        try
        {
            if (JsonSerializer.Deserialize<Contents>(File.ReadAllText(path), Options) is { Version: Version } c)
            {
                (ModePosition, string?)[] all = [(ModePosition.M1, c.M1), (ModePosition.M2, c.M2), (ModePosition.S1, c.S1)];
                return (all.Where(p => p.Item2 is not null).ToDictionary(p => p.Item1, p => p.Item2!), null);
            }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { }
        return (null, $"{Name}.json couldn't be used, so every position has the same profile.");
    }

    /// <exception cref="IOException">It couldn't be saved.</exception>
    public void Save(IReadOnlyDictionary<ModePosition, string> profiles) => NamedFiles.Save(folder, Name, JsonSerializer.Serialize(new Contents(Version,
        profiles.GetValueOrDefault(ModePosition.M1), profiles.GetValueOrDefault(ModePosition.M2), profiles.GetValueOrDefault(ModePosition.S1)), Options), replace: true);
}
