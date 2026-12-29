using System.IO;
using OpenX56.App.ViewModels;
using OpenX56.Core;
using OpenX56.Core.Input;
using OpenX56.Core.Mapping;

namespace OpenX56.Tests;

public sealed class MappingTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"openx56-profiles-{Guid.NewGuid():N}");
    private readonly List<string> _sent = [];
    private readonly List<Action> _later = [];
    private readonly List<double> _delays = [];
    private readonly MappingEngine _engine;

    public MappingTests() => _engine = new((key, down) => { _sent.Add($"{(down ? "+" : "-")}{key.Name}"); return null; },
        () => new(TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(33)), (delay, action) => { _delays.Add(delay.TotalMilliseconds); _later.Add(action); });

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    private string Sent() { var text = string.Join(" ", _sent); _sent.Clear(); return text; }

    private static ControlMapping Map(string control, params string[] keys) => new(X56Unit.Stick, control, keys);

    private static ControllerState State(HatDirection hat, params string[] on) => new(ReportLayout.Stick, [0, 0, 0, 0, 0], hat,
        on.Aggregate(0UL, (bits, name) => bits | 1UL << ReportLayout.Stick.ButtonNames.ToList().IndexOf(name)));

    private void Stick(params string[] on) => _engine.Update(X56Unit.Stick, State(HatDirection.Centered, on));

    private void SetMappings(params ControlMapping[] mappings)
    {
        var profile = new MappingProfile("Test", mappings);
        _engine.SetMappings(ModeSwitch.Positions.ToDictionary(p => p, _ => profile));
    }

    private void Throttle(params string[] on) => _engine.Update(X56Unit.Throttle, ThrottleState(on));

    private static ControllerState ThrottleState(params string[] on) => new(ReportLayout.Throttle, new int[ReportLayout.Throttle.Axes.Count], HatDirection.Centered,
        on.Aggregate(0UL, (bits, name) => bits | 1UL << ReportLayout.Throttle.ButtonNames.ToList().IndexOf(name)));

    private void Start(params ControlMapping[] mappings)
    {
        SetMappings(mappings);
        _engine.IsOn = true;
        Stick();
    }

    [Fact]
    public void Sends_nothing_until_turned_on()
    {
        SetMappings(Map("Trigger", "Space"));
        Stick();
        Stick("Trigger");
        _engine.IsOn = true; // Already held, so it waits for the next press.
        Stick("Trigger", "A");
        Assert.Equal("", Sent());
        Stick();
        Stick("Trigger");
        Stick();
        Assert.Equal("+Space -Space", Sent());
    }

    [Fact]
    public void Holds_combinations_and_lets_go_in_reverse()
    {
        Start(Map("Trigger", "Left Ctrl", "Left Shift", "F"));
        Stick("Trigger");
        Stick("Trigger", "A"); // Another report while it's held.
        Assert.Equal("+Left Ctrl +Left Shift +F", Sent());
        Stick();
        Assert.Equal("-F -Left Shift -Left Ctrl", Sent());
    }

    [Fact]
    public void Shared_key_goes_up_with_the_last_control()
    {
        Start(Map("Trigger", "Left Ctrl", "A"), Map("A", "Left Ctrl", "B"));
        Stick("Trigger");
        Stick("Trigger", "A");
        Stick("A");
        Assert.Equal("+Left Ctrl +A +B -A", Sent());
        Stick();
        Assert.Equal("-B -Left Ctrl", Sent());
    }

    [Fact]
    public void Tap_is_short_however_long_the_control_is_on()
    {
        Start(Map("Trigger", "G") with { Press = PressStyle.Tap });
        Stick("Trigger");
        Assert.Equal("+G", Sent());
        _later[0]();
        Assert.Equal("-G", Sent());
        Stick();
        Assert.Equal("", Sent());
    }

    [Fact]
    public void Held_key_repeats_like_a_keyboard()
    {
        Start(Map("Trigger", "Left Ctrl", "A"), Map("A", "B"), Map("B", "Mouse left"));
        Stick("Trigger");
        _later[0]();
        _later[1]();
        Assert.Equal("+Left Ctrl +A +A +A", Sent()); // Only the last key of a combination.
        Assert.Equal([500, 33, 33], _delays);

        Stick("Trigger", "A"); // Another key takes over, and the first doesn't start again.
        _later[2]();
        _later[3]();
        Assert.Equal("+B +B", Sent());
        Stick("Trigger");
        foreach (var action in _later.ToList()) action();
        Assert.Equal("-B", Sent());
        Stick();
        Sent();

        var count = _later.Count;
        Stick("B");
        Assert.Equal(count, _later.Count); // Mouse buttons don't repeat.
    }

    public static TheoryData<string> WaysToStop => ["off", "paused", "other mappings", "disconnected", "disposed"];

    [Theory]
    [MemberData(nameof(WaysToStop))]
    public void Nothing_stays_down_when_mapping_stops(string way)
    {
        Start(Map("Trigger", "Left Ctrl", "Space"), Map("A", "G") with { Press = PressStyle.Tap });
        Stick("Trigger", "A");
        Sent();
        switch (way)
        {
            case "off": _engine.IsOn = false; break;
            case "paused": _engine.IsPaused = true; break;
            case "other mappings": SetMappings(); break;
            case "disconnected": _engine.Update(X56Unit.Stick, null); break;
            default: _engine.Dispose(); break;
        }
        foreach (var action in _later) action(); // The tap finishes by itself after a disconnect, and mustn't be released twice otherwise.
        Assert.Equal(["-G", "-Left Ctrl", "-Space"], _sent.Order());
        _sent.Clear();
        Stick("Trigger", "A");
        Assert.Equal("", Sent());
    }

    [Fact]
    public void Pov_diagonal_presses_both_directions_and_halves_are_separate()
    {
        SetMappings(Map("POV up", "W"), Map("POV right", "D"), new(X56Unit.Throttle, "Mini-stick press", ["E"]));
        _engine.IsOn = true;
        Stick();
        _engine.Update(X56Unit.Stick, State(HatDirection.Up));
        _engine.Update(X56Unit.Stick, State(HatDirection.UpRight));
        _engine.Update(X56Unit.Stick, State(HatDirection.Right));
        Assert.Equal("+W +D -W", Sent());
        Stick("Mini-stick press"); // The throttle has one with the same name.
        Assert.Equal("-D", Sent());
    }

    [Fact]
    public void Mode_switch_changes_the_profile()
    {
        MappingProfile flight = new("Flight", [Map("Trigger", "A"), Map("B", "C")]), combat = new("Combat", [Map("Trigger", "Space")]);
        _engine.SetMappings(new Dictionary<ModePosition, MappingProfile> { [ModePosition.M1] = flight, [ModePosition.M2] = combat });
        _engine.IsOn = true;
        Stick();
        Assert.Null(_engine.Mode);
        Stick("Trigger"); // M1 applies until the throttle says otherwise.
        Throttle("Mode M1");
        Assert.Equal("+A", Sent());
        Throttle(); // Between two positions.
        Assert.Equal("", Sent());
        Throttle("Mode M2"); // Lets go, and the held trigger waits for its next press.
        Assert.Equal(("-A", ModePosition.M2), (Sent(), _engine.Mode));
        Stick();
        Stick("Trigger");
        Stick();
        Stick("B"); // Only in the other profile.
        Assert.Equal("+Space -Space", Sent());
        Throttle("Mode M3"); // S1 has no profile.
        Stick("Trigger");
        Assert.Equal(("", ModePosition.S1), (Sent(), _engine.Mode));
        Stick();
        Throttle("Mode M2");
        _engine.Update(X56Unit.Throttle, null); // Unplugging the throttle keeps its last position.
        Stick("Trigger");
        Assert.Equal("+Space", Sent());
    }

    [Fact]
    public void Positions_that_share_a_profile_do_not_let_go()
    {
        Start(Map("Trigger", "A"));
        Throttle("Mode M1");
        Stick("Trigger");
        Throttle("Mode M2");
        Assert.Equal("+A", Sent());
        Stick();
        Assert.Equal("-A", Sent());
    }

    [Fact]
    public void Tab_follows_the_mode_switch_and_remembers_each_profile()
    {
        var modes = Path.Combine(_folder, "modes");
        var store = new ProfileStore(_folder);
        store.Save(new("Flight", [Map("Trigger", "A")]), false);
        var view = new MappingViewModel(_engine, store, new(modes));
        Assert.Equal(["M1: Flight", "M2: Flight", "S1: Flight"], view.Modes.Select(m => m.Text));
        Assert.Equal("M2 and S1 use this profile too.", view.SharedText);
        Assert.False(Directory.Exists(modes));

        void Turn(string to) { Throttle(to); view.UpdateLive(_ => null); }
        Turn("Mode M2");
        Assert.True(view.Modes[1].IsShown);
        view.NewName = "Combat";
        view.CreateCommand.Execute(null);
        view.Select(X56Unit.Stick, "Trigger");
        view.ChosenKey = "Space";
        Assert.Equal(["M1: Flight", "M2: Combat", "S1: Flight"], view.Modes.Select(m => m.Text));
        Assert.Equal("", view.SharedText);

        view.IsOn = true;
        Stick();
        Stick("Trigger");
        Stick();
        Turn("Mode M1");
        Assert.Equal(("Flight", "A"), (view.SelectedProfile, view.KeysText));
        Stick("Trigger");
        Stick();
        Assert.Equal("+Space -Space +A -A", Sent());

        // Looking at another position doesn't change what's sent, and lasts until the switch is turned.
        view.Modes[1].IsShown = true;
        view.UpdateLive(_ => null);
        Assert.Equal(("Combat", false), (view.SelectedProfile, view.Modes[0].IsShown));
        Stick("Trigger");
        Stick();
        Assert.Equal("+A -A", Sent());

        var again = new MappingViewModel(_engine, store, new(modes));
        Assert.Equal(["M1: Flight", "M2: Combat", "S1: Flight"], again.Modes.Select(m => m.Text));
        File.Delete(Path.Combine(_folder, "Combat.json"));
        again = new(_engine, store, new(modes));
        Assert.Equal("M2: no profile", again.Modes[1].Text);
        Assert.Contains("Combat, wasn't found", again.Status);
        File.WriteAllText(Path.Combine(modes, "Mode switch.json"), "broken");
        again = new(_engine, store, new(modes));
        Assert.Equal("M2: Flight", again.Modes[1].Text);
        Assert.Contains("Mode switch.json", again.Status);
    }

    [Fact]
    public void Every_control_but_the_mode_switch_can_be_mapped()
    {
        foreach (var unit in X56Ids.AllUnits)
        {
            var layout = ReportLayout.For(unit);
            Assert.Equal(MappableControls.For(unit).Count, MappableControls.For(unit).Distinct().Count());
            for (var i = 0; i < layout.ButtonCount; i++)
            {
                var on = MappableControls.Pressed(new(layout, new int[layout.Axes.Count], HatDirection.Centered, 1UL << i));
                Assert.Equal(layout.ButtonNames[i] is { } name && !name.StartsWith("Mode", StringComparison.Ordinal) ? [name] : [], on);
                Assert.Subset(MappableControls.For(unit).ToHashSet(), on.ToHashSet());
            }
        }
    }

    [Fact]
    public void Keys_have_their_own_names_and_codes()
    {
        Assert.Equal(OutputKey.All.Count, OutputKey.All.Select(k => (k.ScanCode, k.IsExtended, k.Mouse)).Distinct().Count());
        Assert.Equal((0x39, 0x1E, 0x0B, 0x58, 0x6E), (OutputKey.Find("space")!.ScanCode, OutputKey.Find("A")!.ScanCode, OutputKey.Find("0")!.ScanCode, OutputKey.Find("F12")!.ScanCode, OutputKey.Find("F23")!.ScanCode));
    }

    [Theory]
    [InlineData(0x26, "Up")]
    [InlineData(0x2D, "Insert")]
    [InlineData(0x68, "Num 8")]
    [InlineData(0x20, "Space")]
    [InlineData(0xA3, "Right Ctrl")]
    [InlineData(0xA0, "Left Shift")]
    [InlineData(0x5B, "Left Windows")]
    [InlineData(0x13, null)] // Pause
    public void Pressed_keys_are_recognized(int virtualKey, string? name) =>
        Assert.Equal(name, OpenX56.Core.Windows.KeySender.FromVirtualKey(virtualKey)?.Name);

    [Fact]
    public void Profiles_come_back_as_saved()
    {
        var store = new ProfileStore(_folder);
        Assert.Empty(store.Load().Profiles);
        Assert.False(Directory.Exists(_folder));
        ControlMapping[] mappings = [Map("Trigger", "Left Ctrl", "'"), new(X56Unit.Throttle, "TGL1 up", ["Mouse left"], PressStyle.Tap)];
        store.Save(new("Space sim", mappings), false);
        var profile = Assert.Single(store.Load().Profiles);
        Assert.Equal("Space sim", profile.Name);
        Assert.Equal(mappings.Select(m => $"{m.Unit} {m.Control} {string.Join("+", m.Keys)} {m.Press}"), profile.Mappings.Select(m => $"{m.Unit} {m.Control} {string.Join("+", m.Keys)} {m.Press}"));
        Assert.ThrowsAny<IOException>(() => store.Save(new("space sim", []), false));
        Assert.Throws<ArgumentException>(() => store.Save(new(@"..\escape", []), true));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{ "Version": 2, "Mappings": [] }""")]
    [InlineData("""{ "Version": 1, "Mappings": null }""")]
    [InlineData("""{ "Version": 1, "Mappings": [null] }""")]
    [InlineData("""{ "Version": 1, "Mappings": [], "Mode": "M1" }""")]
    [InlineData("""{ "Version": 1, "Mappings": [{ "Unit": "Stick", "Control": "Trigger", "Keys": ["Nope"], "Press": "Hold" }] }""")]
    [InlineData("""{ "Version": 1, "Mappings": [{ "Unit": "Stick", "Control": "Trigger", "Keys": [], "Press": "Hold" }] }""")]
    [InlineData("""{ "Version": 1, "Mappings": [{ "Unit": "Stick", "Control": "TGL1 up", "Keys": ["A"], "Press": "Hold" }] }""")]
    [InlineData("""{ "Version": 1, "Mappings": [{ "Unit": "Stick", "Control": "A", "Keys": ["A"], "Press": "Hold" }, { "Unit": "Stick", "Control": "A", "Keys": ["B"], "Press": "Hold" }] }""")]
    public void Files_it_cannot_use_are_reported(string contents)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "bad.json"), contents);
        var (profiles, unusable) = new ProfileStore(_folder).Load();
        Assert.Empty(profiles);
        Assert.Equal(["bad.json"], unusable);
        Assert.Contains("bad.json", new MappingViewModel(_engine, new(_folder), new(Path.Combine(_folder, "modes"))).Status);
    }

    [Fact]
    public void Tab_maps_a_control_and_keeps_it()
    {
        var store = new ProfileStore(_folder);
        var modes = new ModeStore(Path.Combine(_folder, "modes"));
        var view = new MappingViewModel(_engine, store, modes);
        Assert.False(view.IsOn);
        Assert.False(Directory.Exists(_folder));

        // Using the trigger picks it, but one that's already on doesn't.
        view.UpdateLive(u => u == X56Unit.Stick ? State(HatDirection.Centered, "A") : null);
        Assert.Null(view.Selected);
        view.UpdateLive(u => u == X56Unit.Stick ? State(HatDirection.Centered, "A", "Trigger") : null);
        Assert.Equal("Trigger", view.Selected?.Label);

        view.IsCapturing = true;
        view.CaptureDown(OutputKey.Find("Left Ctrl"));
        view.CaptureDown(OutputKey.Find("Left Ctrl"));
        view.CaptureDown(OutputKey.Find("Space"));
        view.CaptureUp(OutputKey.Find("Space"));
        view.CaptureUp(OutputKey.Find("Left Ctrl"));
        Assert.Equal(("Left Ctrl + Space", false, "Default"), (view.KeysText, view.IsCapturing, view.SelectedProfile));
        view.ChosenKey = "Space";
        view.IsTap = true;

        view.IsOn = true;
        Stick();
        Stick("Trigger");
        Assert.Equal(("+Space", "Mapping (on)"), (Sent(), view.TabName));

        view.NewName = "default";
        Assert.False(view.CanCreate);
        view.NewName = "Other";
        view.CreateCommand.Execute(null);
        Assert.Equal(("Other", "Nothing", "-Space"), (view.SelectedProfile, view.KeysText, Sent()));
        view.SelectedProfile = "Default";
        Assert.Equal(("Space", true), (view.KeysText, view.IsTap));

        var again = new MappingViewModel(_engine, store, modes);
        Assert.Equal(["Default", "Other"], again.ProfileNames);
        again.SelectedProfile = "Default";
        Assert.Equal("Space", again.Rows.Single(r => r.IsMapped).KeysText);
        again.Selected = again.Rows.Single(r => r.IsMapped);
        again.ClearCommand.Execute(null);
        Assert.Empty(store.Load().Profiles.Single(p => p.Name == "Default").Mappings);
    }
}
