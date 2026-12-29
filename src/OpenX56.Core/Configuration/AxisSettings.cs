using System.ComponentModel;
using OpenX56.Core.Input;
using OpenX56.Core.Windows;

namespace OpenX56.Core.Configuration;

/// <param name="Settings">Null when the read failed.</param>
/// <param name="Problem">Why the read failed; null when it worked.</param>
public sealed record AxisReading(AxisConfiguration? Settings, string? Problem);

/// <summary>Reads one axis's settings after checking that it's safe to ask.</summary>
public static class AxisSettings
{
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(2);

    public static async Task<AxisReading> ReadAsync(X56Unit unit, AxisField axis)
    {
        // The profiler uses the same messages, so we could mistake its replies for ours.
        if (LogitechProfiler.IsRunning) return new(null, "Close the Logitech X56 profiler first, including its icon near the clock.");
        try
        {
            if (HidDevice.FindX56().FirstOrDefault(d => d.IsConfiguration && d.Unit == unit) is not { } device)
                return new(null, $"The {unit.ToString().ToLowerInvariant()} wasn't found.");
            if (await AxisConfigurationReader.ReadAsync(device, axis, ReplyTimeout) is not { } reply)
                return new(null, "No reply arrived.");
            return AxisMessages.Parse(axis, reply) is { } settings
                ? new(settings, null)
                : new(null, "The reply wasn't in the expected layout.");
        }
        catch (Exception e) when (e is IOException or Win32Exception or InvalidOperationException)
        {
            return new(null, e.Message);
        }
    }
}
