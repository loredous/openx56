using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using OpenX56.Core;
using OpenX56.Core.Configuration;
using OpenX56.Core.Input;

namespace OpenX56.App.ViewModels;

/// <summary>A setting that can be dragged or typed, in percent. The X56 stores tenths of a percent.</summary>
public sealed class PercentSetting(string label, string help, int minimum, int maximum, Action changed) : Observable
{
    private readonly int _minimum = minimum, _maximum = maximum;
    private int _value;
    private string _text = "";

    public string Label { get; } = label;
    public string Help { get; } = help;
    public string InputName => $"{Label}, percent";
    public double Minimum => _minimum / 10.0;
    public double Maximum => _maximum / 10.0;
    public bool IsValid { get; private set; } = true;
    public string Problem => IsValid ? "" : $"{Label}: enter a percentage from {Format(_minimum)} to {Format(_maximum)}, with at most one decimal place.";

    /// <summary>The last valid value, in tenths of a percent.</summary>
    public int Value
    {
        get => _value;
        set => Update(value, Format(value), true);
    }

    /// <summary>For the slider, which moves in whole percents.</summary>
    public double Percent
    {
        get => _value / 10.0;
        set
        {
            var rounded = Math.Clamp((int)Math.Round(value) * 10, _minimum, _maximum);
            if (Math.Abs(value - Percent) > 1e-6 && rounded != _value) Value = rounded;
        }
    }

    public string Text
    {
        get => _text;
        set
        {
            var parsed = Parse(value);
            var valid = parsed >= _minimum && parsed <= _maximum;
            Update(valid ? parsed!.Value : _value, value, valid);
        }
    }

    internal static string Format(int value) => (value / 10m).ToString("0.#", CultureInfo.CurrentCulture);

    private void Update(int value, string text, bool isValid)
    {
        if (value == _value && text == _text && isValid == IsValid) return;
        (_value, _text, IsValid) = (value, text, isValid);
        Notify(""); // An empty name refreshes every property.
        changed();
    }

    private static int? Parse(string text)
    {
        const NumberStyles style = NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
        if (!decimal.TryParse(text.Trim().TrimEnd('%'), style, CultureInfo.CurrentCulture, out var percent)) return null;
        return percent is >= 0 and <= 100 && percent * 10 % 1 == 0 ? (int)(percent * 10) : null;
    }
}

/// <summary>One axis's settings: what's stored, what's being edited, and how the edited curve looks.</summary>
public sealed class AxisPageViewModel : SettingsPage
{
    private const int GraphSteps = 512;
    private readonly PresetLibrary _library;
    private readonly ObservableCollection<PresetChoice> _choices = [];
    private readonly int _index;
    private AxisConfiguration? _stored;
    private bool _isOneWay, _isLoading, _hasLoaded;
    private PresetChoice? _selectedPreset;
    private string _message = "", _presetName = "";
    private double? _live;

    public AxisPageViewModel(X56Unit unit, AxisField axis, PresetLibrary library, Func<AxisPageViewModel, Task> apply, Func<AxisPageViewModel, Task> read)
        : base(unit, axis.Label)
    {
        (Axis, _library) = (axis, library);
        _index = ReportLayout.For(unit).Axes.ToList().IndexOf(axis);
        Deadband = new("Deadband", "The part of the travel where the reported position stays the same.", 0, ResponseTable.MaximumDeadband, OnEdited);
        XSaturation = new("Input saturation (X)", "How far the control moves before it reports its highest position.",
            ResponseTable.MinimumTravel, 1000, OnEdited);
        YSaturation = new("Output saturation (Y)", "The furthest position it can report.", ResponseTable.MinimumYSaturation, 1000, OnEdited);
        Curvature = new("Curvature", "50 is a straight line. More is gentler at first, and less is quicker.", 0, 1000, OnEdited);
        Settings = [Deadband, XSaturation, YSaturation, Curvature];
        ApplyCommand = new(_ => apply(this));
        ReadCommand = new(_ => read(this));
        UndoCommand = new(_ => { if (_stored is { } stored) LoadDraft(AxisPreset.From("", stored)); return Task.CompletedTask; });
        SaveCommand = new(_ => { SavePreset(); return Task.CompletedTask; });
        Presets = new ListCollectionView(_choices);
        Presets.GroupDescriptions!.Add(new PropertyGroupDescription(nameof(PresetChoice.Group)));
        ListPresets();
        library.Changed += ListPresets;
    }

