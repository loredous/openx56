namespace OpenX56.Core;

/// <summary>A HID feature report. The first byte is the report ID.</summary>
public sealed record FeatureMessage(string Purpose, IReadOnlyList<byte> Bytes)
{
    /// <summary>The size of every configuration message we build, including the ID byte.</summary>
    public const int Length = 64;

    public byte ReportId => Bytes[0];

    /// <summary>Creates a message padded with zeros to <see cref="Length"/>.</summary>
    internal static FeatureMessage Create(string purpose, params ReadOnlySpan<byte> start)
    {
        var bytes = new byte[Length];
        start.CopyTo(bytes);
        return new(purpose, bytes);
    }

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
}
