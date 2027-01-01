namespace OpenX56.Core.Input;

/// <summary>An axis in an input report. Bit offsets count from the report ID byte.</summary>
public sealed record AxisField(ushort Usage, string Name, string Label, int BitOffset, int BitSize)
{
    public int Maximum => (1 << BitSize) - 1;
}

public sealed record BitField(int BitOffset, int BitSize);

/// <summary>
/// Where each control sits in the X56 joystick input reports. These offsets come from the HID
/// descriptors of a stick at revision 0014 and a throttle at revision 0015; <c>doctor</c> compares
/// them with the descriptor of the connected device.
/// </summary>
public sealed record ReportLayout(
    X56Unit Unit, int ReportLength, IReadOnlyList<AxisField> Axes, BitField? Hat, int ButtonBitOffset, IReadOnlyList<string?> ButtonNames)
{
    public int ButtonCount => ButtonNames.Count;

    // Axis names are the HID usages. Labels and button names come from recording each physical control.
    public static ReportLayout Stick { get; } = new(X56Unit.Stick, 12,
    [
        new(0x30, "X", "Stick X", 8, 16),
        new(0x31, "Y", "Stick Y", 24, 16),
        new(0x35, "Rz", "Twist", 40, 12),
        new(0x33, "Rx", "Mini-stick X", 80, 8),
        new(0x34, "Ry", "Mini-stick Y", 88, 8),
    ], new BitField(52, 4), 56,
    [
        "Trigger", "A", "B", "Mini-stick press", "D", "Pinky lever",
        "H1 up", "H1 right", "H1 down", "H1 left",
        "H2 up", "H2 right", "H2 down", "H2 left",
        null, null, null, // Declared by the device, but no physical control was found for them.
    ]);

    public static ReportLayout Throttle { get; } = new(X56Unit.Throttle, 14,
    [
        new(0x30, "X", "Left throttle", 8, 10),
        new(0x31, "Y", "Right throttle", 18, 10),
        new(0x32, "Z", "Handle rotary, upper", 64, 8),
        new(0x35, "Rz", "Handle rotary, lower", 80, 8),
        new(0x36, "Slider", "Base rotary, left", 96, 8),
        new(0x37, "Dial", "Base rotary, right", 104, 8),
        new(0x33, "Rx", "Mini-stick X", 72, 8),
        new(0x34, "Ry", "Mini-stick Y", 88, 8),
    ], null, 28,
    [
        "E", "F", "G", "I", "H", // I really does come before H.
        "SW1", "SW2", "SW3", "SW4", "SW5", "SW6",
        "TGL1 up", "TGL1 down", "TGL2 up", "TGL2 down", "TGL3 up", "TGL3 down", "TGL4 up", "TGL4 down",
        "H3 up", "H3 right", "H3 down", "H3 left",
        "H4 up", "H4 right", "H4 down", "H4 left",
        "K1 rocker, direction 1", "K1 rocker, direction 2", // Direction 2 is the upper half in the app's picture.
        "Scroll forward", "Scroll back", "Mini-stick press", "Slide",
        "Mode M1", "Mode M2", "Mode M3",
    ]);

    public static ReportLayout For(X56Unit unit) => unit == X56Unit.Stick ? Stick : Throttle;

    /// <summary>For example "Button 5 (H)", or just "Button 15" when the control is unknown.</summary>
    public string DescribeButton(int button) =>
        ButtonNames[button - 1] is { } name ? $"Button {button} ({name})" : $"Button {button}";

    // The OpenX56 driver's joystick reports have this ID. Then come the controls as games see them, and the X56's own report.
    public const byte DriverReportId = 1;
    public int DriverReportLength => 2 * ReportLength - 1;

    /// <summary>Takes the X56's own report, with no buttons hidden, out of one from the OpenX56 driver.</summary>
    public byte[] FromDriver(ReadOnlySpan<byte> report)
    {
        if (report.Length != DriverReportLength || report[0] != DriverReportId) throw new ArgumentException("That isn't one of the OpenX56 driver's reports.", nameof(report));
        return [0, .. report[ReportLength..]];
    }

    public ControllerState Decode(ReadOnlySpan<byte> report)
    {
        if (report.Length != ReportLength)
            throw new ArgumentException($"{Unit} reports are {ReportLength} bytes, but this one is {report.Length}.", nameof(report));
        if (report[0] != 0)
            throw new ArgumentException($"Unexpected report ID {report[0]}; expected 0.", nameof(report));

        var axes = new int[Axes.Count];
        for (var i = 0; i < axes.Length; i++)
            axes[i] = (int)ReadBits(report, Axes[i].BitOffset, Axes[i].BitSize);

        var hat = Hat is null ? HatDirection.Centered : ToHat((int)ReadBits(report, Hat.BitOffset, Hat.BitSize));
        return new ControllerState(this, axes, hat, ReadBits(report, ButtonBitOffset, ButtonCount));
    }

    // The descriptor allows 1..8 and declares every other value as "no direction".
    private static HatDirection ToHat(int value) => value is >= 1 and <= 8 ? (HatDirection)value : HatDirection.Centered;

    private static ulong ReadBits(ReadOnlySpan<byte> data, int offset, int size)
    {
        ulong value = 0;
        for (var i = 0; i < size; i++)
        {
            var bit = offset + i;
            value |= (ulong)(data[bit / 8] >> (bit % 8) & 1) << i;
        }
        return value;
    }
}
