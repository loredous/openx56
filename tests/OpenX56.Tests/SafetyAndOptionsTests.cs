using System.Reflection;
using System.Runtime.InteropServices;
using OpenX56.Cli;
using OpenX56.Core;
using OpenX56.Core.Windows;

namespace OpenX56.Tests;

public class SafetyAndOptionsTests
{
    // HidP_Set* fills in a buffer in memory. These, by contrast, send data to a device.
    private static readonly string[] DeviceWriteApis =
        ["HidD_Set", "WriteFile", "DeviceIoControl", "WinUsb_", "HidD_FlushQueue", "NtWriteFile", "NtDeviceIoControl"];

    private const BindingFlags AllMembers =
        BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private static IEnumerable<MethodInfo> AllMethods => new[] { typeof(X56Ids).Assembly, typeof(MonitorOptions).Assembly, typeof(App.MainWindow).Assembly }
        .SelectMany(a => a.GetTypes()).SelectMany(t => t.GetMethods(AllMembers));

    [Fact]
    public void The_only_device_write_apis_are_the_known_ones()
    {
        var imports = AllMethods
            .Select(m => m.GetCustomAttribute<DllImportAttribute>()?.EntryPoint)
            .OfType<string>().ToList();

        Assert.Contains("CreateFileW", imports); // Proves the scan finds imports at all.
        // Of the WinUSB functions, only WritePipe sends our data.
        Assert.Equal(["HidD_SetFeature", "WinUsb_Free", "WinUsb_Initialize", "WinUsb_QueryPipe", "WinUsb_SetPipePolicy", "WinUsb_WritePipe"],
            imports.Where(i => DeviceWriteApis.Any(w => i.StartsWith(w, StringComparison.OrdinalIgnoreCase))).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Only_the_named_messages_can_be_sent_to_a_device()
    {
        var write = typeof(HidDevice).GetMethod("HidD_SetFeature", AllMembers)!;
        var send = typeof(HidDevice).GetMethod("SendFeature", AllMembers)!;
        Assert.True(write.IsPrivate);
        Assert.True(send.IsPrivate);
        // SendMappings refuses any interface but the OpenX56 driver's, so nothing it sends reaches the X56.
        Assert.Equal(["SendFeature", nameof(HidDevice.SendMappings)], Callers(write).Order());
        Assert.Throws<ArgumentException>(() => HidDevice.SendMappings(new("", X56Unit.Stick, 0xFF00, 1, 64), []));
        Assert.Equal(["ChangeAxis", nameof(HidDevice.RequestAxis), nameof(HidDevice.SendColor), nameof(HidDevice.SendFinish)], Callers(send).Order());

        // Settings can only be changed through AxisChanger, which saves the old ones first.
        var change = typeof(HidDevice).GetMethod("ChangeAxis", AllMembers)!;
        Assert.True(change.IsAssembly);
        Assert.Equal(["SendToDevice"], Callers(change));

        var bulk = change.Module.GetType("OpenX56.Core.Windows.BulkConnection")!;
        Assert.False(bulk.IsPublic);
        Assert.Equal(["WriteTable"], Callers(bulk.GetMethod("WinUsb_WritePipe", AllMembers)!));
        Assert.Equal(["ChangeAxis"], Callers(bulk.GetMethod("WriteTable", AllMembers)!));
    }

    private static IEnumerable<string> Callers(MethodInfo target)
    {
        var token = BitConverter.GetBytes(target.MetadataToken);
        byte[] call = [0x28, .. token], callVirtual = [0x6F, .. token]; // The IL "call" and "callvirt" instructions.
        return AllMethods.Where(m => m.Module == target.Module)
            .Where(m => m.GetMethodBody()?.GetILAsByteArray() is { } il && (il.AsSpan().IndexOf(call) >= 0 || il.AsSpan().IndexOf(callVirtual) >= 0))
            .Select(m => m.Name);
    }

    [Theory]
    [InlineData(@"USB\VID_0738&PID_2221\5&3A", X56Unit.Stick)]
    [InlineData(@"\\?\hid#vid_0738&pid_a221&mi_00#7", X56Unit.Throttle)]
    [InlineData(@"USB\VID_046D&PID_C52B\1", null)]
    [InlineData(@"USB\ROOT_HUB30\4", null)]
    public void Recognizes_x56_ids(string id, X56Unit? expected) => Assert.Equal(expected, X56Ids.FromDeviceId(id));

    [Fact]
    public void Parses_monitor_options()
    {
        Assert.True(MonitorOptions.TryParse(["--events", "--device", "Throttle", "--seconds", "2.5"], out var options, out _));
        Assert.Equal(new MonitorOptions(MonitorMode.Events, X56Unit.Throttle, TimeSpan.FromSeconds(2.5)), options);
        Assert.True(MonitorOptions.TryParse([], out options, out _));
        Assert.Equal(new MonitorOptions(MonitorMode.Live, null, null), options);
    }

    [Theory]
    [InlineData("--device")]
    [InlineData("--device", "pedals")]
    [InlineData("--seconds", "0")]
    [InlineData("--seconds", "NaN")]
    [InlineData("--events", "--raw")]
    [InlineData("--write")]
    public void Rejects_bad_monitor_options(params string[] args)
    {
        Assert.False(MonitorOptions.TryParse(args, out _, out var error));
        Assert.NotEmpty(error);
    }
}
