using System.Buffers.Binary;
using OpenX56.Core.Input;

namespace OpenX56.Core.Configuration;

/// <summary>What changing an axis sends, in order.</summary>
public sealed record AxisChangePlan(FeatureMessage Start, byte[] Table, FeatureMessage End, FeatureMessage Settings, FeatureMessage Finish)
{
    public IReadOnlyList<FeatureMessage> Messages => [Start, End, Settings, Finish];
}

/// <summary>
/// Builds the messages that change an axis's settings. Use <see cref="AxisChanger"/> to send them safely.
/// The format comes from the unofficial x56linux protocol notes and a USB recording of the Logitech profiler.
/// </summary>
public static class AxisChange
{
    public const int Maximum = 1000;

    /// <summary>
    /// A fixed message that the notes call "unknown, end of config ?". It names no axis, so it may affect the whole half.
    /// </summary>
    public static FeatureMessage Finish { get; } = FeatureMessage.Create("Finish", 0x01, 0x01);

    /// <summary>Builds everything needed for a change to take effect.</summary>
    public static AxisChangePlan Build(AxisField axis, AxisConfiguration settings)
    {
        if (FindProblem(axis, settings) is { } problem) throw new ArgumentException(problem, nameof(settings));
        var id = (byte)axis.Usage;
        return new(
            FeatureMessage.Create($"Start the table for {axis.Name} ({axis.Label})", 0x0B, 0x03, 0x00, id),
            ResponseTable.Build(axis, settings),
            FeatureMessage.Create("End the table", 0x0B, 0x04, 0x00, id),
            SettingsMessage(axis, settings),
            Finish);
    }

    /// <summary>The message that stores the settings. On its own it has no effect on the axis.</summary>
    /// <param name="settings">Every setting, because the message replaces them all.</param>
    public static FeatureMessage SettingsMessage(AxisField axis, AxisConfiguration settings)
    {
        if (!AxisMessages.IsDocumented(axis)) throw new ArgumentException($"{axis.Label} has no documented settings.", nameof(axis));
        if (FindProblem(settings) is { } problem) throw new ArgumentException(problem, nameof(settings));

        var id = (byte)axis.Usage;
        byte[] apply = [0x0B, 0x01, 0x00, id, 0x00, 0x01, 0x00, id, .. new byte[8], settings.Profile, 0, 0];
        Put(8, settings.XSaturation);
        Put(10, settings.YSaturation);
        Put(12, settings.Deadband);
        Put(14, settings.Curvature);
        Put(17, settings.HallZero);
        return FeatureMessage.Create($"Store all settings for {axis.Name} ({axis.Label})", apply);

        void Put(int at, int value) => BinaryPrimitives.WriteUInt16BigEndian(apply.AsSpan(at), (ushort)value);
    }

    /// <returns>Null when we can make this change.</returns>
    public static string? FindProblem(AxisField axis, AxisConfiguration settings) =>
        FindProblem(settings) ?? ResponseTable.FindProblem(axis, settings);

    /// <returns>Null when every setting is in range.</returns>
    public static string? FindProblem(AxisConfiguration settings) => settings switch
    {
        { XSaturation: < 0 or > Maximum } or { YSaturation: < 0 or > Maximum } or { Deadband: < 0 or > Maximum } or { Curvature: < 0 or > Maximum }
            => $"Saturation, deadband and curvature must be from 0 to {Maximum}.",
        { Profile: > 1 } => "The profile must be S or J.",
        { HallZero: < 0 or > ushort.MaxValue } => $"The stored center must be from 0 to {ushort.MaxValue}.",
        _ => null,
    };
}
