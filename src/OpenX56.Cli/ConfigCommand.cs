using System.ComponentModel;
using OpenX56.Core;
using OpenX56.Core.Configuration;
using OpenX56.Core.Input;
using OpenX56.Core.Windows;

namespace OpenX56.Cli;

internal static class ConfigCommand
{
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(2);

    public static async Task<bool> RunAsync(ConfigOptions options, CancellationToken cancel) => options.Action switch
    {
        ConfigAction.Read => ReadFirstAxis(options.Unit),
        ConfigAction.Request => await RequestAsync(options.Unit!.Value, options.Axis!, cancel),
        _ => Preview(options.Unit!.Value, options.Axis!),
    };

    private static bool ReadFirstAxis(X56Unit? selected)
    {
        Console.WriteLine("Asking the X56 for its first-axis settings report. No settings are sent.");
        var devices = HidDevice.FindX56();
        var allRead = true;
        foreach (var unit in Output.Units(selected))
        {
            Console.WriteLine();
            var device = devices.FirstOrDefault(d => d.IsConfiguration && d.Unit == unit);
            allRead &= device is not null && Output.TryDevice(unit, () =>
            {
                var report = HidDevice.ReadFirstAxisReport(device);
                Console.WriteLine($"{unit}: received this reply");
                Output.PrintBytes(report);
                var axis = ReportLayout.For(unit).Axes[0];
                if (AxisMessages.ParseFirstAxis(axis, report) is { } settings) PrintSettings(axis, settings);
                else Console.WriteLine("  No recognizable axis settings in this reply.");
            });
            if (device is null) Console.WriteLine($"{unit}: configuration interface not found");
        }
        return allRead;
    }

    private static bool Preview(X56Unit unit, AxisField axis)
    {
        var message = AxisMessages.Request(axis);
        Console.WriteLine($"DRY RUN: nothing is sent to the {unit.ToString().ToLowerInvariant()}.");
        Console.WriteLine();
        Output.PrintMessage(message);
        Console.WriteLine();
        if (HidDevice.FindX56().FirstOrDefault(d => d.IsConfiguration && d.Unit == unit) is not { } device)
        {
            Console.WriteLine($"{unit}: configuration interface not found, so the message wasn't checked");
            return false;
        }
        IReadOnlyList<string> problems = [];
        if (!Output.TryDevice(unit, () => problems = FeatureMessage.Check([message], HidDevice.GetFeatureReportLengths(device)))) return false;
        Console.WriteLine($"{unit}: {(problems.Count == 0 ? "message ID and size match this device" : string.Join("; ", problems))}");
        return problems.Count == 0;
    }

    private static async Task<bool> RequestAsync(X56Unit unit, AxisField axis, CancellationToken cancel)
    {
        if (LogitechProfiler.IsRunning)
        {
            Console.Error.WriteLine(LogitechProfiler.CloseItFirst);
            return false;
        }
        if (HidDevice.FindX56().FirstOrDefault(d => d.IsConfiguration && d.Unit == unit) is not { } device)
        {
            Console.Error.WriteLine($"Nothing sent. The {unit.ToString().ToLowerInvariant()} wasn't found.");
            return false;
        }

        Console.WriteLine($"Sending one request to the {unit.ToString().ToLowerInvariant()}:");
        Output.PrintMessage(AxisMessages.Request(axis));
        Console.WriteLine();
        byte[]? reply;
        try { reply = await AxisConfigurationReader.ReadAsync(device, axis, ReplyTimeout, cancel); }
        catch (Exception e) when (e is IOException or Win32Exception or InvalidOperationException)
        {
            Console.Error.WriteLine($"The request failed. {e.Message}");
            return false;
        }

        if (reply is null) { Console.WriteLine("No reply arrived."); return false; }
        Console.WriteLine("Reply:");
        Output.PrintBytes(reply);
        if (AxisMessages.Parse(axis, reply) is not { } settings)
        {
            Console.WriteLine("The settings aren't in a layout we can interpret with confidence.");
            return false;
        }
        PrintSettings(axis, settings);
        return true;
    }

    private static void PrintSettings(AxisField axis, AxisConfiguration settings)
    {
        Console.WriteLine($"  Settings for {axis.Name} ({axis.Label}):");
        Console.WriteLine($"  X saturation: {settings.XSaturation}");
        Console.WriteLine($"  Y saturation: {settings.YSaturation}");
        Console.WriteLine($"  Deadband:     {settings.Deadband}");
        Console.WriteLine($"  Curvature:    {settings.Curvature}");
        Console.WriteLine($"  Profile:      {(settings.Profile == 1 ? "J" : "S")}");
        Console.WriteLine($"  Hall zero:    {settings.HallZero}");
    }
}
