using System.ComponentModel;
using OpenX56.Core.Windows;

namespace OpenX56.Core.Lighting;

/// <param name="Accepted">Whether Windows accepted the message. Only a person can confirm the light changed.</param>
public sealed record SendResult(bool Accepted, string Message);

/// <summary>Sends a color to one half after checking that it's safe to do so.</summary>
public static class ColorSender
{
    public static SendResult Send(RgbColor color, X56Unit unit)
    {
        var name = unit.ToString().ToLowerInvariant();
        // The profiler controls the same lights, so it could undo the change.
        if (LogitechProfiler.IsRunning) return new(false, LogitechProfiler.CloseItFirst);
        try
        {
            if (HidDevice.FindX56().FirstOrDefault(d => d.IsConfiguration && d.Unit == unit) is not { } device)
                return new(false, $"Nothing sent. The {name} wasn't found.");
            HidDevice.SendColor(device, color);
            return new(true, $"Sent {color} to the {name}.");
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return new(false, $"Couldn't confirm the change, so check the {name}'s color. {e.Message}");
        }
    }
}
