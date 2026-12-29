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
        ConfigAction.Change => await ChangeAsync(options.Unit!.Value, options.Axis!, options.NewSettings!),
        ConfigAction.Finish => Finish(options.Unit!.Value),
        _ => Preview(options.Unit!.Value, options.Axis!, options.NewSettings),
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

    private static bool Preview(X56Unit unit, AxisField axis, AxisConfiguration? newSettings)
    {
        if (newSettings is not null && AxisChange.FindProblem(axis, newSettings) is { } problem)
        {
            Console.Error.WriteLine(problem);
            return false;
        }
        var plan = newSettings is null ? null : AxisChange.Build(axis, newSettings);
        IReadOnlyList<FeatureMessage> messages = plan?.Messages ?? [AxisMessages.Request(axis)];
        Console.WriteLine($"DRY RUN: nothing is sent to the {unit.ToString().ToLowerInvariant()}.");
        if (newSettings is not null) Console.WriteLine("--send would read and save the current settings, then send these messages.");
        for (var i = 0; i < messages.Count; i++)
        {
            Console.WriteLine();
            if (messages.Count > 1) Console.Write($"Message {i + 1}: ");
            Output.PrintMessage(messages[i]);
            if (i == 0 && plan is not null)
            {
                Console.WriteLine();
                Console.WriteLine($"Then the response table, {plan.Table.Length} bytes to the \"Bulk\" interface:");
                PrintTable(plan.Table);
            }
        }
        Console.WriteLine();
        if (HidDevice.FindX56().FirstOrDefault(d => d.IsConfiguration && d.Unit == unit) is not { } device)
        {
            Console.WriteLine($"{unit}: configuration interface not found, so nothing was checked");
            return false;
        }
        IReadOnlyList<string> problems = [];
        if (!Output.TryDevice(unit, () => problems = FeatureMessage.Check(messages, HidDevice.GetFeatureReportLengths(device)))) return false;
        Console.WriteLine($"{unit}: {(problems.Count == 0 ? "message IDs and sizes match this device" : string.Join("; ", problems))}");
        if (plan is null) return problems.Count == 0;
        var canReceive = HidDevice.CanReceiveTables(unit);
        Console.WriteLine($"{unit}: \"Bulk\" interface {(canReceive ? "found" : "not found, so the table couldn't be sent")}");
        return problems.Count == 0 && canReceive;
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

    private static bool Finish(X56Unit unit)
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
        Console.WriteLine($"Sending one message to the {unit.ToString().ToLowerInvariant()}:");
        Output.PrintMessage(AxisChange.Finish);
        if (!Output.TryDevice(unit, () => HidDevice.SendFinish(device))) return false;
        Console.WriteLine("Windows accepted the message.");
        return true;
    }

    private static async Task<bool> ChangeAsync(X56Unit unit, AxisField axis, AxisConfiguration wanted)
    {
        Console.WriteLine("Changing the axis. This can take several seconds; don't unplug the X56 or close this window.");
        var result = await AxisChanger.ForDevice(AxisChanger.DefaultBackupFolder).ChangeAsync(unit, axis, wanted);
        if (result.Before is { } before)
        {
            Console.WriteLine("Before:");
            PrintSettings(axis, before);
        }
        if (result.After is { } after)
        {
            Console.WriteLine("After:");
            PrintSettings(axis, after);
        }
        Console.WriteLine(result.Outcome == ChangeOutcome.NotSent ? $"No change sent. {result.Message}" : result.Message);
        if (result.BackupPath is not null)
        {
            Console.WriteLine($"The old settings are saved in {result.BackupPath}");
            Console.WriteLine("To put them back, use:");
            Console.WriteLine($"  config --device {unit.ToString().ToLowerInvariant()} --axis {axis.Name} --set {ConfigOptions.FormatSettings(result.Before!)} --send");
        }
        return result.Outcome == ChangeOutcome.Confirmed;
    }

    private static void PrintTable(byte[] table)
    {
        if (table.Length == ResponseTable.RotaryLength)
        {
            Output.PrintBytes(table);
            return;
        }
        // The two-byte tables are too long to print, so show evenly spaced positions.
        var entries = table.Length / 2;
        Console.WriteLine("  Physical  Reported");
        for (var i = 0; i <= 16; i++)
        {
            var position = Math.Min(i * entries / 16, entries - 1);
            Console.WriteLine($"  {position,8}  {table[position * 2] << 8 | table[position * 2 + 1],8}");
        }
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
