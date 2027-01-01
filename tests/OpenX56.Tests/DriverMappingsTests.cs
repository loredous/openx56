using System.ComponentModel;
using System.IO;
using OpenX56.Core;
using OpenX56.Core.Input;
using OpenX56.Core.Mapping;
using OpenX56.Core.Windows;

namespace OpenX56.Tests;

public class DriverMappingsTests
{
    private static readonly HidInterface Driver = new("driver", X56Unit.Stick, 1, 4, 23, DriverTable.ReportLength);
    private readonly List<int> _sent = []; // How many mappings each table had
    private DriverStatus _status = new(DriverTable.Version, 0);
    private Exception? _failure;
    private int _alreadyOn;

    private DriverMappings Create()
    {
        var mappings = new DriverMappings((_, table) => { if (_failure is { } e) throw e; _sent.Add(BitConverter.ToUInt16(table, 6)); }, _ => _status);
        mappings.WasAlreadyOn += () => _alreadyOn++;
        return mappings;
    }

    private static Dictionary<ModePosition, MappingProfile> Profiles(params ControlMapping[] mappings) => new() { [ModePosition.M1] = new("Test", mappings) };
    private static ControlMapping Trigger(params string[] keys) => new(X56Unit.Stick, "Trigger", keys);

    // MapperTests.cpp gives the driver's code these same bytes.
    [Fact]
    public void Builds_the_table_that_the_driver_reads()
    {
        var (table, tooLong) = DriverTable.Build(new Dictionary<ModePosition, MappingProfile>
        {
            [ModePosition.S1] = new("C", [Trigger("Left Ctrl", "F")]),
            [ModePosition.M1] = new("A", [Trigger("Left Ctrl", "F"), new(X56Unit.Stick, "POV up", ["Space"], PressStyle.Tap)]),
            [ModePosition.M2] = new("B", [new(X56Unit.Throttle, "SW1", ["Mouse back"])]),
        });
        Assert.Empty(tooLong);
        Assert.Equal([0x58, 0x35, 0x36, 0x4D, 1, 0, 4, 0, 0, 0, 0, 0, 0xE0, 0x09, 0, 0, 0, 0, 0, 0, 0, 0, 60, 1, 0x2C, 0, 0, 0, 0, 0, 0, 0,
            1, 1, 5, 0, 0xF4, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0xE0, 0x09, 0, 0, 0, 0, 0, 0], table);
        var report = DriverTable.ToReport(table);
        Assert.Equal((DriverTable.ReportLength, DriverTable.ReportId, 56, 0), (report.Length, report[0], report[1], report[2]));
        Assert.Equal(table, report[3..59]);
    }

    [Fact]
    public void Every_key_has_its_own_number_that_the_driver_takes()
    {
        var usages = OutputKey.All.Select(k => DriverTable.Usage(k.Name)).ToList();
        Assert.Equal(usages.Count, usages.Distinct().Count());
        Assert.All(usages, u => Assert.True(u is (>= 0x04 and <= 0x73) or (>= 0xE0 and <= 0xE7) or (>= 0xF1 and <= 0xF5)));
        Assert.Equal([0x04, 0x1D, 0x27, 0x31, 0x58, 0x73], new[] { "A", "Z", "0", "\\", "Num Enter", "F24" }.Select(k => (int)DriverTable.Usage(k)));
    }

    [Fact]
    public void Every_control_fits_in_a_table_at_once()
    {
        var all = X56Ids.AllUnits.SelectMany(u => MappableControls.For(u).Select(c => new ControlMapping(u, c, ["A", "B", "C", "D", "E", "F", "G", "H"]))).ToList();
        var (table, tooLong) = DriverTable.Build(ModeSwitch.Positions.ToDictionary(p => p, _ => new MappingProfile("All", all)));
        Assert.Empty(tooLong);
        Assert.Equal(DriverTable.ReportLength - 3, table.Length);
    }

    [Fact]
    public void Tells_the_driver_only_about_changes()
    {
        var mappings = Create();
        mappings.SetMappings(Profiles(Trigger("A")));
        mappings.IsOn = true;
        Assert.False(mappings.IsInUse);
        Assert.Empty(_sent); // Nothing to send to yet.
        mappings.Connect(X56Unit.Stick, Driver);
        Assert.True(mappings.IsInUse);
        mappings.SetMappings(Profiles(Trigger("A")));
        mappings.IsOn = true;
        Assert.Equal([1], _sent);
        mappings.SetMappings(Profiles(Trigger("A"), new(X56Unit.Stick, "A", ["B"])));
        mappings.IsPaused = true;
        mappings.SetMappings(Profiles(Trigger("B")));
        mappings.IsPaused = false;
        mappings.IsOn = false;
        Assert.Equal([1, 2, 0, 1, 0], _sent);
    }

    [Fact]
    public void Leaves_the_driver_on_when_the_app_closes_and_finds_it_again()
    {
        var mappings = Create();
        mappings.SetMappings(Profiles(Trigger("A")));
        mappings.Connect(X56Unit.Stick, Driver);
        mappings.IsPaused = true; // The window is in front while it's being closed.
        mappings.IsOn = true;
        mappings.Close();
        mappings.Close();
        mappings.IsOn = false; // Too late to matter
        Assert.Equal([0, 1], _sent);
        Assert.Equal(0, _alreadyOn);

        _status = new(DriverTable.Version, 1);
        var again = Create();
        again.SetMappings(Profiles(Trigger("A")));
        again.Connect(X56Unit.Stick, Driver);
        again.Connect(X56Unit.Throttle, Driver);
        Assert.True(again.IsOn);
        Assert.Equal(1, _alreadyOn);
    }

