using System.Diagnostics.CodeAnalysis;
using OpenX56.Core;
using OpenX56.Core.Configuration;
using OpenX56.Core.Input;

namespace OpenX56.Cli;

public enum ConfigAction { Read, Preview, Request }

/// <param name="Axis">Null only for <see cref="ConfigAction.Read"/>.</param>
public sealed record ConfigOptions(ConfigAction Action, X56Unit? Unit, AxisField? Axis)
{
    public static bool TryParse(string[] args, [NotNullWhen(true)] out ConfigOptions? options, [NotNullWhen(false)] out string? error)
    {
        ConfigAction? action = null;
        X56Unit? unit = null;
        string? axisName = null;
        options = null;
        error = null;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--read" or "--dry-run" or "--request":
                    if (action is not null) { error = "Use only one of --read, --dry-run and --request."; return false; }
                    action = args[i] switch
                    {
                        "--read" => ConfigAction.Read,
                        "--request" => ConfigAction.Request,
                        _ => ConfigAction.Preview,
                    };
                    break;
                case "--device":
                    unit = MonitorOptions.ParseUnit(++i < args.Length ? args[i] : null);
                    if (unit is null) { error = MonitorOptions.DeviceError; return false; }
                    break;
                case "--axis":
                    axisName = ++i < args.Length ? args[i] : null;
                    if (axisName is null) { error = "--axis needs a name, such as X."; return false; }
                    break;
                default:
                    error = $"Unknown config option: {args[i]}";
                    return false;
            }
        }

        if (action is null) { error = "config needs --read, --dry-run or --request."; return false; }
        if (action == ConfigAction.Read)
        {
            if (axisName is not null) { error = "Use --read without --axis."; return false; }
            options = new(ConfigAction.Read, unit, null);
            return true;
        }

        if (unit is null || axisName is null) { error = "Add --device and --axis, such as --device stick --axis X."; return false; }
        var available = ReportLayout.For(unit.Value).Axes.Where(AxisMessages.IsDocumented).ToList();
        var axis = available.FirstOrDefault(a => a.Name.Equals(axisName, StringComparison.OrdinalIgnoreCase));
        if (axis is null) { error = $"--axis for the {unit.ToString()!.ToLowerInvariant()} can be: {string.Join(", ", available.Select(a => a.Name))}."; return false; }
        options = new(action.Value, unit, axis);
        return true;
    }
}
