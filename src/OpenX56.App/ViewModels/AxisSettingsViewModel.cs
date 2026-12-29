using System.Windows.Data;
using OpenX56.Core;
using OpenX56.Core.Configuration;
using OpenX56.Core.Input;

namespace OpenX56.App.ViewModels;

/// <summary>Lists the axes, and reads and changes the settings of one at a time.</summary>
public sealed class AxisSettingsViewModel : Observable
{
    private readonly Func<X56Unit, AxisField, Task<AxisReading>> _read;
    private readonly Func<X56Unit, AxisField, AxisConfiguration, Task<ChangeResult>> _change;
    private SettingsPage? _selected;
    private string _status;
    private bool _isBusy;
    private AxisPageViewModel? _applying;

    public AxisSettingsViewModel(
        Func<X56Unit, AxisField, Task<AxisReading>> read, Func<X56Unit, AxisField, AxisConfiguration, Task<ChangeResult>> change, PresetStore presets)
    {
        (_read, _change) = (read, change);
        var library = new PresetLibrary(presets, message => Status = message);
        Pages = [.. X56Ids.AllUnits.SelectMany(unit => ReportLayout.For(unit).Axes.Where(AxisMessages.IsDocumented)
            .Select(axis => new AxisPageViewModel(unit, axis, library, page => RunAloneAsync(() => ApplyAsync(page)), page => RunAloneAsync(() => ReadAsync(page)))))];
        PageList = new ListCollectionView(X56Ids.AllUnits
            .SelectMany(unit => Pages.Where(p => p.Unit == unit).Append<SettingsPage>(new MiniStickPage(unit))).ToList());
        PageList.GroupDescriptions!.Add(new PropertyGroupDescription(nameof(AxisPageViewModel.Group)));
        PageList.MoveCurrentToPosition(-1); // Nothing is read until an axis is chosen.
        _status = library.Load() ?? "";
    }

    public IReadOnlyList<AxisPageViewModel> Pages { get; }
    public ListCollectionView PageList { get; }
    public string Status { get => _status; private set => Set(ref _status, value); }

    /// <summary>What's chosen in the list. Choosing an axis reads its settings if they aren't known yet.</summary>
    public SettingsPage? SelectedPage
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            ShownAxis = Selected ?? ShownAxis;
            foreach (var name in new[] { nameof(Selected), nameof(ShownAxis), nameof(SelectedMiniStick), nameof(HasSelection), nameof(HasMiniStick), nameof(HasNoSelection) }) Notify(name);
            if (Selected is not { } page) return;
            page.WasTried = false;
            Reading = ReadSelectedAsync();
        }
    }

    /// <summary>The chosen axis, or null when nothing or a mini-stick is chosen.</summary>
    public AxisPageViewModel? Selected { get => _selected as AxisPageViewModel; set => SelectedPage = value; }
    /// <summary>The axis whose page is drawn. It stays the same while a mini-stick is chosen, because a page that loses its axis doesn't always redraw its text.</summary>
    public AxisPageViewModel? ShownAxis { get; private set; }
    public MiniStickPage? SelectedMiniStick => _selected as MiniStickPage;
    public bool HasSelection => Selected is not null;
    public bool HasMiniStick => SelectedMiniStick is not null;
    public bool HasNoSelection => _selected is null;

    /// <summary>Says which axes have edits that haven't been applied, or null when none do.</summary>
    public string? PendingEdits
    {
        get
        {
            var names = Pages.Where(p => p.IsEdited && p != _applying).Select(p => p.Label).ToList();
            return names.Count == 0 ? null : $"You haven't applied your changes to {string.Join(", ", names)}.";
        }
    }

    /// <summary>Finishes when the chosen axis has been read.</summary>
    public Task Reading { get; private set; } = Task.CompletedTask;

    /// <summary>False while reading or changing, because only one can happen at a time.</summary>
    public bool IsIdle => !_isBusy;

    /// <summary>True while a change is being sent. Stopping then could leave an axis with only part of its table.</summary>
    public bool IsChanging { get; private set; }

    public void ExplainWhyOpen() => Status = "Still changing an axis. You can close the window when it has finished.";

    /// <summary>Shows what the chosen control is reporting now.</summary>
    public void UpdateLive(Func<X56Unit, ControllerState?> latest)
    {
        if (_selected is { } page) page.UpdateLive(latest(page.Unit));
    }

    private async Task RunAloneAsync(Func<Task> action)
    {
        if (_isBusy) return;
        SetBusy(true);
        try { await action(); }
        finally { SetBusy(false); }
        // Another axis may have been chosen in the meantime.
        await ReadSelectedAsync();

        void SetBusy(bool value)
        {
            _isBusy = value;
            Notify(nameof(IsIdle));
        }
    }

    private Task ReadSelectedAsync() =>
        !_isBusy && Selected is { IsUnknown: true, WasTried: false } page ? RunAloneAsync(() => ReadAsync(page)) : Task.CompletedTask;

    private async Task ReadAsync(AxisPageViewModel page)
    {
        page.WasTried = true;
        // Clear the old settings so they can't be mistaken for fresh ones.
        page.SetStored(null, "Reading the settings…");
        Status = $"Reading {page.Label}…";
        AxisReading reading;
        try { reading = await _read(page.Unit, page.Axis); }
        catch (Exception e) { reading = new(null, e.Message); }
        page.SetStored(reading.Settings, reading.Settings is null ? $"Couldn't read the settings. {reading.Problem}" : "");
        Status = reading.Settings is null ? $"{page.Label} wasn't read." : $"Read {page.Label} at {DateTime.Now:t}.";
    }

    private async Task ApplyAsync(AxisPageViewModel page)
    {
        // The Enter key gets here even when the button is disabled.
        if (!page.CanApply || page.Draft is not { } wanted) return;
        Status = $"Changing {page.Label}… This can take several seconds. Don't unplug the X56.";
        IsChanging = true;
        _applying = page;
        try
        {
            var result = await _change(page.Unit, page.Axis, wanted);
            // When nothing was sent, what we knew is still true.
            if (result.Outcome != ChangeOutcome.NotSent)
            {
                page.WasTried = true;
                page.SetStored(result.After, "The settings couldn't be read back. Choose Read again.");
            }
            Status = result.Outcome switch
            {
                ChangeOutcome.Confirmed => $"Applied to {page.Label}. To check it, move the control and compare what it reports with the graph.",
                ChangeOutcome.NotSent => $"{page.Label} wasn't changed. {result.Message}",
                _ => $"{page.Label}: {result.Message}",
            };
        }
        catch (Exception e)
        {
            page.WasTried = true;
            page.SetStored(null, "The settings aren't known now. Choose Read again."); // We can't tell what it has.
            Status = $"{page.Label}: something went wrong, so it may not have been changed properly. {e.Message}";
        }
        finally { (IsChanging, _applying) = (false, null); }
    }
}