    public AxisField Axis { get; }
    /// <summary>Something to know before changing this axis.</summary>
    public string Note => Unit == X56Unit.Throttle && Axis.Name is ("X" or "Y")
        ? "While the levers are locked together, both use the left lever's settings." : "";
    public bool HasNote => Note != "";

    public PercentSetting Deadband { get; }
    public PercentSetting XSaturation { get; }
    public PercentSetting YSaturation { get; }
    public PercentSetting Curvature { get; }
    /// <summary>Always the same list. A new one would make the window rebuild its sliders in the middle of a drag.</summary>
    public IReadOnlyList<PercentSetting> Settings { get; }

    // Radio buttons also report being switched off, which the other one already covers.
    public bool IsCentered { get => !_isOneWay; set { if (value) SetOneWay(false); } }
    public bool IsOneWay { get => _isOneWay; set { if (value) SetOneWay(true); } }

    public AsyncCommand ApplyCommand { get; }
    public AsyncCommand ReadCommand { get; }
    public AsyncCommand UndoCommand { get; }
    public AsyncCommand SaveCommand { get; }

    /// <summary>What the X56 last told us, or null when that isn't known.</summary>
    public AxisConfiguration? Stored => _stored;
    public bool IsKnown => _stored is not null;
    public bool IsUnknown => _stored is null;
    /// <summary>Why the settings aren't known.</summary>
    public string Message { get => _message; private set => Set(ref _message, value); }
    /// <summary>Set after trying to read, so a failure isn't retried until the axis is chosen again.</summary>
    internal bool WasTried { get; set; }

    /// <summary>What's on screen, or null while it can't be used.</summary>
    public AxisConfiguration? Draft => _stored is { } stored && Settings.All(s => s.IsValid) ? Shape("").WithCenter(stored.HallZero) : null;
    public string Problem => _stored is null ? "" : Settings.FirstOrDefault(s => !s.IsValid)?.Problem ?? AxisChange.FindProblem(Axis, Draft!) ?? "";
    public bool HasProblem => Problem != "";
    public bool CanApply => _stored is not null && !HasProblem;
    public override bool IsEdited => _stored is not null && Draft != _stored;
    public string ApplyName => $"Apply to {Label}";
    public string CenterText => _stored is { HallZero: not 0 and var center } ? $"Stored center: {center}. It's part of the calibration, so it stays as it is." : "";
    public bool HasCenter => CenterText != "";

    /// <summary>Reported positions from 0 to 1, evenly spaced along the travel. An invalid edit leaves the last curve in place.</summary>
    public IReadOnlyList<double> Curve { get; private set; } = [];
    /// <summary>The curve for the stored settings, or empty when it's the same.</summary>
    public IReadOnlyList<double> StoredCurve { get; private set; } = [];
    public string GraphDescription => $"Graph of the reported position for {Label}: {(IsOneWay ? "one-way" : "centered")}, deadband {Deadband.Text}%, "
        + $"input saturation {XSaturation.Text}%, output saturation {YSaturation.Text}%, curvature {Curvature.Text}%";

    /// <summary>The position the X56 is reporting now, from 0 to 1. This is never adjusted to match the curve.</summary>
    public double? Live { get => _live; private set { if (Set(ref _live, value)) Notify(nameof(LiveText)); } }
    public string LiveText => _live is { } live ? $"Reporting {live * 100:0.0}%" : "Move the control to see its position.";

    public ListCollectionView Presets { get; }

