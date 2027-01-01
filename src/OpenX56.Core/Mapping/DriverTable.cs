using System.Buffers.Binary;
using OpenX56.Core.Input;

namespace OpenX56.Core.Mapping;

/// <param name="TableVersion">The version of <see cref="DriverTable"/> that the driver takes.</param>
/// <param name="Entries">How many mappings it's using. 0 means that mapping is off.</param>
public sealed record DriverStatus(int TableVersion, int Entries)
{
    public const byte ReportId = 5;
}

/// <summary>
/// The table of mappings that the OpenX56 driver uses. Its layout is in the driver's Mapper.h: a header, then an entry for each control in
/// each position of the Mode switch.
/// </summary>
public static class DriverTable
{
    public const int Version = 1, MaxKeys = 8;
    private const uint Magic = 0x4D363558; // "X56M"
    private const int HeaderLength = 8, EntryLength = 4 + MaxKeys, FirstPov = 60;
    public const byte ReportId = 4;
    private const byte FirstMouseButton = 0xF1;

    private static readonly Dictionary<string, byte> Usages = BuildUsages();

    /// <summary>With the report's ID and the table's length, and room for every control in every position.</summary>
    public static int ReportLength { get; } =
        3 + HeaderLength + EntryLength * ModeSwitch.Positions.Count * X56Ids.AllUnits.Sum(u => MappableControls.For(u).Count);

    /// <summary>A table that turns mapping off.</summary>
    public static byte[] Empty { get; } = Build(new Dictionary<ModePosition, MappingProfile>()).Table;

    /// <returns>The table, and the controls that were left out because they press too many keys.</returns>
    public static (byte[] Table, IReadOnlyList<string> TooLong) Build(IReadOnlyDictionary<ModePosition, MappingProfile> profiles)
    {
        var entries = new List<byte[]>();
        var tooLong = new List<string>();
        foreach (var (mode, profile) in profiles.OrderBy(p => p.Key))
        {
            foreach (var mapping in profile.Mappings)
            {
                if (mapping.Keys.Count > MaxKeys) { tooLong.Add(mapping.Control); continue; }
                byte[] keys = [.. mapping.Keys.Select(Usage)];
                entries.Add([(byte)mode, (byte)mapping.Unit, IndexOf(mapping.Unit, mapping.Control), (byte)(mapping.Press == PressStyle.Tap ? 1 : 0), .. keys, .. new byte[MaxKeys - keys.Length]]);
            }
        }
        var header = new byte[HeaderLength];
        BinaryPrimitives.WriteUInt32LittleEndian(header, Magic);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), Version);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6), (ushort)entries.Count);
        return ([.. header, .. entries.SelectMany(e => e)], [.. tooLong.Distinct()]);
    }

    public static byte[] ToReport(byte[] table)
    {
        var report = new byte[ReportLength];
        if (table.Length > report.Length - 3) throw new ArgumentException("The table is too long.", nameof(table));
        report[0] = ReportId;
        BinaryPrimitives.WriteUInt16LittleEndian(report.AsSpan(1), (ushort)table.Length);
        table.CopyTo(report, 3);
        return report;
    }

    /// <summary>The key's number on the USB keyboard page, or the driver's own number for a mouse button.</summary>
    public static byte Usage(string key) =>
        OutputKey.Find(key) is not { } known ? throw new ArgumentException($"There's no key named {key}.", nameof(key))
        : known.Mouse is { } button ? (byte)(FirstMouseButton + (int)button)
        : Usages[known.Name];

    private static byte IndexOf(X56Unit unit, string control)
    {
        var button = ReportLayout.For(unit).ButtonNames.ToList().IndexOf(control);
        if (button >= 0) return (byte)button;
        var pov = MappableControls.PovNames.ToList().IndexOf(control);
        return pov >= 0 ? (byte)(FirstPov + pov) : throw new ArgumentException($"There's no control named {control}.", nameof(control));
    }

    private static Dictionary<string, byte> BuildUsages()
    {
        // Each row is a run of neighboring numbers, from the USB HID Usage Tables.
        (byte First, string[] Names)[] runs =
        [
            (0x04, "A B C D E F G H I J K L M N O P Q R S T U V W X Y Z 1 2 3 4 5 6 7 8 9 0".Split(' ')),
            (0x28, ["Enter", "Esc", "Backspace", "Tab", "Space", "-", "=", "[", "]", "\\"]),
            (0x33, [";", "'", "`", ",", ".", "/", "Caps Lock", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12", "Print Screen", "Scroll Lock"]),
            (0x49, ["Insert", "Home", "Page Up", "Delete", "End", "Page Down", "Right", "Left", "Down", "Up", "Num Lock", "Num /", "Num *", "Num -", "Num +", "Num Enter",
                "Num 1", "Num 2", "Num 3", "Num 4", "Num 5", "Num 6", "Num 7", "Num 8", "Num 9", "Num 0", "Num ."]),
            (0x65, ["Menu"]),
            (0x68, ["F13", "F14", "F15", "F16", "F17", "F18", "F19", "F20", "F21", "F22", "F23", "F24"]),
            (0xE0, ["Left Ctrl", "Left Shift", "Left Alt", "Left Windows", "Right Ctrl", "Right Shift", "Right Alt", "Right Windows"]),
        ];
        return runs.SelectMany(run => run.Names.Select((name, i) => (name, Usage: (byte)(run.First + i)))).ToDictionary(k => k.name, k => k.Usage);
    }
}
