using System.ComponentModel;
using System.Runtime.InteropServices;

namespace OpenX56.Core.Windows;

/// <summary>Asks DirectInput, which the Game Controllers screen relies on, what it can see.</summary>
internal static unsafe class DirectInput
{
    private const int GameControllers = 4, AttachedOnly = 1, Continue = 1;

    [DllImport("dinput8.dll")]
    private static extern int DirectInput8Create(nint instance, int version, in Guid interfaceId, out nint result, nint outer);
    [DllImport("kernel32.dll")] private static extern nint GetModuleHandleW(nint name);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DeviceCallback(nint device, nint context);

    internal static IReadOnlyList<X56Unit> FindX56()
    {
        var interfaceId = new Guid("BF798031-483A-4DA2-AA99-5D64ED369700"); // IDirectInput8W
        Marshal.ThrowExceptionForHR(DirectInput8Create(GetModuleHandleW(0), 0x0800, interfaceId, out var directInput, 0));
        try
        {
            var units = new List<X56Unit>();
            DeviceCallback callback = (device, _) =>
            {
                // DIDEVICEINSTANCEW.guidProduct starts at byte 20: vendor ID, then product ID.
                var vendor = (ushort)Marshal.ReadInt16(device, 20);
                var product = (ushort)Marshal.ReadInt16(device, 22);
                if (X56Ids.FromIds(vendor, product) is { } unit) units.Add(unit);
                return Continue;
            };
            var enumDevices = (delegate* unmanaged[Stdcall]<nint, int, nint, nint, int, int>)(*(nint**)directInput)[4];
            var result = enumDevices(directInput, GameControllers, Marshal.GetFunctionPointerForDelegate(callback), 0, AttachedOnly);
            GC.KeepAlive(callback);
            Marshal.ThrowExceptionForHR(result);
            return units;
        }
        finally { Marshal.Release(directInput); }
    }
}

internal static class RawInput
{
    private const uint DeviceName = 0x20000007, Failed = uint.MaxValue;

    [StructLayout(LayoutKind.Sequential)]
    private struct Device { public nint Handle; public uint Type; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputDeviceList([Out] Device[]? devices, ref uint count, uint size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetRawInputDeviceInfoW(nint device, uint command, [Out] char[]? data, ref uint size);

    internal static IReadOnlyList<X56Unit> FindX56()
    {
        var size = (uint)Marshal.SizeOf<Device>();
        uint count = 0;
        if (GetRawInputDeviceList(null, ref count, size) == Failed) throw new Win32Exception();
        count += 8; // Room for devices plugged in between the two calls.
        var devices = new Device[count];
        var written = GetRawInputDeviceList(devices, ref count, size);
        if (written == Failed) throw new Win32Exception();

        var units = new List<X56Unit>();
        foreach (var device in devices.AsSpan(0, (int)written))
        {
            uint length = 0;
            GetRawInputDeviceInfoW(device.Handle, DeviceName, null, ref length);
            var name = new char[length];
            if (length == 0 || GetRawInputDeviceInfoW(device.Handle, DeviceName, name, ref length) == Failed) continue;
            if (X56Ids.FromDeviceId(new string(name)) is { } unit) units.Add(unit);
        }
        return units;
    }
}
