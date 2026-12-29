namespace OpenX56.Core.Lighting;

/// <summary>A HID feature report. The first byte is the report ID.</summary>
public sealed record FeatureMessage(string Purpose, IReadOnlyList<byte> Bytes)
{
    public byte ReportId => Bytes[0];
}

/// <summary>
/// Builds the lighting messages. The format comes from the unofficial x56linux protocol notes.
/// The "set colour" message has been confirmed on a stick (revision 0014) and a throttle (0015).
/// </summary>
public static class RgbMessages
{
    public const int Length = 64;
    public const byte ColorReportId = 0x09;

    public static FeatureMessage SetColor(RgbColor color) =>
        new("Set colour", Pad(ColorReportId, 0x00, 0x03, color.Red, color.Green, color.Blue));

    /// <summary>The full sequence from the notes, for previewing.</summary>
    public static IReadOnlyList<FeatureMessage> Build(RgbColor color) =>
    [
        SetColor(color),
        // The notes send this after a colour, but only guess at its meaning ("end of config ?").
        // Both halves changed colour without it, so we never send it.
        new("Finish (from the notes; not needed, never sent)", Pad(0x01, 0x01)),
    ];

    /// <summary>Interprets a reply that has the same layout as the "set colour" message.</summary>
    /// <returns>Null when the layout differs, because the reply format isn't documented.</returns>
    public static RgbColor? ReadColor(ReadOnlySpan<byte> report) =>
        report.Length >= 6 && report[..3].SequenceEqual<byte>([ColorReportId, 0x00, 0x03])
            ? new RgbColor(report[3], report[4], report[5])
            : null;

    /// <summary>Compares messages with the feature reports a device declares.</summary>
    /// <param name="declared">Total length, including the ID byte, for each report ID.</param>
    /// <returns>The mismatches; empty when every message fits.</returns>
    public static IReadOnlyList<string> Check(IEnumerable<FeatureMessage> messages, IReadOnlyDictionary<byte, int> declared)
    {
        var problems = new List<string>();
        foreach (var message in messages)
        {
            if (!declared.TryGetValue(message.ReportId, out var length))
                problems.Add($"the device doesn't declare message 0x{message.ReportId:X2}");
            else if (length != message.Bytes.Count)
                problems.Add($"message 0x{message.ReportId:X2} is {message.Bytes.Count} bytes, but the device declares {length}");
        }
        return problems;
    }

    private static byte[] Pad(params ReadOnlySpan<byte> start)
    {
        var bytes = new byte[Length];
        start.CopyTo(bytes);
        return bytes;
    }
}
