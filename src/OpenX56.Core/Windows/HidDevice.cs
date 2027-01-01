using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using OpenX56.Core.Configuration;
using OpenX56.Core.Input;
using OpenX56.Core.Lighting;
using OpenX56.Core.Mapping;

namespace OpenX56.Core.Windows;

public sealed record HidInterface(string Path, X56Unit Unit, ushort UsagePage, ushort Usage, int InputReportLength, int FeatureReportLength = 0)
{
    public bool IsJoystick => UsagePage == 1 && Usage == 4;

    /// <summary>The vendor-defined interface that declares the configuration messages.</summary>
    public bool IsConfiguration => UsagePage == 0xFF00 && Usage == 1;

    /// <summary>Whether the joystick comes through the OpenX56 driver, which adds feature reports to it. The X56's own has none.</summary>
    public bool IsDriver => IsJoystick && FeatureReportLength > 0;
}

/// <summary>
/// Finds and reads X56 HID interfaces. Only
/// <see cref="SendColor"/>, <see cref="RequestAxis"/>, <see cref="SendFinish"/> and <see cref="ChangeAxis"/> send it anything. HidP_* calls work on memory, not the device.
/// </summary>
public static class HidDevice
{
    private const uint MetadataOnly = 0, GenericRead = 0x80000000, ShareReadWrite = 3, OpenExisting = 3, Overlapped = 0x40000000;
    private const int HidpSuccess = 0x00110000, CapsSize = 72;

