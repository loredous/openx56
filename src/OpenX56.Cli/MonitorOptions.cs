using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using OpenX56.Core;

namespace OpenX56.Cli;

public enum MonitorMode { Live, Events, Raw }

public sealed record MonitorOptions(MonitorMode Mode, X56Unit? Unit, TimeSpan? Duration)
{
    internal const string DeviceError = "--device needs 'stick' or 'throttle'.";

    internal static X56Unit? ParseUnit(string? text) => text?.ToLowerInvariant() switch
    {
        "stick" => X56Unit.Stick,
        "throttle" => X56Unit.Throttle,
        _ => null,
    };

    public static bool TryParse(string[] args, [NotNullWhen(true)] out MonitorOptions? options, [NotNullWhen(false)] out string? error)
    {
        MonitorMode? mode = null;
        X56Unit? unit = null;
        TimeSpan? duration = null;
        options = null;
        error = null;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--events" or "--raw":
                    if (mode is not null) { error = "Use either --events or --raw, once."; return false; }
                    mode = args[i] == "--raw" ? MonitorMode.Raw : MonitorMode.Events;
                    break;
                case "--device":
                    unit = ParseUnit(++i < args.Length ? args[i] : null);
                    if (unit is null) { error = DeviceError; return false; }
                    break;
                case "--seconds":
                    if (++i >= args.Length || !double.TryParse(args[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
                        || seconds is not (> 0 and <= 86400))
                    {
                        error = "--seconds needs a number from just above 0 to 86400.";
                        return false;
                    }
                    duration = TimeSpan.FromSeconds(seconds);
                    break;
                default:
                    error = $"Unknown monitor option: {args[i]}";
                    return false;
            }
        }

        options = new(mode ?? MonitorMode.Live, unit, duration);
        return true;
    }
}
