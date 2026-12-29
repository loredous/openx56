using System.ComponentModel;
using System.Diagnostics;
using OpenX56.Core;
using OpenX56.Core.Lighting;
using OpenX56.Core.Windows;

namespace OpenX56.Cli;

internal static class RgbCommand
{
    public static bool Run(RgbOptions options) => options.Action switch
    {
        RgbAction.Read => Read(options.Unit),
        RgbAction.Send => Send(options.Color!.Value, options.Unit!.Value),
        _ => DryRun(options.Color!.Value, options.Unit),
    };

    /// <returns>Whether Windows accepted the message. Only a person can confirm that the light changed.</returns>
    private static bool Send(RgbColor color, X56Unit unit)
    {
        // The profiler controls the same lights, so it could undo the change or confuse the result.
        var profilers = Process.GetProcessesByName("X56_Profiler");
        foreach (var profiler in profilers) profiler.Dispose();
        if (profilers.Length > 0)
        {
            Console.Error.WriteLine("Nothing sent. Close the Logitech X56 profiler first, including its icon near the clock.");
            return false;
        }
        var name = unit.ToString().ToLowerInvariant();
        if (HidDevice.FindX56().FirstOrDefault(d => d.IsConfiguration && d.Unit == unit) is not { } device)
        {
            Console.Error.WriteLine($"Nothing sent. The {name}'s configuration interface wasn't found.");
            return false;
        }

        Console.WriteLine($"Sending colour {color} to the {name}, once:");
        PrintBytes([.. RgbMessages.SetColor(color).Bytes]);
        try
        {
            HidDevice.SendColor(device, color);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            Console.Error.WriteLine($"The send failed, so check whether the {name}'s colour changed. {e.Message}");
            return false;
        }
        Console.WriteLine($"Windows accepted the message. Look at the {name} to see whether the colour changed.");
        return true;
    }

    /// <returns>Whether every selected half answered with a colour we could interpret.</returns>
    private static bool Read(X56Unit? selected)
    {
        Console.WriteLine("Asking the X56 for its colour report. No settings are sent.");
        var devices = HidDevice.FindX56();
        var allRead = true;
        foreach (var unit in Units(selected))
        {
            Console.WriteLine();
            RgbColor? color = null;
            if (devices.FirstOrDefault(d => d.IsConfiguration && d.Unit == unit) is not { } device)
                Console.WriteLine($"{unit}: configuration interface not found");
            else
            {
                try
                {
                    var report = HidDevice.ReadColorReport(device);
                    color = RgbMessages.ReadColor(report);
                    Console.WriteLine($"{unit}: {(color is { } c ? $"reply looks like colour {c}" : "reply isn't in the expected colour layout")}");
                    PrintBytes(report);
                }
                // ERROR_GEN_FAILURE. Its Windows text wrongly suggests that the hardware is broken.
                catch (Win32Exception e) when (e.NativeErrorCode == 31)
                {
                    Console.WriteLine($"{unit}: the colour request failed (Windows error 31); this X56 may not support reading it");
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException)
                {
                    Console.WriteLine($"{unit}: no colour returned ({e.Message})");
                }
            }
            allRead &= color is not null;
        }
        return allRead;
    }

    /// <returns>Whether every selected half is connected and declares the messages.</returns>
    private static bool DryRun(RgbColor color, X56Unit? selected)
    {
        var messages = RgbMessages.Build(color);
        Console.WriteLine($"DRY RUN: nothing is sent to the X56. --send would send only message 1, to the half you choose. Colour {color}");
        for (var i = 0; i < messages.Count; i++)
        {
            Console.WriteLine();
            Console.WriteLine($"Message {i + 1}: {messages[i].Purpose}");
            Console.WriteLine($"  HID feature report 0x{messages[i].ReportId:X2}, {messages[i].Bytes.Count} bytes");
            PrintBytes([.. messages[i].Bytes]);
        }

        Console.WriteLine();
        var devices = HidDevice.FindX56();
        var allFit = true;
        foreach (var unit in Units(selected))
        {
            var problems = Check(devices.FirstOrDefault(d => d.IsConfiguration && d.Unit == unit), messages);
            allFit &= problems.Count == 0;
            Console.WriteLine($"{unit}: {(problems.Count == 0 ? "message IDs and sizes match this device" : string.Join("; ", problems))}");
        }
        return allFit;
    }

    private static IReadOnlyList<X56Unit> Units(X56Unit? selected) => selected is { } only ? [only] : X56Ids.AllUnits;

    private static void PrintBytes(byte[] bytes)
    {
        for (var at = 0; at < bytes.Length; at += 16)
            Console.WriteLine($"  {at:X2}: {BitConverter.ToString(bytes, at, Math.Min(16, bytes.Length - at)).Replace('-', ' ')}");
    }

    private static IReadOnlyList<string> Check(HidInterface? device, IReadOnlyList<FeatureMessage> messages)
    {
        if (device is null) return ["configuration interface not found, so the messages weren't checked"];
        try { return RgbMessages.Check(messages, HidDevice.GetFeatureReportLengths(device)); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return [$"couldn't check: {e.Message}"]; }
    }
}
