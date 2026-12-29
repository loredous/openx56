using System.ComponentModel;
using OpenX56.Core;

namespace OpenX56.Cli;

/// <summary>Printing shared by the commands that exchange messages with the X56.</summary>
internal static class Output
{
    private const int GeneralFailure = 31;

    public static IReadOnlyList<X56Unit> Units(X56Unit? selected) => selected is { } only ? [only] : X56Ids.AllUnits;

    public static void PrintMessage(FeatureMessage message)
    {
        Console.WriteLine($"{message.Purpose}");
        Console.WriteLine($"  HID feature report 0x{message.ReportId:X2}, {message.Bytes.Count} bytes");
        PrintBytes([.. message.Bytes]);
    }

    public static void PrintBytes(byte[] bytes)
    {
        for (var at = 0; at < bytes.Length; at += 16)
            Console.WriteLine($"  {at:X2}: {BitConverter.ToString(bytes, at, Math.Min(16, bytes.Length - at)).Replace('-', ' ')}");
    }

    /// <summary>Runs a device call, printing why it failed if it does.</summary>
    public static bool TryDevice(X56Unit unit, Action action)
    {
        try
        {
            action();
            return true;
        }
        // Windows' own text for this wrongly suggests that the hardware is broken.
        catch (Win32Exception e) when (e.NativeErrorCode == GeneralFailure)
        {
            Console.WriteLine($"{unit}: the request failed (Windows error 31); this X56 may not support it");
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            Console.WriteLine($"{unit}: the request failed ({e.Message})");
        }
        return false;
    }
}
