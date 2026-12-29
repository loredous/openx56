namespace OpenX56.Core.Diagnostics;

public enum CheckStatus { Ok, Info, Warning, Failed, Unknown }

public sealed record CheckResult(CheckStatus Status, string Name, string Detail);

public sealed record Diagnosis(IReadOnlyList<CheckResult> Checks, string Summary, IReadOnlyList<string> NextSteps)
{
    public bool HasProblems => Checks.Any(c => c.Status is CheckStatus.Failed or CheckStatus.Unknown);
}

/// <summary>Interprets a snapshot. Has no side effects, so every scenario can be tested without hardware.</summary>
public static class Doctor
{
    public static Diagnosis Examine(SystemSnapshot snapshot)
    {
        var checks = new List<CheckResult>();
        var devices = snapshot.Devices.Value ?? [];

        AddPresence(checks, "USB connection", snapshot.Devices.Error, devices.Select(d => d.Unit));
        if (snapshot.Devices.Value is not null && devices.Count > 0)
        {
            var broken = devices.Where(d => d.ProblemCode != 0).ToList();
            checks.Add(broken.Count == 0
                ? new(CheckStatus.Ok, "Device errors", "None")
                : new(CheckStatus.Failed, "Device errors", string.Join("; ", broken.Select(d => $"{d.Unit}: {d.Name} has problem code {d.ProblemCode}"))));
        }

        AddPresence(checks, "HID joystick", snapshot.Joysticks.Error, snapshot.Joysticks.Value?.Select(j => j.Unit) ?? []);
        foreach (var joystick in snapshot.Joysticks.Value ?? [])
        {
            checks.Add(joystick.LayoutDifferences switch
            {
                { Error: { } error } => new(CheckStatus.Unknown, $"{joystick.Unit} report format", error),
                { Value.Count: 0 } => new(CheckStatus.Ok, $"{joystick.Unit} report format", "Matches"),
                var d => new(CheckStatus.Warning, $"{joystick.Unit} report format", "monitor may be wrong: " + string.Join("; ", d.Value!)),
            });
            checks.Add(joystick.LiveReports switch
            {
                { Error: { } error } => new(CheckStatus.Unknown, $"{joystick.Unit} live input", error),
                { Value: true } => new(CheckStatus.Ok, $"{joystick.Unit} live input", "Receiving"),
                // An idle X56 can be silent because it only reports changes, so this isn't a fault by itself.
                _ => new(CheckStatus.Info, $"{joystick.Unit} live input", "Nothing received; it only reports changes, so move a control during the check to confirm"),
            });
        }

        AddPresence(checks, "Raw Input", snapshot.RawInput.Error, snapshot.RawInput.Value ?? []);
        AddPresence(checks, "DirectInput (Game Controllers)", snapshot.DirectInput.Error, snapshot.DirectInput.Value ?? []);

        checks.Add(snapshot.PendingRestartReasons switch
        {
            { Error: { } error } => new(CheckStatus.Unknown, "Pending restart", error),
            { Value.Count: 0 } => new(CheckStatus.Ok, "Pending restart", "No"),
            var r => new(CheckStatus.Warning, "Pending restart", "Yes: " + string.Join(", ", r.Value!)),
        });

        var filters = devices.SelectMany(d => d.DriverStack)
            .Where(d => d.StartsWith("Sai", StringComparison.OrdinalIgnoreCase) || d.Equals("hidgamepad", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        checks.Add(new(CheckStatus.Info, "Filter drivers", filters.Count == 0 ? "None" : string.Join(", ", filters)));

        var removed = devices.Where(d => d.DriverPackageRemoved).Select(d => d.Name).ToList();
        if (removed.Count > 0)
            checks.Add(new(CheckStatus.Info, "Removed driver packages", $"Uninstalled, but still loaded for: {string.Join(", ", removed)}"));

        var (summary, steps) = Conclude(snapshot, checks, filters.Any(f => f.StartsWith("Sai", StringComparison.OrdinalIgnoreCase)));
        return new(checks, summary, steps);
    }

    private static (string, IReadOnlyList<string>) Conclude(SystemSnapshot snapshot, List<CheckResult> checks, bool hasVendorFilters)
    {
        var restartPending = snapshot.PendingRestartReasons.Value?.Count > 0;

        if (snapshot.Devices.Value is { } devices)
        {
            var absent = Missing(devices.Select(d => d.Unit));
            if (absent.Count > 0)
                return ($"Windows can't see the {Names(absent)} on USB.",
                    ["Check the cable and try a USB port directly on the PC.", "Run doctor again."]);
            if (devices.Any(d => d.ProblemCode != 0))
                return ("Windows reports an error on an X56 device.",
                    [restartPending ? "Restart Windows to finish the pending update." : "Unplug the X56, restart Windows and plug it back in.",
                     "If the error stays, look up the problem code in Device Manager."]);
        }

        if (snapshot is { DirectInput.Value: { } direct, Joysticks.Value: { } joysticks })
        {
            var hidden = Missing(direct).Intersect(joysticks.Select(j => j.Unit)).ToList();
            if (hidden.Count > 0)
            {
                var steps = new List<string>
                {
                    restartPending
                        ? "Restart Windows (Restart, not Shut down) to finish the pending update."
                        : "Restart Windows (Restart, not Shut down), even though no update is pending.",
                    "Run doctor again before changing any drivers.",
                };
                if (hasVendorFilters) steps.Add("If it's still missing, test without the Logitech X56 drivers.");
                return ($"The {Names(hidden)} works at the HID level, but DirectInput can't see it, so it won't appear in Game Controllers.", steps);
            }
        }

        if (checks.Any(c => c.Status == CheckStatus.Unknown))
            return ("Some checks couldn't run, so this result is incomplete.", ["See the checks marked ????."]);
        if (checks.Any(c => c.Status == CheckStatus.Failed))
            return ("The X56 is connected, but part of Windows can't see it.", ["Restart Windows, then run doctor again."]);
        if (restartPending)
            return ("Windows can see the X56, but a restart is pending.", ["Restart Windows when convenient."]);
        if (checks.Any(c => c.Status == CheckStatus.Warning))
            return ("The X56 is visible to Windows, with warnings.", ["See the checks marked WARN."]);

        var silent = snapshot.Joysticks.Value!.Where(j => j.LiveReports.Value is false).Select(j => j.Unit).ToList();
        return silent.Count > 0
            ? ($"No problems found, but the {Names(silent)} sent no input during the check.", ["To confirm input, run doctor again while moving a control."])
            : ("Both halves of the X56 are working.", []);
    }

    private static void AddPresence(List<CheckResult> checks, string name, string? error, IEnumerable<X56Unit> found)
    {
        if (error is not null) { checks.Add(new(CheckStatus.Unknown, name, error)); return; }
        var missing = Missing(found);
        checks.Add(missing.Count == 0
            ? new(CheckStatus.Ok, name, "Stick and throttle found")
            : new(CheckStatus.Failed, name, $"Missing: {Names(missing)}"));
    }

    private static List<X56Unit> Missing(IEnumerable<X56Unit> found) => [.. X56Ids.AllUnits.Except(found)];

    private static string Names(IEnumerable<X56Unit> units) => string.Join(" and ", units.Select(u => u.ToString().ToLowerInvariant()));
}
