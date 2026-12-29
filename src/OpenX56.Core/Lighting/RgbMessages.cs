namespace OpenX56.Core.Lighting;

/// <summary>
/// Builds the lighting messages. The format comes from the unofficial x56linux protocol notes.
/// The "set color" message has been confirmed on a stick (revision 0014) and a throttle (0015).
/// </summary>
public static class RgbMessages
{
    public const byte ColorReportId = 0x09;

    public static FeatureMessage SetColor(RgbColor color) =>
        FeatureMessage.Create("Set color", ColorReportId, 0x00, 0x03, color.Red, color.Green, color.Blue);

    /// <summary>The full sequence from the notes, for previewing.</summary>
    public static IReadOnlyList<FeatureMessage> Build(RgbColor color) =>
    [
        SetColor(color),
        // The notes send this after a color, but only guess at its meaning ("end of config ?").
        // Both halves changed color without it, so we never send it.
        FeatureMessage.Create("Finish (from the notes; not needed, never sent)", 0x01, 0x01),
    ];

    /// <summary>Interprets a reply that has the same layout as the "set color" message.</summary>
    /// <returns>Null when the layout differs, because the reply format isn't documented.</returns>
    public static RgbColor? ReadColor(ReadOnlySpan<byte> report) =>
        report.Length >= 6 && report[..3].SequenceEqual<byte>([ColorReportId, 0x00, 0x03])
            ? new RgbColor(report[3], report[4], report[5])
            : null;
}
