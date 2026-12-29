using System.Buffers.Binary;
using OpenX56.Core.Input;

namespace OpenX56.Core.Configuration;

/// <summary>
/// The table that makes an axis's settings take effect: the position to report for each physical position.
/// USB recordings of the Logitech profiler revealed it; see the README.
/// </summary>
public static class ResponseTable
{
    /// <summary>The length in bytes: one byte per entry for a rotary, and two for the others.</summary>
    public const int RotaryLength = 256, StickLength = 65536 * 2, TwistLength = 4096 * 2, LeverLength = 1024 * 2;
    public const int MaximumDeadband = 900;
    private const int DefaultSaturation = 1000, RotaryCurvature = 500, StickCurvature = 586, TwistCurvature = 800;

    private static bool IsRotary(AxisField axis) => axis.BitSize == 8 && AxisMessages.IsDocumented(axis);
    private static bool IsStickXOrY(AxisField axis) => axis is { BitSize: 16, Usage: 0x30 or 0x31 };
    private static bool IsTwist(AxisField axis) => axis is { BitSize: 12, Usage: 0x35 };
    private static bool IsLever(AxisField axis) => axis is { BitSize: 10, Usage: 0x30 or 0x31 };

    /// <returns>Null when we know how to build a table for these settings.</returns>
    public static string? FindProblem(AxisField axis, AxisConfiguration settings)
    {
        bool stick = IsStickXOrY(axis), twist = IsTwist(axis), lever = IsLever(axis);
        if (!stick && !twist && !lever && !IsRotary(axis))
            return $"Only the stick's X, Y and twist and the throttle's levers and four rotaries can be changed so far, not {axis.Label}.";
        // These are the only values we have recorded tables for.
        var curvature = stick ? StickCurvature : twist ? TwistCurvature : RotaryCurvature;
        if (settings.XSaturation != DefaultSaturation || settings.YSaturation != DefaultSaturation || settings.Curvature != curvature)
            return $"Only the deadband can be changed so far. For {axis.Label}, saturation must be {DefaultSaturation} and curvature {curvature}.";
        if (settings.Deadband is < 0 or > MaximumDeadband) return $"The deadband must be from 0 to {MaximumDeadband}.";
        // Profile S puts the deadband in the middle. J puts it at the start, which we've only seen on a lever.
        if (lever) return settings is { Profile: 1, HallZero: 0 } ? null : "A lever needs profile J and a stored center of 0.";
        if (settings.Profile != 0 && (stick || twist || settings.Deadband != 0)) return "This needs profile S.";
        if (stick && settings.HallZero is < 0x4000 or > 0xBFFF) return $"The stored center, {settings.HallZero}, is too far from the middle.";
        if (twist && settings.HallZero != 0) return "Twist needs a stored center of 0.";
        return null;
    }

    public static byte[] Build(AxisField axis, AxisConfiguration settings)
    {
        if (FindProblem(axis, settings) is { } problem) throw new ArgumentException(problem, nameof(settings));
        return IsRotary(axis) ? BuildRotary(settings.Deadband)
            : IsLever(axis) ? BuildLever(axis.Maximum, settings.Deadband)
            : IsTwist(axis) ? BuildCurve(axis.Maximum, axis.Maximum / 2.0, axis.Maximum / 2.0, settings) // Its center isn't stored.
            : BuildCurve(axis.Maximum, settings.HallZero, axis.Maximum / 2, settings);
    }

    /// <summary>A straight line from end to end, with a flat middle as wide as the deadband.</summary>
    private static byte[] BuildRotary(int deadband)
    {
        // Whole numbers keep the result exact. Distances from the center are doubled, because it lies at 127.5.
        const int full = RotaryLength - 1;
        var range = 1000 - deadband;
        var table = new byte[RotaryLength];
        for (var i = 0; i < table.Length; i++)
        {
            var distance = 2 * i - full;
            var beyond = Math.Max(0, Math.Abs(distance) * 1000 - full * deadband);
            var position = (double)(full * range + Math.Sign(distance) * beyond) / (2 * range);
            table[i] = (byte)Math.Floor(position);
        }
        return table;
    }

    /// <summary>Flat at 0 for the deadband, then a straight line to the end. Entries are big-endian.</summary>
    private static byte[] BuildLever(int full, int deadband)
    {
        var table = new byte[(full + 1) * 2];
        for (var i = 0; i <= full; i++)
        {
            // Whole numbers keep the result exact.
            var position = Math.Max(0, i * 1000 - full * deadband) / (1000 - deadband);
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(i * 2), (ushort)position);
        }
        return table;
    }

    /// <summary>A curve on each side of the center, starting where the deadband ends. Entries are big-endian.</summary>
    /// <param name="full">The highest position.</param>
    /// <param name="center">The physical position at rest.</param>
    /// <param name="middle">What to report there, before rounding down.</param>
    private static byte[] BuildCurve(int full, double center, double middle, AxisConfiguration settings)
    {
        double deadband = settings.Deadband / 1000.0, bend = settings.Curvature / 1000.0;
        var table = new byte[(full + 1) * 2];
        for (var i = 0; i <= full; i++)
        {
            var distance = i < center ? (center - i) / center : (i - center) / (full - center);
            var output = distance <= deadband ? 0 : Curve((distance - deadband) / (1 - deadband), bend);
            var position = i < center ? middle - middle * output : middle + (full - middle) * output;
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(i * 2), (ushort)Math.Floor(position));
        }
        return table;
    }

    /// <summary>
    /// The Logitech profiler's curve, from 0 at the center to 1 at the end. It's half of a cubic B-spline whose
    /// control points are the center, both ends, and (bend, 1 - bend) on each side.
    /// </summary>
    private static double Curve(double input, double bend)
    {
        if (input >= 1) return 1;
        // The curve gives both input and output for a parameter t, so search for the t that gives this input.
        double low = 0, high = 1;
        for (var i = 0; i < 40; i++)
        {
            var t = (low + high) / 2;
            if (Bezier(t, bend) < input) low = t; else high = t;
        }
        return Bezier(low, 1 - bend);

        // One coordinate of the curve through 0, control / 2, control and 1.
        static double Bezier(double t, double control)
        {
            var rest = 1 - t;
            return 1.5 * rest * rest * t * control + 3 * rest * t * t * control + t * t * t;
        }
    }
}
