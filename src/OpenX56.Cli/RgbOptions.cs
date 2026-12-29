using System.Diagnostics.CodeAnalysis;
using OpenX56.Core;
using OpenX56.Core.Lighting;

namespace OpenX56.Cli;

public enum RgbAction { Read, Preview, Send }

/// <param name="Color">Null only when reading.</param>
public sealed record RgbOptions(RgbAction Action, RgbColor? Color, X56Unit? Unit)
{
    public static bool TryParse(string[] args, [NotNullWhen(true)] out RgbOptions? options, [NotNullWhen(false)] out string? error)
    {
        RgbColor? color = null;
        X56Unit? unit = null;
        RgbAction? action = null;
        options = null;
        error = null;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--read" or "--dry-run" or "--send":
                    if (action is not null) { error = "Use only one of --read, --dry-run and --send."; return false; }
                    action = args[i] switch
                    {
                        "--read" => RgbAction.Read,
                        "--send" => RgbAction.Send,
                        _ => RgbAction.Preview,
                    };
                    break;
                case "--color":
                    if (!RgbColor.TryParse(++i < args.Length ? args[i] : null, out var parsed))
                    {
                        error = "--color needs six hex digits, such as 00FF00.";
                        return false;
                    }
                    color = parsed;
                    break;
                case "--device":
                    unit = MonitorOptions.ParseUnit(++i < args.Length ? args[i] : null);
                    if (unit is null) { error = MonitorOptions.DeviceError; return false; }
                    break;
                default:
                    error = $"Unknown rgb option: {args[i]}";
                    return false;
            }
        }

        error = (action, color, unit) switch
        {
            (null, _, _) => "rgb needs --read, --dry-run or --send.",
            (RgbAction.Read, not null, _) => "Use --read without --color.",
            (RgbAction.Preview or RgbAction.Send, null, _) => "Add a colour, such as --color 00FF00.",
            // Spelled out rather than assumed, so it's always clear which half will change.
            (RgbAction.Send, _, null) => "--send changes one half at a time. Add --device stick or --device throttle.",
            _ => null,
        };
        if (error is not null) return false;
        options = new(action!.Value, color, unit);
        return true;
    }
}
