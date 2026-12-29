using OpenX56.Cli;
using OpenX56.Core;
using OpenX56.Core.Diagnostics;

const int Healthy = 0, ProblemsFound = 1, UsageError = 2;

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };

try
{
    switch (args)
    {
        case [] or ["help" or "--help" or "-h"]:
            PrintHelp(Console.Out);
            return Healthy;
        case ["--version"]:
            Console.WriteLine($"openx56 {typeof(Doctor).Assembly.GetName().Version?.ToString(3)}");
            return Healthy;
        case ["doctor"]:
            return await RunDoctorAsync(stop.Token);
        case ["list"]:
            return RunList();
        case ["monitor", .. var rest]:
            if (MonitorOptions.TryParse(rest, out var options, out var error))
                return await MonitorCommand.RunAsync(options, stop.Token) ? Healthy : ProblemsFound;
            Console.Error.WriteLine(error);
            return UsageError;
        case ["rgb", .. var rest]:
            if (RgbOptions.TryParse(rest, out var rgb, out var rgbError))
                return RgbCommand.Run(rgb) ? Healthy : ProblemsFound;
            Console.Error.WriteLine(rgbError);
            return UsageError;
        case ["config", .. var rest]:
            if (ConfigOptions.TryParse(rest, out var config, out var configError))
                return await ConfigCommand.RunAsync(config, stop.Token) ? Healthy : ProblemsFound;
            Console.Error.WriteLine(configError);
            return UsageError;
        default:
            Console.Error.WriteLine($"Unknown command: {string.Join(' ', args)}");
            PrintHelp(Console.Error);
            return UsageError;
    }
}
catch (OperationCanceledException) when (stop.IsCancellationRequested)
{
    return Healthy;
}
catch (Exception e)
{
    Console.Error.WriteLine($"openx56 failed: {e.Message}");
    return ProblemsFound;
}

static async Task<int> RunDoctorAsync(CancellationToken cancel)
{
    var diagnosis = Doctor.Examine(await SystemSnapshot.CaptureAsync(cancel));
    foreach (var check in diagnosis.Checks)
    {
        var (tag, color) = check.Status switch
        {
            CheckStatus.Ok => (" OK ", ConsoleColor.Green),
            CheckStatus.Info => ("INFO", ConsoleColor.Gray),
            CheckStatus.Warning => ("WARN", ConsoleColor.Yellow),
            CheckStatus.Failed => ("FAIL", ConsoleColor.Red),
            _ => ("????", ConsoleColor.Magenta),
        };
        Console.Write('[');
        Console.ForegroundColor = color;
        Console.Write(tag);
        Console.ResetColor();
        Console.WriteLine($"] {check.Name}: {check.Detail}");
    }

    Console.WriteLine();
    Console.WriteLine(diagnosis.Summary);
    for (var i = 0; i < diagnosis.NextSteps.Count; i++)
        Console.WriteLine($"  {i + 1}. {diagnosis.NextSteps[i]}");
    return diagnosis.HasProblems ? ProblemsFound : Healthy;
}

static int RunList()
{
    var devices = SystemSnapshot.FindDevices();
    if (devices.Count == 0)
    {
        Console.WriteLine("No X56 found.");
        return ProblemsFound;
    }

    foreach (var unit in devices.GroupBy(d => d.Unit).OrderBy(g => g.Key))
    {
        Console.WriteLine(unit.Key);
        foreach (var device in unit.OrderBy(d => d.InstanceId, StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"  {device.Name} [{(device.ProblemCode == 0 ? "OK" : $"problem code {device.ProblemCode}")}]");
            Console.WriteLine($"    ID:     {device.InstanceId}");
            Console.WriteLine($"    Driver: {device.DriverProvider ?? "?"} {device.DriverVersion ?? "?"} ({(device.DriverPackageRemoved ? "package removed" : device.DriverInf ?? "?")})");
            Console.WriteLine($"    Stack:  {string.Join(" > ", device.DriverStack)}");
        }
        Console.WriteLine();
    }
    return Healthy;
}

static void PrintHelp(TextWriter output) => output.WriteLine("""
    openx56 - diagnostics and lighting for the Saitek/Logitech X56 HOTAS

    Usage:
      openx56 doctor                 Check that Windows can see and read the X56
      openx56 list                   Show X56 devices and their drivers
      openx56 monitor [options]      Show live axes and buttons
      openx56 rgb [options]          Read, preview or set the lighting color
      openx56 config [options]       Read axis settings (experimental)

    Monitor options:
      --events                       Print changes line by line (useful for mapping controls)
      --raw                          Print each changed report as hex
      --device <stick|throttle>      Show one half only
      --seconds <n>                  Stop after n seconds (otherwise press Ctrl+C)

    RGB options:
      --read                         Ask the X56 for its current color (changes nothing)
      --color <RRGGBB> --dry-run     Show the bytes that would set a color (sends nothing)
      --color <RRGGBB> --device <stick|throttle> --send
                                     CHANGES THE X56: send the color to that half once
      --device <stick|throttle>      Use one half only

    Config options:
      --read [--device <half>]       Ask for the first axis's settings (changes nothing)
      --device <half> --axis <name> --dry-run
                                     Show the bytes that would request one axis's settings
      --device <half> --axis <name> --set <values> --dry-run
                                     Show the bytes that would change its settings
      --device <half> --axis <name> --set <values> --send
                                     Change its settings, after saving the old ones (experimental)
      --device <half> --axis <name> --request
                                     Send that request and show the reply
      --device <half> --finish       Send the undocumented "finish" message once (experimental)

    Exit codes: 0 = OK, 1 = problem found, 2 = invalid command
    """);
