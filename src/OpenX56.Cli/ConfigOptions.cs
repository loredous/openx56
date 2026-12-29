using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using OpenX56.Core;
using OpenX56.Core.Configuration;
using OpenX56.Core.Input;

namespace OpenX56.Cli;

public enum ConfigAction { Read, Preview, Request, Change, Finish }

/// <param name="Axis">Null only for <see cref="ConfigAction.Read"/> and <see cref="ConfigAction.Finish"/>.</param>
/// <param name="NewSettings">For a change or its preview; null otherwise.</param>
public sealed record ConfigOptions(ConfigAction Action, X56Unit? Unit, AxisField? Axis, AxisConfiguration? NewSettings = null)
{
    private const string SetHelp = "--set needs all six values, because a change replaces them all: " +
        "xsat=1000,ysat=1000,deadband=0,curvature=500,profile=S,center=0. --request shows the current ones.";

    public static bool TryParse(string[] args, [NotNullWhen(true)] out ConfigOptions? options, [NotNullWhen(false)] out string? error)
    {
        ConfigAction? action = null;
        X56Unit? unit = null;
        string? axisName = null;
        AxisConfiguration? settings = null;
        options = null;
        error = null;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--read" or "--dry-run" or "--request" or "--send" or "--finish":
                    if (action is not null) { error = "Use only one of --read, --dry-run, --request, --send and --finish."; return false; }
                    action = args[i] switch
                    {
                        "--read" => ConfigAction.Read,
                        "--request" => ConfigAction.Request,
                        "--send" => ConfigAction.Change,
                        "--finish" => ConfigAction.Finish,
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
                case "--set":
                    if (!TryParseSettings(++i < args.Length ? args[i] : "", out settings)) { error = SetHelp; return false; }
                    if (AxisChange.FindProblem(settings) is { } problem) { error = problem; return false; }
                    break;
                default:
                    error = $"Unknown config option: {args[i]}";
                    return false;
            }
        }

        if (action is null) { error = "config needs --read, --dry-run, --request, --send or --finish."; return false; }
        if (settings is not null && action is not (ConfigAction.Preview or ConfigAction.Change)) { error = "--set only works with --dry-run or --send."; return false; }
        if (settings is null && action == ConfigAction.Change) { error = SetHelp; return false; }
        if (action == ConfigAction.Finish)
        {
            if (unit is null || axisName is not null) { error = "Use --finish with --device and no --axis."; return false; }
            options = new(ConfigAction.Finish, unit, null);
            return true;
        }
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
        options = new(action.Value, unit, axis, settings);
        return true;
    }

    /// <summary>Writes settings the way <c>--set</c> takes them.</summary>
    public static string FormatSettings(AxisConfiguration s) =>
        $"xsat={s.XSaturation},ysat={s.YSaturation},deadband={s.Deadband},curvature={s.Curvature},profile={(s.Profile == 1 ? "J" : "S")},center={s.HallZero}";

    private static bool TryParseSettings(string text, [NotNullWhen(true)] out AxisConfiguration? settings)
    {
        settings = null;
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in text.Split(','))
        {
            var parts = pair.Split('=', StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || !values.TryAdd(parts[0], parts[1])) return false;
        }
        if (values.Count != 6 || !Number("xsat", out var x) || !Number("ysat", out var y) || !Number("deadband", out var deadband)
            || !Number("curvature", out var curvature) || !Number("center", out var center)
            || !values.TryGetValue("profile", out var profile) || profile.ToUpperInvariant() is not ("S" or "J"))
            return false;
        settings = new(x, y, deadband, curvature, (byte)(profile.ToUpperInvariant() == "J" ? 1 : 0), center);
        return true;

        bool Number(string name, out int value)
        {
            value = 0;
            return values.TryGetValue(name, out var typed) && int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out value);
        }
    }
}