    [Fact]
    public void Turning_it_off_beats_what_the_driver_was_doing()
    {
        _status = new(DriverTable.Version, 3);
        var mappings = Create();
        mappings.IsOn = false;
        mappings.Connect(X56Unit.Stick, Driver);
        Assert.False(mappings.IsOn);
        Assert.Equal((0, 0), (_alreadyOn, _sent.Single()));
    }

    [Fact]
    public void Explains_problems()
    {
        var mappings = Create();
        mappings.Connect(X56Unit.Throttle, null);
        Assert.Null(mappings.Problem); // Without the driver, it has nothing to say.
        mappings.Connect(X56Unit.Stick, Driver);
        Assert.Contains("throttle isn't using", mappings.Problem);
        mappings.Disconnect(X56Unit.Throttle);
        Assert.Null(mappings.Problem);

        mappings.SetMappings(Profiles(Trigger("A", "B", "C", "D", "E", "F", "G", "H", "I")));
        Assert.Contains("leaves out Trigger", mappings.Problem);
        _failure = new Win32Exception(31);
        mappings.SetMappings(Profiles(Trigger("A")));
        mappings.IsOn = true;
        Assert.Contains("couldn't be given", mappings.Problem);

        _failure = null;
        _sent.Clear();
        _status = new(DriverTable.Version + 1, 0);
        mappings.Connect(X56Unit.Stick, Driver);
        mappings.IsOn = false;
        Assert.Contains("different version", mappings.Problem);
        Assert.Empty(_sent);
    }

    [Fact]
    public void Keys_left_to_the_driver_arent_pressed_twice()
    {
        var sent = new List<string>();
        using var engine = new MappingEngine((key, down) => { sent.Add($"{(down ? "+" : "-")}{key.Name}"); return null; }, () => new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)), (_, _) => { });
        engine.SetMappings(Profiles(Trigger("A")));
        engine.IsOn = true;
        void Stick(ulong buttons) => engine.Update(X56Unit.Stick, new(ReportLayout.Stick, new int[5], HatDirection.Centered, buttons));
        Stick(0);
        Stick(1);
        engine.LeaveToDriver(X56Unit.Stick, true); // Lets go of what it was holding.
        Stick(0);
        Stick(1);
        Assert.Equal(["+A", "-A"], sent);
        // The Mode switch still has to be followed, for the app's display.
        engine.LeaveToDriver(X56Unit.Throttle, true);
        engine.Update(X56Unit.Throttle, new(ReportLayout.Throttle, new int[8], HatDirection.Centered, 1UL << ReportLayout.Throttle.ButtonNames.ToList().IndexOf("Mode M2")));
        Assert.Equal(ModePosition.M2, engine.Mode);
        engine.LeaveToDriver(X56Unit.Stick, false);
        engine.Update(X56Unit.Throttle, new(ReportLayout.Throttle, new int[8], HatDirection.Centered, 1UL << ReportLayout.Throttle.ButtonNames.ToList().IndexOf("Mode M1")));
        Stick(0);
        Stick(1);
        Assert.Equal(["+A", "-A", "+A"], sent);
    }

    [Fact]
    public void Tab_says_which_buttons_games_still_see()
    {
        var folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        using var engine = new MappingEngine((_, _) => null, () => new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)), (_, _) => { });
        var mappings = Create();
        var view = new App.ViewModels.MappingViewModel(engine, new(folder), new(folder), mappings);
        mappings.Connect(X56Unit.Stick, Driver);
        mappings.Connect(X56Unit.Throttle, null);
        view.Select(X56Unit.Stick, "Trigger");
        Assert.Contains("instead of the X56's own button", view.GameText);
        view.Select(X56Unit.Throttle, "SW1");
        Assert.Contains("still sees the X56's own button", view.GameText);
        mappings.Disconnect(X56Unit.Stick);
        view.Select(X56Unit.Stick, "Trigger");
        Assert.Contains("still sees the X56's own button", view.GameText);
    }

    [Fact]
    public void Reads_the_x56s_own_report_from_the_drivers()
    {
        Assert.True(Driver.IsDriver);
        Assert.False((Driver with { FeatureReportLength = 0 }).IsDriver); // The X56's own joystick
        Assert.False((Driver with { UsagePage = 0xFF00, Usage = 1 }).IsDriver); // Its configuration interface
        byte[] sent = [ReportLayout.DriverReportId, .. new byte[11], 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11];
        var report = ReportLayout.Stick.FromDriver(sent);
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11], report);
        Assert.True(ReportLayout.Stick.Decode(report).PressedButtons.Any());
        Assert.Equal(14, ReportLayout.Throttle.FromDriver([1, .. new byte[26]]).Length);
        Assert.Throws<ArgumentException>(() => ReportLayout.Throttle.FromDriver(sent));
        Assert.Throws<ArgumentException>(() => ReportLayout.Stick.FromDriver([0, .. sent[1..]]));
    }
}