    /// <summary>Choosing a preset fills in the settings. Afterwards this follows the settings, and it's null when none matches.</summary>
    public PresetChoice? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (value is null || value == _selectedPreset) return;
            LoadDraft(value.Preset);
            _selectedPreset = value;
            Notify(nameof(SelectedPreset));
            Notify(nameof(IsCustom));
        }
    }

    public bool IsCustom => _selectedPreset is null;

    public string PresetName
    {
        get => _presetName;
        set { if (Set(ref _presetName, value)) NotifyPreset(); }
    }

    public string PresetProblem => _presetName == "" ? "" : PresetStore.FindNameProblem(_presetName) ?? "";
    public bool HasPresetProblem => PresetProblem != "";
    public bool CanSavePreset => CanApply && PresetStore.FindNameProblem(_presetName) is null;
    /// <summary>Says "Replace" when a preset already has this name, so replacing one is always a choice.</summary>
    public string SaveLabel => PresetStore.FindNameProblem(_presetName) is null && _library.Exists(_presetName) ? "Replace" : "Save";

    internal override void UpdateLive(ControllerState? state) => Live = state?.AxisFraction(_index);

    internal void SetStored(AxisConfiguration? value, string message)
    {
        // Reading again keeps edits that haven't been applied.
        var keep = _hasLoaded && (_stored is null || IsEdited);
        _stored = value;
        Message = message;
        if (value is not null)
        {
            if (!keep) LoadDraft(AxisPreset.From("", value));
            _hasLoaded = true;
        }
        Refresh();
    }

    private AxisPreset Shape(string name) => new(
        name, _isOneWay ? CurveProfile.J : CurveProfile.S, Deadband.Value, XSaturation.Value, YSaturation.Value, Curvature.Value);

    private void SetOneWay(bool value)
    {
        if (_isOneWay == value) return;
        _isOneWay = value;
        OnEdited();
    }

    private void LoadDraft(AxisPreset preset)
    {
        _isLoading = true;
        _isOneWay = preset.Profile == CurveProfile.J;
        (Deadband.Value, XSaturation.Value, YSaturation.Value, Curvature.Value) =
            (preset.Deadband, preset.XSaturation, preset.YSaturation, preset.Curvature);
        _isLoading = false;
        OnEdited();
    }

    private void OnEdited()
    {
        if (_isLoading) return;
        _selectedPreset = FindMatch();
        Refresh();
    }

    private void Refresh()
    {
        if (Draft is { } draft && !HasProblem) Curve = Plot(draft);
        StoredCurve = IsEdited && AxisChange.FindProblem(Axis, _stored!) is null ? Plot(_stored!) : [];
        Notify("");
    }

    private IReadOnlyList<double> Plot(AxisConfiguration settings) =>
        [.. Enumerable.Range(0, GraphSteps + 1).Select(i => ResponseTable.Position(Axis, settings, (double)i / GraphSteps * Axis.Maximum) / Axis.Maximum)];

    private PresetChoice? FindMatch() => Draft is null ? null : _choices.FirstOrDefault(c => c.Preset.WithCenter(0) == Draft with { HallZero = 0 });

    private void ListPresets()
    {
        _choices.Clear();
        foreach (var preset in AxisPreset.BuiltInFor(Unit, Axis)) _choices.Add(new(preset));
        foreach (var preset in _library.Presets) _choices.Add(new(preset));
        _selectedPreset = FindMatch();
        Notify(nameof(SelectedPreset));
        Notify(nameof(IsCustom));
        NotifyPreset();
    }

    private void SavePreset()
    {
        if (!CanSavePreset) return;
        // The label was on screen when Save was chosen, so it decides whether replacing is allowed.
        var preset = Shape(_presetName.Trim());
        if (!_library.TrySave(preset, SaveLabel == "Replace")) return;
        SelectedPreset = _choices.First(c => c.Preset == preset);
        PresetName = "";
    }

    private void NotifyPreset()
    {
        foreach (var name in new[] { nameof(PresetProblem), nameof(HasPresetProblem), nameof(CanSavePreset), nameof(SaveLabel) }) Notify(name);
    }
}

public sealed record PresetChoice(AxisPreset Preset)
{
    public string Name => Preset.Name;
    public string Group => Preset.IsBuiltIn ? "Built in" : "Your presets";
    public override string ToString() => Name; // What screen readers and type-to-select use.
}

/// <summary>The user's presets, shared by every axis's page.</summary>
public sealed class PresetLibrary(PresetStore store, Action<string> report)
{
    public event Action? Changed;
    public IReadOnlyList<AxisPreset> Presets { get; private set; } = [];

    public bool Exists(string name) => store.Exists(name);

    /// <returns>A message when something needs attention, or null.</returns>
    public string? Load()
    {
        try
        {
            (Presets, var unusable) = store.Load();
            Changed?.Invoke();
            return unusable.Count == 0 ? null : $"These preset files couldn't be used: {string.Join(", ", unusable)}.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"Couldn't load your presets. {e.Message}"; }
    }

    public bool TrySave(AxisPreset preset, bool replace)
    {
        try { store.Save(preset, replace); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            report($"Couldn't save the preset. {e.Message}");
            return false;
        }
        report($"Saved the preset \"{preset.Name}\" in {store.Folder}. {Load()}".TrimEnd());
        return true;
    }
}
