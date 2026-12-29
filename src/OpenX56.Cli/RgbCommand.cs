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

    private static bool Send(RgbColor color, X56Unit unit)
    {
        var result = ColorSender.Send(color, unit);
        (result.Accepted ? Console.Out : Console.Error).WriteLine(result.Message);
        return result.Accepted;
    }

    /// <returns>Whether every selected half answered with a color we could interpret.</returns>
    private static bool Read(X56Unit? selected)
    {
        Console.WriteLine("Asking the X56 for its color report. No settings are sent.");
        var devices = HidDevice.FindX56();
        var allRead = true;
        foreach (var unit in Output.Units(selected))
        {
            Console.WriteLine();
            RgbColor? color = null;
            if (devices.FirstOrDefault(d => d.IsConfiguration && d.Unit == unit) is not { } device)
                Console.WriteLine($"{unit}: configuration interface not found");
            else
                Output.TryDevice(unit, () =>
                {
                    var report = HidDevice.ReadColorReport(device);
                    color = RgbMessages.ReadColor(report);
                    Console.WriteLine($"{unit}: {(color is { } c ? $"reply looks like color {c}" : "reply isn't in the expected color layout")}");
                    Output.PrintBytes(report);
                });
            allRead &= color is not null;
        }
        return allRead;
    }

    /// <returns>Whether every selected half is connected and declares the messages.</returns>
    private static bool DryRun(RgbColor color, X56Unit? selected)
    {
        var messages = RgbMessages.Build(color);
        Console.WriteLine($"DRY RUN: nothing is sent to the X56. --send would send only message 1, to the half you choose. Color {color}");
        for (var i = 0; i < messages.Count; i++)
        {
            Console.WriteLine();
            Console.Write($"Message {i + 1}: ");
            Output.PrintMessage(messages[i]);
        }

        Console.WriteLine();
        var devices = HidDevice.FindX56();
        var allFit = true;
        foreach (var unit in Output.Units(selected))
        {
            IReadOnlyList<string> problems = ["configuration interface not found, so the messages weren't checked"];
            var device = devices.FirstOrDefault(d => d.IsConfiguration && d.Unit == unit);
            var ran = device is null || Output.TryDevice(unit, () => problems = FeatureMessage.Check(messages, HidDevice.GetFeatureReportLengths(device)));
            allFit &= ran && problems.Count == 0;
            if (ran) Console.WriteLine($"{unit}: {(problems.Count == 0 ? "message IDs and sizes match this device" : string.Join("; ", problems))}");
        }
        return allFit;
    }
}
