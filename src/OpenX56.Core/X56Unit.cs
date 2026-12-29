using System.Text.RegularExpressions;

namespace OpenX56.Core;

public enum X56Unit { Stick, Throttle }

public static partial class X56Ids
{
    public const ushort VendorId = 0x0738;
    public const ushort StickProductId = 0x2221;
    public const ushort ThrottleProductId = 0xA221;

    public static IReadOnlyList<X56Unit> AllUnits { get; } = [X56Unit.Stick, X56Unit.Throttle];

    public static X56Unit? FromIds(ushort vendorId, ushort productId) => (vendorId, productId) switch
    {
        (VendorId, StickProductId) => X56Unit.Stick,
        (VendorId, ThrottleProductId) => X56Unit.Throttle,
        _ => null,
    };

    /// <summary>Identifies an X56 unit from a device instance ID or interface path.</summary>
    public static X56Unit? FromDeviceId(string id)
    {
        var match = VidPid().Match(id);
        return match.Success
            ? FromIds(Convert.ToUInt16(match.Groups[1].Value, 16), Convert.ToUInt16(match.Groups[2].Value, 16))
            : null;
    }

    [GeneratedRegex("VID_([0-9A-F]{4})&PID_([0-9A-F]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex VidPid();
}
