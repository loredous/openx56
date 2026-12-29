using System.Runtime.InteropServices;
using System.Text;

namespace OpenX56.Core.Windows;

/// <summary>Read-only queries to the Windows device tree.</summary>
internal static class ConfigManager
{
    private const int Success = 0, BufferSmall = 0x1A;
    private const uint FilterEnumerator = 0x1, FilterPresent = 0x100, HasProblem = 0x400;

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct PropertyKey(Guid Category, uint Id);

    private static readonly Guid DeviceCategory = new("a45c254e-df1c-4efd-8020-67d146a850e0");
    private static readonly Guid DriverCategory = new("a8b865dd-2e3d-4094-ad97-e593a70c75d6");

    internal static readonly PropertyKey Description = new(DeviceCategory, 2);
    internal static readonly PropertyKey ClassName = new(DeviceCategory, 9);
    internal static readonly PropertyKey FriendlyName = new(DeviceCategory, 14);
    internal static readonly PropertyKey DriverVersion = new(DriverCategory, 3);
    internal static readonly PropertyKey DriverInf = new(DriverCategory, 5);
    internal static readonly PropertyKey DriverProvider = new(DriverCategory, 9);
    internal static readonly PropertyKey Stack = new(new("540b947e-8b40-45bc-a8a2-6a0b894cbda2"), 14);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_List_SizeW(out uint length, string? filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_ListW(string? filter, [Out] char[] buffer, uint length, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_List_SizeW(out uint length, in Guid guid, string? deviceId, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_ListW(in Guid guid, string? deviceId, [Out] char[] buffer, uint length, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Locate_DevNodeW(out uint node, string deviceId, uint flags);
    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint node, uint flags);
    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Get_DevNode_PropertyW(uint node, in PropertyKey key, out uint type, [Out] byte[]? buffer, ref uint size, uint flags);

    internal static IEnumerable<string> PresentDeviceIds(string enumerator) => ReadList(
        (out uint n) => CM_Get_Device_ID_List_SizeW(out n, enumerator, FilterEnumerator | FilterPresent),
        (b, n) => CM_Get_Device_ID_ListW(enumerator, b, n, FilterEnumerator | FilterPresent));

    internal static IEnumerable<string> PresentInterfaces(Guid interfaceClass) => ReadList(
        (out uint n) => CM_Get_Device_Interface_List_SizeW(out n, interfaceClass, null, 0),
        (b, n) => CM_Get_Device_Interface_ListW(interfaceClass, null, b, n, 0));

    internal static uint? Locate(string deviceId) => CM_Locate_DevNodeW(out var node, deviceId, 0) == Success ? node : null;

    /// <returns>The Device Manager problem code, or 0 when the device is healthy.</returns>
    internal static uint Problem(uint node)
    {
        Check(CM_Get_DevNode_Status(out var status, out var problem, node, 0));
        return (status & HasProblem) != 0 ? problem : 0;
    }

    internal static string? GetString(uint node, PropertyKey key) => GetStrings(node, key).FirstOrDefault();

    internal static IReadOnlyList<string> GetStrings(uint node, PropertyKey key)
    {
        uint size = 0;
        if (CM_Get_DevNode_PropertyW(node, key, out _, null, ref size, 0) != BufferSmall) return [];
        var buffer = new byte[size];
        return CM_Get_DevNode_PropertyW(node, key, out _, buffer, ref size, 0) == Success
            ? Encoding.Unicode.GetString(buffer, 0, (int)size).Split('\0', StringSplitOptions.RemoveEmptyEntries)
            : [];
    }

    private delegate int SizeQuery(out uint length);

    private static string[] ReadList(SizeQuery size, Func<char[], uint, int> read)
    {
        // The list can grow between the two calls when a device is plugged in.
        for (var attempt = 0; ; attempt++)
        {
            Check(size(out var length));
            var buffer = new char[length];
            var result = read(buffer, length);
            if (result == BufferSmall && attempt < 5) continue;
            Check(result);
            return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        }
    }

    private static void Check(int result)
    {
        if (result != Success) throw new InvalidOperationException($"Windows device query failed (CONFIGRET 0x{result:X}).");
    }
}
