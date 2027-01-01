using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Data;
using OpenX56.Core;
using OpenX56.Core.Input;
using OpenX56.Core.Mapping;

namespace OpenX56.App.ViewModels;

/// <summary>One control on the X56 and the keys it presses.</summary>
public sealed class MappingRow(X56Unit unit, string control) : Observable
{
    private ControlMapping? _mapping;

    public X56Unit Unit { get; } = unit;
    public string Control { get; } = control;
    public string Label => Control;
    public string Group => Unit.ToString();
    public string KeysText => _mapping is null ? "" : string.Join(" + ", _mapping.Keys);
    public bool IsMapped => _mapping is not null;
    public string ListName => IsMapped ? $"{Label}, {KeysText}" : $"{Label}, not mapped";

    public ControlMapping? Mapping
    {
        get => _mapping;
        set { _mapping = value; Notify(""); }
    }
}

/// <summary>A position of the Mode switch and the profile it uses.</summary>
public sealed class ModeChoice(ModePosition position, Action<ModePosition> select) : Observable
{
    private bool _isShown;
    private string? _profile;

    public ModePosition Position { get; } = position;
    public string Text => $"{Position}: {Profile ?? "no profile"}";
    public string? Profile { get => _profile; set { if (Set(ref _profile, value)) Notify(nameof(Text)); } }

    /// <summary>True for the position that the tab is showing, which needn't be where the switch is.</summary>
    public bool IsShown
    {
        get => _isShown;
        set { if (Set(ref _isShown, value) && value) select(Position); }
    }
}

/// <summary>Chooses which keys the X56's controls press, and turns that on and off.</summary>
public sealed class MappingViewModel : Observable
{
    private readonly MappingEngine _engine;
    private readonly DriverMappings? _driver;
    private readonly ProfileStore _store;
    private readonly ModeStore _modeStore;
    private readonly Dictionary<X56Unit, IReadOnlySet<string>> _seen = [];
    private readonly List<OutputKey> _captured = [];
    private Dictionary<string, MappingProfile> _profiles = new(StringComparer.OrdinalIgnoreCase);
    private MappingRow? _selected;
    private ModePosition _shown;
    private ModePosition? _followed;
    private string _newName = "", _status = "";
    private bool _isCapturing;

    public MappingViewModel(MappingEngine engine, ProfileStore store, ModeStore modeStore, DriverMappings? driver = null)
    {
        (_engine, _store, _modeStore, _driver) = (engine, store, modeStore, driver);
        Modes = [.. ModeSwitch.Positions.Select(p => new ModeChoice(p, ShowMode))];
        Rows = [.. X56Ids.AllUnits.SelectMany(u => MappableControls.For(u).Select(c => new MappingRow(u, c)))];
        RowList = new ListCollectionView(Rows.ToList());
        RowList.GroupDescriptions!.Add(new PropertyGroupDescription(nameof(MappingRow.Group)));
        RowList.MoveCurrentToPosition(-1);
        CaptureCommand = new(_ => { IsCapturing = !IsCapturing; return Task.CompletedTask; });
        ClearCommand = new(_ => { Change(null); return Task.CompletedTask; });
        CreateCommand = new(_ => { Create(); return Task.CompletedTask; });
        Load();
    }

    public IReadOnlyList<ModeChoice> Modes { get; }
    public IReadOnlyList<MappingRow> Rows { get; }
    public ListCollectionView RowList { get; }
    public AsyncCommand CaptureCommand { get; }
    public AsyncCommand ClearCommand { get; }
    public AsyncCommand CreateCommand { get; }

    /// <summary>For the keys that can't be captured by pressing them, such as mouse buttons.</summary>
    public IReadOnlyList<string> KeyNames { get; } = [.. OutputKey.All.Select(k => k.Name)];
    public ObservableCollection<string> ProfileNames { get; } = [];

    public string Status { get => _status; private set => Set(ref _status, value); }
    public string TabName => IsOn ? "Mapping (on)" : "Mapping";
    public string StateText => (_driver?.Problem ?? _engine.Problem) is { } problem && IsOn ? problem
        : IsOn && _driver is { IsInUse: true } ? "On. The driver presses the keys, even after OpenX56 closes. They stop while this window is in front."
        : IsOn ? "On. Keys are sent while another window is in front, and stop when OpenX56 closes."
        : "Off. Nothing is sent.";
    public string ModeText => _engine.Mode is { } mode ? $"The switch is at {mode}." : "The switch's position isn't known until the throttle is used, so M1 applies.";
    /// <summary>A warning that changes here count for other positions too.</summary>
    public string SharedText => SelectedProfile is { } name && Modes.Where(m => m.Position != _shown && m.Profile == name).Select(m => $"{m.Position}").ToList() is { Count: > 0 } others
        ? $"{string.Join(" and ", others)} {(others.Count == 1 ? "uses" : "use")} this profile too." : "";

