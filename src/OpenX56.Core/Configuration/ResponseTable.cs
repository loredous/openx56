using System.Buffers.Binary;
using OpenX56.Core.Input;

namespace OpenX56.Core.Configuration;

/// <summary>
/// The position to report for each physical position. The axis follows this table alone; its stored settings only describe it.
/// USB recordings of the Logitech profiler revealed the table and its curve; see the README. The recordings all had a
/// saturation of 1000, so what saturation does here is our own choice.
/// </summary>
public static class ResponseTable
{
    /// <summary>The length in bytes: one byte per entry for a rotary, and two for the others.</summary>
    public const int RotaryLength = 256, StickLength = 65536 * 2, TwistLength = 4096 * 2, LeverLength = 1024 * 2;
    /// <summary>These limits keep an axis usable: a control that never moves would look broken.</summary>
    public const int MaximumDeadband = 900, MinimumTravel = 50, MinimumYSaturation = 100;

    private static bool IsRotary(AxisField axis) => axis.BitSize == 8 && AxisMessages.IsDocumented(axis);
    private static bool IsStickXOrY(AxisField axis) => axis is { BitSize: 16, Usage: 0x30 or 0x31 };
    private static bool IsTwist(AxisField axis) => axis is { BitSize: 12, Usage: 0x35 };
    private static bool IsLever(AxisField axis) => axis is { BitSize: 10, Usage: 0x30 or 0x31 };

    /// <returns>Null when we can build a table for these settings.</returns>
    public static string? FindProblem(AxisField axis, AxisConfiguration settings)
    {
        if (!IsStickXOrY(axis) && !IsTwist(axis) && !IsLever(axis) && !IsRotary(axis)) return $"{axis.Label} can't be changed.";
        if (FindShapeProblem(settings) is { } problem) return problem;
        if (UsesStoredCenter(axis, settings) && settings.HallZero is < 0x4000 or > 0xBFFF)
            return $"The stored center, {settings.HallZero}, is too far from the middle.";
        return null;
    }

    /// <summary>Checks everything except the stored center, which belongs to one particular axis.</summary>
    public static string? FindShapeProblem(AxisConfiguration settings) =>
        AxisChange.FindProblem(settings with { HallZero = 0 }) ?? settings switch
        {
            { Deadband: > MaximumDeadband } => $"The deadband can't be more than {MaximumDeadband / 10}%.",
            { YSaturation: < MinimumYSaturation } => $"The output saturation can't be less than {MinimumYSaturation / 10}%.",
            _ when settings.XSaturation - settings.Deadband < MinimumTravel
                => $"The input saturation must be at least {MinimumTravel / 10} percentage points more than the deadband.",
            _ => null,
        };

    public static byte[] Build(AxisField axis, AxisConfiguration settings)
    {
        if (FindProblem(axis, settings) is { } problem) throw new ArgumentException(problem, nameof(settings));
        int full = axis.Maximum, size = EntrySize(axis);
        var table = new byte[(full + 1) * size];
        for (var i = 0; i <= full; i++)
        {
            // Round down like the profiler, without letting a tiny calculation error lose a whole step.
            var position = (int)Math.Floor(Position(axis, settings, i) + 1e-9);
            if (size == 1) table[i] = (byte)position;
            else BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(i * 2), (ushort)position);
        }
        return table;
    }

    /// <summary>The exact position to report for one physical position, before rounding. Both run from 0 to the axis's maximum.</summary>
    public static double Position(AxisField axis, AxisConfiguration settings, double physical)
    {
        double full = axis.Maximum, reach = settings.YSaturation / 1000.0;
        // Profile J runs one way, from the start.
        if (settings.Profile == 1) return full * reach * Output(physical / full);

        // Profile S has a curve on each side of the center. Only stick X and Y store where that is.
        var usesStored = UsesStoredCenter(axis, settings);
        double center = usesStored ? settings.HallZero : full / 2, middle = usesStored ? axis.Maximum / 2 : full / 2;
        return physical < center
            ? middle - middle * reach * Output((center - physical) / center)
            : middle + (full - middle) * reach * Output((physical - center) / (full - center));

        double Output(double distance)
        {
            // In thousandths, because those are exact.
            var travelled = (distance * 1000 - settings.Deadband) / (settings.XSaturation - settings.Deadband);
            return travelled <= 0 ? 0 : Curve(travelled, settings.Curvature / 1000.0);
        }
    }

    private static int EntrySize(AxisField axis) => IsRotary(axis) ? 1 : 2;

    private static bool UsesStoredCenter(AxisField axis, AxisConfiguration settings) => IsStickXOrY(axis) && settings.Profile == 0;

    /// <summary>
    /// The Logitech profiler's curve, from 0 to 1. It's half of a cubic B-spline whose control points are the start, both
    /// ends, and (bend, 1 - bend) on each side. A bend of 0.5 is a straight line, and more is gentler near the start.
    /// </summary>
    private static double Curve(double input, double bend)
    {
        if (input >= 1) return 1;
        if (bend == 0.5) return input;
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