    // The Logitech profiler also pauses between steps. With the stick, it waits about 160 ms before finishing.
    private static readonly TimeSpan StepDelay = TimeSpan.FromMilliseconds(20), FinishDelay = TimeSpan.FromMilliseconds(200);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint creation, uint flags, nint template);
    [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle device, out nint data);
    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_FreePreparsedData(nint data);
    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetFeature(SafeFileHandle device, [In, Out] byte[] report, uint length);
    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_SetFeature(SafeFileHandle device, byte[] report, uint length);
    [DllImport("hid.dll")] private static extern int HidP_GetCaps(nint data, [Out] byte[] caps);
    [DllImport("hid.dll")] private static extern int HidP_GetValueCaps(int type, [Out] byte[] caps, ref ushort count, nint data);
    [DllImport("hid.dll")] private static extern int HidP_GetButtonCaps(int type, [Out] byte[] caps, ref ushort count, nint data);
    [DllImport("hid.dll")]
    private static extern int HidP_SetUsageValue(int type, ushort page, ushort link, ushort usage, uint value, nint data, [In, Out] byte[] report, uint length);
    [DllImport("hid.dll")]
    private static extern int HidP_SetUsages(int type, ushort page, ushort link, ushort[] usages, ref uint count, nint data, [In, Out] byte[] report, uint length);

    public static IReadOnlyList<HidInterface> FindX56()
    {
        HidD_GetHidGuid(out var hidClass);
        var found = new List<HidInterface>();
        foreach (var path in ConfigManager.PresentInterfaces(hidClass))
        {
            if (X56Ids.FromDeviceId(path) is not { } unit) continue;
            var caps = WithDescriptor(path, GetCaps);
            found.Add(new HidInterface(path, unit, U16(caps, 2), U16(caps, 0), U16(caps, 4), U16(caps, 8)));
        }
        return found;
    }

    /// <summary>Opens an interface for reading input reports.</summary>
    public static FileStream OpenForReading(HidInterface device) =>
        new(Open(device.Path, GenericRead, Overlapped), FileAccess.Read, bufferSize: 0, isAsync: true);

    /// <summary>Reads which feature reports the descriptor declares. Windows caches this, so the device isn't contacted.</summary>
    /// <returns>Total length, including the ID byte, for each report ID.</returns>
    public static IReadOnlyDictionary<byte, int> GetFeatureReportLengths(HidInterface device) => WithDescriptor(device.Path, data =>
    {
        const int feature = 2;
        var count = U16(GetCaps(data), 60);
        var bits = new Dictionary<byte, int>();
        if (count == 0) return bits;
        var values = new byte[count * CapsSize];
        CheckParser(HidP_GetValueCaps(feature, values, ref count, data));
        for (var at = 0; at < count * CapsSize; at += CapsSize)
            bits[values[at + 2]] = bits.GetValueOrDefault(values[at + 2]) + U16(values, at + 18) * U16(values, at + 20);
        return bits.ToDictionary(b => b.Key, b => 1 + (b.Value + 7) / 8);
    });

    /// <summary>Asks the device for its color report. The device may refuse.</summary>
    public static byte[] ReadColorReport(HidInterface device) => ReadFeature(device, RgbMessages.ColorReportId);

    /// <summary>Asks the device for the settings report that covers only its first axis. The device may refuse.</summary>
    public static byte[] ReadFirstAxisReport(HidInterface device) => ReadFeature(device, AxisMessages.FirstAxisReportId);

    /// <summary>Sends the "set color" message to one half, once.</summary>
    public static void SendColor(HidInterface device, RgbColor color) => SendFeature(device, RgbMessages.SetColor(color));

    /// <summary>
    /// Asks for one axis's settings. This isn't meant to change anything, but it uses the same report ID as
    /// the message that does. The answer arrives as an input report.
    /// </summary>
    public static void RequestAxis(HidInterface device, AxisField axis) => SendFeature(device, AxisMessages.Request(axis));

    /// <summary>Sends the fixed <see cref="AxisChange.Finish"/> message to one half, once.</summary>
    public static void SendFinish(HidInterface device) => SendFeature(device, AxisChange.Finish);

    /// <summary>
    /// Changes how one axis responds, in the same order as the Logitech profiler. Only <see cref="AxisChanger"/> should call this, because it saves the
    /// old settings first.
    /// </summary>
    /// <exception cref="IncompleteChangeException">It failed after sending had started. Any other exception means nothing was sent.</exception>
    internal static void ChangeAxis(HidInterface device, AxisField axis, AxisConfiguration settings)
    {
        var plan = AxisChange.Build(axis, settings);
        // Open this first, so that nothing is sent if the table can't be.
        using var bulk = new BulkConnection(device.Unit);
        try
        {
            SendFeature(device, plan.Start);
            Thread.Sleep(StepDelay);
            bulk.WriteTable(plan.Table);
            Thread.Sleep(StepDelay);
            SendFeature(device, plan.End);
            Thread.Sleep(StepDelay);
            SendFeature(device, plan.Settings);
            Thread.Sleep(FinishDelay);
            SendFeature(device, plan.Finish);
        }
        catch (Exception e) when (e is IOException or Win32Exception or InvalidOperationException)
        {
            throw new IncompleteChangeException(e);
        }
    }

    /// <summary>Gives the OpenX56 driver a <see cref="DriverTable"/>. This goes to the driver on this PC, and never to the X56.</summary>
    public static void SendMappings(HidInterface driver, byte[] table)
    {
        RequireDriver(driver);
        var report = DriverTable.ToReport(table);
        using var handle = Open(driver.Path, MetadataOnly, 0);
        if (!HidD_SetFeature(handle, report, (uint)report.Length)) throw new Win32Exception();
    }

    /// <summary>Asks the OpenX56 driver, not the X56, what it's doing.</summary>
    public static DriverStatus ReadDriverStatus(HidInterface driver)
    {
        RequireDriver(driver);
        var report = new byte[driver.FeatureReportLength]; // Windows wants a buffer as long as the largest one.
        report[0] = DriverStatus.ReportId;
        using var handle = Open(driver.Path, MetadataOnly, 0);
        if (!HidD_GetFeature(handle, report, (uint)report.Length)) throw new Win32Exception();
        return new(U16(report, 1), U16(report, 3));
    }

    private static void RequireDriver(HidInterface device)
    {
        if (!device.IsDriver) throw new ArgumentException("This needs a joystick that uses the OpenX56 driver.", nameof(device));
    }

    /// <summary>Checks whether Windows lists the interface that receives tables. The device isn't contacted.</summary>
    public static bool CanReceiveTables(X56Unit unit) => BulkConnection.Find(unit) is not null;

    /// <returns>The whole buffer, because the notes describe data beyond the length that the device declares.</returns>
    private static byte[] ReadFeature(HidInterface device, byte reportId)
    {
        RequireConfiguration(device);
        if (!GetFeatureReportLengths(device).ContainsKey(reportId))
            throw new InvalidOperationException($"the device doesn't declare message 0x{reportId:X2}");
        // Windows wants a buffer as long as the device's largest feature report.
        var report = new byte[FeatureMessage.Length];
        report[0] = reportId;
        using var handle = Open(device.Path, MetadataOnly, 0);
        if (!HidD_GetFeature(handle, report, (uint)report.Length)) throw new Win32Exception();
        return report;
    }

    // Private, so callers can only send the specific messages above, never raw bytes. Tests enforce this.
    private static void SendFeature(HidInterface device, FeatureMessage message)
    {
        RequireConfiguration(device);
        var problems = FeatureMessage.Check([message], GetFeatureReportLengths(device));
        if (problems.Count > 0) throw new InvalidOperationException(string.Join("; ", problems));
        using var handle = Open(device.Path, MetadataOnly, 0);
        if (!HidD_SetFeature(handle, [.. message.Bytes], (uint)message.Bytes.Count)) throw new Win32Exception();
    }

    private static void RequireConfiguration(HidInterface device)
    {
        if (!device.IsConfiguration) throw new ArgumentException("This needs a configuration interface.", nameof(device));
    }

    /// <summary>Compares our built-in layout with the connected device's descriptor.</summary>
    /// <returns>The differences; empty when they match.</returns>
    public static IReadOnlyList<string> CompareLayout(HidInterface device)
    {
        var expected = ReportLayout.For(device.Unit);
        var wanted = expected.Axes.ToDictionary(a => $"axis 0x{a.Usage:X2}", a => (a.BitOffset, a.BitSize));
        if (expected.Hat is { } hat) wanted["axis 0x39"] = (hat.BitOffset, hat.BitSize);
        for (var i = 0; i < expected.ButtonCount; i++) wanted[$"button {i + 1}"] = (expected.ButtonBitOffset + i, 1);

        var actual = WithDescriptor(device.Path, ReadFields);
        var differences = new List<string>();
        var length = device.IsDriver ? expected.DriverReportLength : expected.ReportLength;
        if (device.InputReportLength != length) differences.Add($"report is {device.InputReportLength} bytes, expected {length}");
        foreach (var name in wanted.Keys.Union(actual.Keys))
        {
            if (!actual.TryGetValue(name, out var a)) differences.Add($"{name} is missing");
            else if (!wanted.TryGetValue(name, out var w)) differences.Add($"{name} is new");
            else if (a != w) differences.Add($"{name} is at bit {a.Item1} (size {a.Item2}), expected {w.Item1} (size {w.Item2})");
        }
        return differences;
    }

    // Windows doesn't expose bit offsets, so set each field in a blank in-memory report and see which bits change.
    private static Dictionary<string, (int, int)> ReadFields(nint data)
    {
        var caps = GetCaps(data);
        int length = U16(caps, 4);
        ushort buttonCount = U16(caps, 46), valueCount = U16(caps, 48);
        var fields = new Dictionary<string, (int, int)>();

        var values = new byte[Math.Max(1, (int)valueCount) * CapsSize];
        if (valueCount > 0) CheckParser(HidP_GetValueCaps(0, values, ref valueCount, data));
        for (var at = 0; at < valueCount * CapsSize; at += CapsSize)
        {
            if (U16(values, at) >= 0xFF00) continue; // The OpenX56 driver's private part
            ushort size = U16(values, at + 18), usage = U16(values, at + 56);
            var report = new byte[length];
            report[0] = values[at + 2];
            var allBits = size >= 32 ? uint.MaxValue : (1u << size) - 1;
            CheckParser(HidP_SetUsageValue(0, U16(values, at), U16(values, at + 6), usage, allBits, data, report, (uint)length));
            fields[$"axis 0x{usage:X2}"] = (FirstBit(report), size);
        }

        var buttons = new byte[Math.Max(1, (int)buttonCount) * CapsSize];
        if (buttonCount > 0) CheckParser(HidP_GetButtonCaps(0, buttons, ref buttonCount, data));
        for (var at = 0; at < buttonCount * CapsSize; at += CapsSize)
        {
            int first = U16(buttons, at + 56), last = buttons[at + 12] != 0 ? U16(buttons, at + 58) : first;
            for (var button = first; button <= last; button++)
            {
                var report = new byte[length];
                report[0] = buttons[at + 2];
                uint count = 1;
                CheckParser(HidP_SetUsages(0, U16(buttons, at), U16(buttons, at + 6), [(ushort)button], ref count, data, report, (uint)length));
                fields[$"button {button}"] = (FirstBit(report), 1);
            }
        }
        return fields;
    }

    private static int FirstBit(byte[] report)
    {
        for (var bit = 8; bit < report.Length * 8; bit++)
            if ((report[bit / 8] >> (bit % 8) & 1) != 0) return bit;
        return -1;
    }

    private static T WithDescriptor<T>(string path, Func<nint, T> use)
    {
        using var handle = Open(path, MetadataOnly, 0);
        if (!HidD_GetPreparsedData(handle, out var data)) throw new Win32Exception();
        try { return use(data); }
        finally { HidD_FreePreparsedData(data); }
    }

    private static byte[] GetCaps(nint data)
    {
        var caps = new byte[64];
        CheckParser(HidP_GetCaps(data, caps));
        return caps;
    }

    private static SafeFileHandle Open(string path, uint access, uint flags)
    {
        var handle = CreateFileW(path, access, ShareReadWrite, 0, OpenExisting, flags, 0);
        if (!handle.IsInvalid) return handle;
        var error = new Win32Exception();
        handle.Dispose();
        throw error;
    }

    private static void CheckParser(int status)
    {
        if (status != HidpSuccess) throw new InvalidOperationException($"HID descriptor query failed (0x{status:X8}).");
    }

    private static ushort U16(byte[] data, int offset) => BitConverter.ToUInt16(data, offset);
}
