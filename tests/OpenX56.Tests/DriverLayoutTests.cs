using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using OpenX56.Core;
using OpenX56.Core.Input;
using OpenX56.Core.Mapping;

namespace OpenX56.Tests;

/// <summary>The driver has its own copy of where the controls are, which must match the app's.</summary>
public class DriverLayoutTests
{
    private const int ReportIdBits = 8; // The app's positions count the report ID, which the driver doesn't receive.

    [Fact]
    public void TheDriverFindsControlsWhereTheAppDoes()
    {
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Driver", "Mapper.cpp"));
        var rows = Regex.Matches(source, @"^\s+\{(\d+), (\d+), (\d+), (0x[0-9A-F]+)( \| HatMask)?, (true|false)\},", RegexOptions.Multiline);
        Assert.Equal(2, rows.Count);
        foreach (var (row, unit) in rows.Zip([X56Unit.Stick, X56Unit.Throttle]))
        {
            var layout = ReportLayout.For(unit);
            int Number(int group) => int.Parse(row.Groups[group].Value, CultureInfo.InvariantCulture);
            Assert.Equal(layout.ReportLength - 1, Number(1));
            Assert.Equal(layout.ButtonBitOffset - ReportIdBits, Number(2));
            Assert.Equal(layout.ButtonCount, Number(3));
            var mappable = layout.ButtonNames.Select((name, i) => name is not null && MappableControls.For(unit).Contains(name) ? 1UL << i : 0).Aggregate((a, b) => a | b);
            Assert.Equal(mappable, Convert.ToUInt64(row.Groups[4].Value, 16));
            Assert.Equal(layout.Hat is not null, row.Groups[5].Success);
            Assert.Equal(layout.Hat is not null, bool.Parse(row.Groups[6].Value));
        }
        Assert.Contains($"HatOffset = {ReportLayout.Stick.Hat!.BitOffset - ReportIdBits};", source);
        Assert.Contains($"FirstModeButton = {ReportLayout.Throttle.ButtonNames.ToList().IndexOf("Mode M1")};", source);
    }

    [Fact]
    public void TheDriverAndAppAgreeOnTheirReports()
    {
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Driver", "Reports.h"));
        var ids = Regex.Match(source, @"enum ReportId : uint8_t \{ (JoystickReport) = 1, ([\w, ]+) \};").Groups[2].Value.Split(", ").Prepend("JoystickReport").ToList();
        Assert.Equal((DriverTable.ReportId, ReportLayout.DriverReportId, DriverStatus.ReportId),
            ((byte)(ids.IndexOf("TableReport") + 1), (byte)(ids.IndexOf("JoystickReport") + 1), (byte)(ids.IndexOf("StatusReport") + 1)));
        var controls = X56Ids.AllUnits.Select(u => MappableControls.For(u).Count).ToList();
        Assert.Contains($"MaxEntries = 3 * ({controls[1]} + {controls[0]});", source);
        Assert.Equal(1 + 2 + 8 + 3 * controls.Sum() * 12, DriverTable.ReportLength);
        Assert.Contains($"MaxUsbReport = {ReportLayout.Throttle.ReportLength - 1};", source);
    }
}
