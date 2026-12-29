using System.Buffers.Binary;
using OpenX56.Core.Input;

namespace OpenX56.Core.Configuration;

/// <summary>An axis's stored settings. Saturation, deadband and curvature run from 0 to 1000.</summary>
/// <param name="Profile">1 is "J", where the curve starts at one end, and 0 is "S", where it starts in the middle.</param>
/// <param name="HallZero">The stored center position of a Hall-effect axis; 0 on other axes.</param>
public sealed record AxisConfiguration(
    int XSaturation, int YSaturation, int Deadband, int Curvature, byte Profile, int HallZero);

/// <summary>
/// Messages for reading axis settings, from the unofficial x56linux protocol notes. Confirmed for
/// every documented axis on a stick (revision 0014) and a throttle (0015). None of these changes settings.
/// </summary>
public static class AxisMessages
{
    /// <summary>Can be read directly. On a stick (revision 0014) the reply contained settings for the X axis.</summary>
    public const byte FirstAxisReportId = 0x08;

    // 0x0B carries both requests (0B 02) and changes (0B 01), so the second byte matters a great deal.
    private const byte AxisReportId = 0x0B, ReadCommand = 0x02, ReplyReportId = 0xFF;
    private const int Maximum = 1000, BlockLength = 19, FirstAxisBlockOffset = 19;

    /// <summary>The axes the notes document. The mini-sticks aren't among them.</summary>
    public static bool IsDocumented(AxisField axis) => axis.Usage is not (0x33 or 0x34);

    /// <summary>Asks for one axis's settings. The answer arrives later as an input report.</summary>
    public static FeatureMessage Request(AxisField axis) => IsDocumented(axis)
        ? FeatureMessage.Create($"Request settings for {axis.Name} ({axis.Label})", AxisReportId, ReadCommand, 0x00, (byte)axis.Usage)
        : throw new ArgumentException($"{axis.Label} has no documented settings.", nameof(axis));

    public static bool IsReplyFor(AxisField axis, ReadOnlySpan<byte> report) =>
        report.Length > BlockLength && report[0] == ReplyReportId && IsBlockFor(axis, report[1..]);

    /// <summary>Interprets the reply to <see cref="Request"/>.</summary>
    /// <returns>Null when it isn't a reply for this axis, or a setting is out of range.</returns>
    public static AxisConfiguration? Parse(AxisField axis, ReadOnlySpan<byte> report) =>
        IsReplyFor(axis, report) ? ParseBlock(report[1..]) : null;

    /// <summary>
    /// Looks for a settings block in a <see cref="FirstAxisReportId"/> report. The block lies beyond the
    /// length the device declares, and a throttle returned unrelated data there, so null is a normal result.
    /// </summary>
    public static AxisConfiguration? ParseFirstAxis(AxisField axis, ReadOnlySpan<byte> report) =>
        report.Length >= FirstAxisBlockOffset + BlockLength && IsBlockFor(axis, report[FirstAxisBlockOffset..])
            ? ParseBlock(report[FirstAxisBlockOffset..])
            : null;

    private static bool IsBlockFor(AxisField axis, ReadOnlySpan<byte> block) =>
        block[..3].SequenceEqual<byte>([AxisReportId, ReadCommand, 0x00]) && block[3] == axis.Usage;

    private static AxisConfiguration? ParseBlock(ReadOnlySpan<byte> block)
    {
        var settings = new AxisConfiguration(
            Word(block[8..]), Word(block[10..]), Word(block[12..]), Word(block[14..]), block[16], Word(block[17..]));
        return settings is { XSaturation: <= Maximum, YSaturation: <= Maximum, Deadband: <= Maximum, Curvature: <= Maximum, Profile: <= 1 }
            ? settings
            : null;

        static int Word(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt16BigEndian(data);
    }
}
