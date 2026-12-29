using OpenX56.Core.Input;

namespace OpenX56.Core.Configuration;

/// <summary>
/// The table that makes an axis's settings take effect: the position to report for each physical position.
/// A USB recording of the Logitech profiler revealed it; see the README.
/// </summary>
public static class ResponseTable
{
    public const int Length = 256, MaximumDeadband = 900;
    private const int DefaultSaturation = 1000, DefaultCurvature = 500;

    /// <returns>Null when we know how to build a table for these settings.</returns>
    public static string? FindProblem(AxisField axis, AxisConfiguration settings)
    {
        if (axis.BitSize != 8 || !AxisMessages.IsDocumented(axis))
            return $"Only the throttle's four rotaries can be changed so far, not {axis.Label}.";
        if (settings.XSaturation != DefaultSaturation || settings.YSaturation != DefaultSaturation || settings.Curvature != DefaultCurvature)
            return $"Only the deadband can be changed so far. Saturation must be {DefaultSaturation} and curvature {DefaultCurvature}.";
        if (settings.Deadband > MaximumDeadband) return $"The deadband must be from 0 to {MaximumDeadband}.";
        // We've only seen a deadband with profile S, where it's in the middle. J may put it elsewhere.
        if (settings.Profile != 0 && settings.Deadband != 0) return "A deadband needs profile S.";
        return null;
    }

    /// <summary>Builds a straight line from end to end, with a flat middle as wide as the deadband.</summary>
    public static byte[] Build(AxisField axis, AxisConfiguration settings)
    {
        if (FindProblem(axis, settings) is { } problem) throw new ArgumentException(problem, nameof(settings));

        // Whole numbers keep the result exact. Distances from the center are doubled, because it lies at 127.5.
        const int full = Length - 1;
        int deadband = settings.Deadband, range = 1000 - deadband;
        var table = new byte[Length];
        for (var i = 0; i < Length; i++)
        {
            var distance = 2 * i - full;
            var beyond = Math.Max(0, Math.Abs(distance) * 1000 - full * deadband);
            var position = (double)(full * range + Math.Sign(distance) * beyond) / (2 * range);
            table[i] = (byte)Math.Floor(position);
        }
        return table;
    }
}
