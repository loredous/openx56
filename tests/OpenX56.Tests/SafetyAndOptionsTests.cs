using System.Reflection;
using System.Runtime.InteropServices;
using OpenX56.Cli;
using OpenX56.Core;

namespace OpenX56.Tests;

public class SafetyAndOptionsTests
{
    // HidP_Set* fills in a buffer in memory. These, by contrast, send data to a device.
    private static readonly string[] DeviceWriteApis =
        ["HidD_Set", "WriteFile", "DeviceIoControl", "WinUsb_", "HidD_FlushQueue", "NtWriteFile", "NtDeviceIoControl"];

    [Fact]
    public void No_native_api_that_writes_to_a_device_is_imported()
    {
        var imports = new[] { typeof(X56Ids).Assembly, typeof(MonitorOptions).Assembly }
            .SelectMany(a => a.GetTypes())
            .SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Select(m => m.GetCustomAttribute<DllImportAttribute>()?.EntryPoint)
            .OfType<string>().ToList();

        Assert.Contains("CreateFileW", imports); // Proves the scan finds imports at all.
        Assert.DoesNotContain(imports, i => DeviceWriteApis.Any(w => i.StartsWith(w, StringComparison.OrdinalIgnoreCase)));
    }

    [Theory]
    [InlineData(@"USB\VID_0738&PID_2221\5&3A", X56Unit.Stick)]
    [InlineData(@"\\?\hid#vid_0738&pid_a221&mi_00#7", X56Unit.Throttle)]
    [InlineData(@"USB\VID_046D&PID_C52B\1", null)]
    [InlineData(@"USB\ROOT_HUB30\4", null)]
    public void Recognises_x56_ids(string id, X56Unit? expected) => Assert.Equal(expected, X56Ids.FromDeviceId(id));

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
