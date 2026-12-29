using Microsoft.Win32;
using OpenX56.Core.Windows;

namespace OpenX56.Core.Diagnostics;

public sealed record DeviceNode(
    string InstanceId, X56Unit Unit, string Name, string? DeviceClass, uint ProblemCode,
    string? DriverInf, string? DriverProvider, string? DriverVersion, IReadOnlyList<string> DriverStack)
{
    /// <summary>Windows renames "oem16.inf" to "oem16.---" when a package is removed while a device still uses it.</summary>
    public bool DriverPackageRemoved => DriverInf?.EndsWith(".---", StringComparison.Ordinal) == true;
}

/// <summary>A probe's answer, or why it couldn't be answered. Keeps "not found" apart from "couldn't check".</summary>
public sealed record Probe<T>(T? Value, string? Error) where T : class
{
    public static Probe<T> Run(Func<T> probe)
    {
        try { return new(probe(), null); }
        catch (Exception e) { return new(null, e.Message); }
    }
}

public sealed record JoystickCheck(X56Unit Unit, Probe<IReadOnlyList<string>> LayoutDifferences, Probe<object> LiveReports);

public sealed record SystemSnapshot(
    Probe<IReadOnlyList<DeviceNode>> Devices,
    Probe<IReadOnlyList<JoystickCheck>> Joysticks,
    Probe<IReadOnlyList<X56Unit>> RawInput,
    Probe<IReadOnlyList<X56Unit>> DirectInput,
    Probe<IReadOnlyList<string>> PendingRestartReasons)
{
    private static readonly TimeSpan LiveTimeout = TimeSpan.FromSeconds(1.5);

    public static async Task<SystemSnapshot> CaptureAsync(CancellationToken cancel = default)
    {
        var interfaces = Probe<IReadOnlyList<HidInterface>>.Run(HidDevice.FindX56);
        Probe<IReadOnlyList<JoystickCheck>> joysticks;
        if (interfaces.Value is { } found)
            joysticks = new(await Task.WhenAll(found.Where(i => i.IsJoystick).Select(i => CheckJoystickAsync(i, cancel))), null);
        else
            joysticks = new(null, interfaces.Error);

        return new(
            Probe<IReadOnlyList<DeviceNode>>.Run(FindDevices),
            joysticks,
            Probe<IReadOnlyList<X56Unit>>.Run(Windows.RawInput.FindX56),
            Probe<IReadOnlyList<X56Unit>>.Run(Windows.DirectInput.FindX56),
            Probe<IReadOnlyList<string>>.Run(FindPendingRestart));
    }

    public static IReadOnlyList<DeviceNode> FindDevices()
    {
        var devices = new List<DeviceNode>();
        foreach (var id in ConfigManager.PresentDeviceIds("USB").Concat(ConfigManager.PresentDeviceIds("HID")))
        {
            if (X56Ids.FromDeviceId(id) is not { } unit || ConfigManager.Locate(id) is not { } node) continue;
            string? Get(ConfigManager.PropertyKey key) => ConfigManager.GetString(node, key);
            devices.Add(new(id, unit,
                Get(ConfigManager.FriendlyName) ?? Get(ConfigManager.Description) ?? "(unnamed device)",
                Get(ConfigManager.ClassName), ConfigManager.Problem(node),
                Get(ConfigManager.DriverInf), Get(ConfigManager.DriverProvider), Get(ConfigManager.DriverVersion),
                [.. ConfigManager.GetStrings(node, ConfigManager.Stack).Select(d => d.Replace(@"\Driver\", ""))]));
        }
        return devices;
    }

    private static async Task<JoystickCheck> CheckJoystickAsync(HidInterface device, CancellationToken cancel)
    {
        var layout = Probe<IReadOnlyList<string>>.Run(() => HidDevice.CompareLayout(device));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(LiveTimeout);
        try
        {
            await using var stream = HidDevice.OpenForReading(device);
            var read = await stream.ReadAsync(new byte[device.InputReportLength], timeout.Token);
            return new(device.Unit, layout, new(read > 0, null));
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return new(device.Unit, layout, new(false, null));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return new(device.Unit, layout, new(null, e.Message));
        }
    }

    private static IReadOnlyList<string> FindPendingRestart()
    {
        const string root = @"SOFTWARE\Microsoft\Windows\CurrentVersion\";
        var reasons = new List<string>();
        if (Exists(root + @"Component Based Servicing\RebootPending")) reasons.Add("Windows component servicing");
        if (Exists(root + @"WindowsUpdate\Auto Update\RebootRequired")) reasons.Add("Windows Update");
        return reasons;

        static bool Exists(string path)
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);
            return key is not null;
        }
    }
}
