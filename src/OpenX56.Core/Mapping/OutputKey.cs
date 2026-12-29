namespace OpenX56.Core.Mapping;

public enum MouseButton { Left, Right, Middle, Back, Forward }

/// <summary>
/// A key or mouse button that a control can press. Keys are known by their position (scan code), because many
/// games read that instead of the character. Their names are the ones on a US keyboard.
/// </summary>
public sealed record OutputKey(string Name, int ScanCode, bool IsExtended, MouseButton? Mouse = null)
{
    public static IReadOnlyList<OutputKey> All { get; } = [.. Build()];

    private static readonly Dictionary<string, OutputKey> ByName = All.ToDictionary(k => k.Name, StringComparer.OrdinalIgnoreCase);

    public static OutputKey? Find(string name) => ByName.GetValueOrDefault(name);

    public static OutputKey? Find(int scanCode, bool isExtended) =>
        All.FirstOrDefault(k => k.Mouse is null && k.ScanCode == scanCode && k.IsExtended == isExtended);

    private static IEnumerable<OutputKey> Build()
    {
        // Each row is a run of neighboring scan codes.
        (int First, string Names)[] runs =
        [
            (0x1E, "A S D F G H J K L"), (0x10, "Q W E R T Y U I O P"), (0x2C, "Z X C V B N M"), (0x02, "1 2 3 4 5 6 7 8 9 0 - ="),
            (0x3B, "F1 F2 F3 F4 F5 F6 F7 F8 F9 F10"), (0x57, "F11 F12"), (0x64, "F13 F14 F15 F16 F17 F18 F19 F20 F21 F22 F23"), (0x76, "F24"),
            (0x1A, "[ ]"), (0x27, "; ' `"), (0x2B, "\\"), (0x33, ", . /"),
        ];
        var keys = runs.SelectMany(run => run.Names.Split(' ').Select((name, i) => new OutputKey(name, run.First + i, false))).ToList();
        var letters = keys.Where(k => k.Name.Length == 1 && char.IsLetter(k.Name[0])).OrderBy(k => k.Name, StringComparer.Ordinal).ToList();
        return
        [
            .. letters, .. keys.Except(letters),
            new("Space", 0x39, false), new("Enter", 0x1C, false), new("Esc", 0x01, false), new("Tab", 0x0F, false), new("Backspace", 0x0E, false),
            new("Left Shift", 0x2A, false), new("Right Shift", 0x36, false), new("Left Ctrl", 0x1D, false), new("Right Ctrl", 0x1D, true),
            new("Left Alt", 0x38, false), new("Right Alt", 0x38, true), new("Left Windows", 0x5B, true), new("Right Windows", 0x5C, true), new("Menu", 0x5D, true),
            new("Up", 0x48, true), new("Down", 0x50, true), new("Left", 0x4B, true), new("Right", 0x4D, true),
            new("Insert", 0x52, true), new("Delete", 0x53, true), new("Home", 0x47, true), new("End", 0x4F, true), new("Page Up", 0x49, true), new("Page Down", 0x51, true),
            new("Num 0", 0x52, false), new("Num 1", 0x4F, false), new("Num 2", 0x50, false), new("Num 3", 0x51, false), new("Num 4", 0x4B, false),
            new("Num 5", 0x4C, false), new("Num 6", 0x4D, false), new("Num 7", 0x47, false), new("Num 8", 0x48, false), new("Num 9", 0x49, false),
            new("Num .", 0x53, false), new("Num +", 0x4E, false), new("Num -", 0x4A, false), new("Num *", 0x37, false), new("Num /", 0x35, true), new("Num Enter", 0x1C, true),
            new("Caps Lock", 0x3A, false), new("Num Lock", 0x45, false), new("Scroll Lock", 0x46, false), new("Print Screen", 0x37, true),
            new("Mouse left", 0, false, MouseButton.Left), new("Mouse right", 0, false, MouseButton.Right), new("Mouse middle", 0, false, MouseButton.Middle),
            new("Mouse back", 0, false, MouseButton.Back), new("Mouse forward", 0, false, MouseButton.Forward),
        ];
    }
}