    public bool IsOn
    {
        get => _engine.IsOn;
        set
        {
            _engine.IsOn = value;
            if (_driver is not null) _driver.IsOn = value;
            NotifyState();
        }
    }

    public MappingRow? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            IsCapturing = false;
            NotifySelected();
        }
    }

    /// <summary>What a game sees of the selected control, which depends on the driver.</summary>
    public string GameText => (Selected is { } row && _driver?.IsUsedBy(row.Unit) == true
        ? "While Send keys is on, games see the key instead of the X56's own button."
        : "The game still sees the X56's own button too, so clear its binding in the game if both do something.")
        + " Some online games don't allow mapped keys.";
    public bool HasSelection => Selected is not null;
    public bool HasNoSelection => Selected is null;
    public string KeysText => Selected is { IsMapped: true } row ? row.KeysText : "Nothing";
    public string CaptureLabel => IsCapturing ? "Cancel" : "Press a key to map";
    public string CaptureHelp => IsCapturing
        ? _captured.Count == 0 ? "Press the key now, or hold several together, such as Ctrl and F." : string.Join(" + ", _captured.Select(k => k.Name))
        : "";

    /// <summary>The single key that's mapped, or null when it's a combination or nothing.</summary>
    public string? ChosenKey
    {
        get => Selected?.Mapping is { Keys.Count: 1 } m ? OutputKey.Find(m.Keys[0])?.Name : null;
        set { if (value is not null && value != ChosenKey) SetKeys([value]); }
    }

    public bool IsTap
    {
        get => Selected?.Mapping?.Press == PressStyle.Tap;
        set { if (Selected?.Mapping is { } m && value != IsTap) Change(m with { Press = value ? PressStyle.Tap : PressStyle.Hold }); }
    }

    /// <summary>True while the next key pressed on the keyboard will be used for the mapping.</summary>
    public bool IsCapturing
    {
        get => _isCapturing;
        set
        {
            if (value && Selected is null) return;
            _captured.Clear();
            if (Set(ref _isCapturing, value)) Notify(nameof(CaptureLabel));
            Notify(nameof(CaptureHelp));
        }
    }

    /// <summary>The profile of the position that's showing.</summary>
    public string? SelectedProfile
    {
        get => Modes[(int)_shown].Profile;
        set
        {
            if (value is null || value == SelectedProfile) return;
            IsCapturing = false;
            Modes[(int)_shown].Profile = value;
            ShowProfile();
            UpdateEngine();
            Status = SaveModes($"{_shown} uses {value} now.");
        }
    }

    /// <summary>Shows a position's profile, without needing the switch to be there.</summary>
    public void ShowMode(ModePosition position)
    {
        IsCapturing = false;
        _followed = _engine.Mode; // The tab stays here until the switch is next turned.
        _shown = position;
        foreach (var mode in Modes) mode.IsShown = mode.Position == position;
        ShowProfile();
    }

    public string NewName
    {
        get => _newName;
        set
        {
            if (!Set(ref _newName, value)) return;
            Notify(nameof(CanCreate));
            Notify(nameof(NewNameProblem));
        }
    }

    public string NewNameProblem => _newName == "" ? "" : ProfileStore.FindNameProblem(_newName) ?? (_store.Exists(_newName) ? "There's already a profile with that name." : "");
    public bool CanCreate => _newName != "" && NewNameProblem == "";

    /// <summary>A key went down while capturing.</summary>
    /// <param name="key">Null for a key that can't be mapped.</param>
    public void CaptureDown(OutputKey? key)
    {
        if (!IsCapturing) return;
        if (key is null) { Status = "That key can't be mapped. Try another one."; return; }
        if (_captured.Contains(key)) return; // It repeats while held.
        _captured.Add(key);
        Notify(nameof(CaptureHelp));
    }

    /// <summary>A key went up, so everything held until now is the mapping.</summary>
    public void CaptureUp(OutputKey? key)
    {
        if (!IsCapturing || key is null || !_captured.Contains(key)) return;
        var keys = _captured.Select(k => k.Name).ToList();
        IsCapturing = false;
        SetKeys(keys);
    }

    public void Select(X56Unit unit, string control) => Selected = Rows.FirstOrDefault(r => r.Unit == unit && r.Control == control) ?? Selected;

    /// <summary>Picks the control that was just used on the X56.</summary>
    public void UpdateLive(Func<X56Unit, ControllerState?> latest)
    {
        Notify(nameof(StateText)); // A key may have failed.
        Notify(nameof(ModeText));
        Notify(nameof(GameText)); // That half may have been plugged in or unplugged.
        if (!IsCapturing && _engine.Mode is { } mode && mode != _followed) ShowMode(mode);
        foreach (var unit in X56Ids.AllUnits)
        {
            if (latest(unit) is not { } state) { _seen.Remove(unit); continue; }
            var now = MappableControls.Pressed(state);
            if (_seen.TryGetValue(unit, out var before) && !IsCapturing && now.Except(before).FirstOrDefault() is { } control)
                Select(unit, control);
            _seen[unit] = now;
        }
    }

    /// <summary>Forgets what was on, so that controls used while the tab was hidden don't count as just used.</summary>
    public void PauseLive()
    {
        _seen.Clear();
        IsCapturing = false;
    }

    private void SetKeys(IReadOnlyList<string> keys)
    {
        if (Selected is { } row) Change(new(row.Unit, row.Control, keys, row.Mapping?.Press ?? PressStyle.Hold));
    }

    private void Change(ControlMapping? mapping)
    {
        if (Selected is not { } row || (mapping is null && !row.IsMapped)) return;
        row.Mapping = mapping;
        var mappings = Rows.Select(r => r.Mapping).OfType<ControlMapping>().ToList();
        NotifySelected();
        // The first mapping makes a profile to keep it in.
        var isNew = SelectedProfile is null;
        var name = SelectedProfile ?? Enumerable.Range(1, int.MaxValue).Select(n => n == 1 ? "Default" : $"Default {n}").First(n => !_store.Exists(n) && !_profiles.ContainsKey(n));
        var what = mapping is null ? $"{row.Label} doesn't press anything now." : $"{row.Label} presses {row.KeysText}.";
        Save(new(name, mappings), !isNew, what);
        if (isNew)
        {
            ProfileNames.Add(name);
            foreach (var mode in Modes) mode.Profile ??= name;
            ShowProfile();
            Status = SaveModes(Status);
        }
        UpdateEngine();
    }

    private void Create()
    {
        var name = NewName.Trim();
        if (!CanCreate || !Save(new(name, []), false, $"Created {name} for {_shown}.")) return;
        var status = Status;
        ProfileNames.Add(name);
        SelectedProfile = name;
        NewName = "";
        Status = status;
    }

    private bool Save(MappingProfile profile, bool replace, string success)
    {
        _profiles[profile.Name] = profile;
        try
        {
            _store.Save(profile, replace);
            Status = $"{success} Saved in {profile.Name}.";
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"{success} It couldn't be saved, so it will be lost when OpenX56 closes. {e.Message}";
            return false;
        }
    }

    private void ShowProfile()
    {
        var mappings = SelectedProfile is { } name ? _profiles[name].Mappings.ToDictionary(m => (m.Unit, m.Control)) : [];
        foreach (var row in Rows) row.Mapping = mappings.GetValueOrDefault((row.Unit, row.Control));
        Notify(nameof(SelectedProfile));
        Notify(nameof(SharedText));
        NotifySelected();
    }

    private void UpdateEngine()
    {
        var profiles = Modes.Where(m => m.Profile is not null).ToDictionary(m => m.Position, m => _profiles[m.Profile!]);
        _engine.SetMappings(profiles);
        _driver?.SetMappings(profiles);
    }

    /// <returns>The status to show, with a problem added if there was one.</returns>
    private string SaveModes(string status)
    {
        try
        {
            _modeStore.Save(Modes.Where(m => m.Profile is not null).ToDictionary(m => m.Position, m => m.Profile!));
            return status;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"{status} The Mode switch's profiles couldn't be saved. {e.Message}";
        }
    }

    private void Load()
    {
        try
        {
            var (profiles, unusable) = _store.Load();
            _profiles = profiles.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var name in _profiles.Keys.Order(StringComparer.CurrentCultureIgnoreCase)) ProfileNames.Add(name);
            var problems = new List<string>();
            if (unusable.Count > 0) problems.Add($"These files in the Profiles folder couldn't be used: {string.Join(", ", unusable)}.");
            var (saved, problem) = _modeStore.Load();
            if (problem is not null) problems.Add(problem);
            foreach (var mode in Modes)
            {
                // Until positions have been given profiles, they all use the one changed last.
                var name = saved is null ? profiles.FirstOrDefault()?.Name : saved.GetValueOrDefault(mode.Position);
                mode.Profile = name is not null && _profiles.TryGetValue(name, out var profile) ? profile.Name : null;
                if (name is not null && mode.Profile is null) problems.Add($"{mode.Position}'s profile, {name}, wasn't found.");
            }
            Status = string.Join(" ", problems);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Status = $"The profiles couldn't be read. {e.Message}"; }
        ShowMode(ModePosition.M1);
        _followed = null; // Go to where the switch is, once that's known.
        UpdateEngine();
    }

    private void NotifyState()
    {
        foreach (var name in new[] { nameof(IsOn), nameof(TabName), nameof(StateText) }) Notify(name);
    }

    private void NotifySelected()
    {
        foreach (var name in new[] { nameof(HasSelection), nameof(HasNoSelection), nameof(KeysText), nameof(ChosenKey), nameof(IsTap) }) Notify(name);
    }
}
