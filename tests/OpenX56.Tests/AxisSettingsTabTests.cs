using System.IO;
using OpenX56.App.ViewModels;
using OpenX56.Core;
using OpenX56.Core.Configuration;
using OpenX56.Core.Input;

namespace OpenX56.Tests;

public sealed class AxisSettingsTabTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"openx56-tab-{Guid.NewGuid():N}");
    private readonly List<(X56Unit Unit, string Axis)> _read = [];
    private readonly List<(X56Unit Unit, string Axis, AxisConfiguration Wanted)> _sent = [];
    private Func<X56Unit, AxisField, Task<AxisReading>> _readReply = (unit, axis) => Task.FromResult(new AxisReading(Original(unit, axis), null));
    private Func<AxisConfiguration, Task<ChangeResult>> _sendReply =
        wanted => Task.FromResult(new ChangeResult(ChangeOutcome.Confirmed, "Done.", null, wanted));
    private readonly AxisSettingsViewModel _view;

    public AxisSettingsTabTests() => _view = Create();

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    private AxisSettingsViewModel Create() => new(
        (unit, axis) => { _read.Add((unit, axis.Name)); return _readReply(unit, axis); },
        (unit, axis, wanted) => { _sent.Add((unit, axis.Name, wanted)); return _sendReply(wanted); }, new(_folder));

    /// <summary>The original settings of a real X56.</summary>
    internal static AxisConfiguration Original(X56Unit unit, AxisField axis) => (unit, axis.Name) switch
    {
        (X56Unit.Stick, "X") => new(1000, 1000, 0, 586, 0, 31762),
        (X56Unit.Stick, "Y") => new(1000, 1000, 0, 586, 0, 31434),
        (X56Unit.Stick, _) => new(1000, 1000, 0, 800, 0, 0),
        (_, "X" or "Y" or "Z") => new(1000, 1000, 0, 500, 1, 0),
        _ => new(1000, 1000, 0, 500, 0, 0),
    };

    private async Task<AxisPageViewModel> OpenAsync(X56Unit unit, string axis, AxisSettingsViewModel? view = null)
    {
        view ??= _view;
        view.Selected = view.Pages.Single(p => p.Unit == unit && p.Axis.Name == axis);
        await view.Reading;
        return view.Selected;
    }

    private static ControllerState Throttle(int left) => new(ReportLayout.Throttle, [left, 0, 0, 0, 0, 0, 0, 0], HatDirection.Centered, 0);

    [Fact]
    public async Task Choosing_an_axis_reads_only_that_axis_and_only_once()
    {
        Assert.Equal(9, _view.Pages.Count);
        Assert.Empty(_read);
        var page = await OpenAsync(X56Unit.Stick, "X");
        await OpenAsync(X56Unit.Throttle, "X");
        await OpenAsync(X56Unit.Stick, "X");
        Assert.Equal([(X56Unit.Stick, "X"), (X56Unit.Throttle, "X")], _read);
        Assert.Equal((586, 1000, true, false, true), (page.Curvature.Value, page.XSaturation.Value, page.IsCentered, page.IsEdited, page.CanApply));
        Assert.Contains("31762", page.CenterText);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task A_failed_read_is_explained_and_can_be_tried_again()
    {
        _readReply = (_, _) => Task.FromResult(new AxisReading(null, "No reply arrived."));
        var page = await OpenAsync(X56Unit.Stick, "Y");
        Assert.Equal((true, false), (page.IsUnknown, page.CanApply));
        Assert.Contains("No reply arrived.", page.Message);
        Assert.Single(_read); // It isn't repeated by itself.
        await page.ApplyCommand.RunAsync(null);
        Assert.Empty(_sent);

        _readReply = (unit, axis) => Task.FromResult(new AxisReading(Original(unit, axis), null));
        await page.ReadCommand.RunAsync(null);
        Assert.True(page.IsKnown);
    }

    [Fact]
    public async Task An_axis_chosen_during_a_read_is_read_next()
    {
        var first = new TaskCompletionSource<AxisReading>();
        _readReply = (_, _) => first.Task;
        _view.Selected = _view.Pages[0];
        var reading = _view.Reading;
        _view.Selected = _view.Pages[1];
        _view.Selected = _view.Pages[2];
        Assert.Single(_read);
        _readReply = (unit, axis) => Task.FromResult(new AxisReading(Original(unit, axis), null));
        first.SetResult(new(Original(X56Unit.Stick, _view.Pages[0].Axis), null));
        await reading;
        Assert.Equal(["X", "Rz"], _read.Select(r => r.Axis)); // The one passed over is never read.
        Assert.True(_view.Selected.IsKnown);
    }

    [Fact]
    public async Task Editing_changes_the_graph_and_sends_nothing_until_applied()
    {
        var page = await OpenAsync(X56Unit.Throttle, "X");
        var settings = page.Settings;
        Assert.Equal(0.5, page.Curve[256], 6);
        Assert.Empty(page.StoredCurve);

        page.Deadband.Text = "20";
        page.XSaturation.Percent = 80;
        page.YSaturation.Text = "90";
        Assert.Same(settings, page.Settings);
        Assert.Equal(0, page.Curve[100]);
        Assert.Equal(0.45, page.Curve[256], 6); // Halfway between 20% and 80%, times 90%.
        Assert.Equal(0.9, page.Curve[^1], 6);
        Assert.Equal(0.5, page.StoredCurve[256], 6);
        Assert.Equal((true, "Left throttle, not applied"), (page.IsEdited, page.ListName));
        Assert.Empty(_sent);

        await page.ApplyCommand.RunAsync(null);
        Assert.Equal([(X56Unit.Throttle, "X", new AxisConfiguration(800, 900, 200, 500, 1, 0))], _sent);
        Assert.False(page.IsEdited);
        Assert.StartsWith("Applied to Left throttle.", _view.Status);
    }

    [Fact]
    public async Task Profile_changes_the_shape_and_the_stored_center_is_kept()
    {
        var page = await OpenAsync(X56Unit.Stick, "X");
        page.IsOneWay = true;
        Assert.False(page.IsCentered);
        page.IsCentered = false; // What the other radio button reports when it's switched off.
        Assert.True(page.IsOneWay);
        await page.ApplyCommand.RunAsync(null);
        Assert.Equal(new(1000, 1000, 0, 586, 1, 31762), _sent.Single().Wanted);
    }

    [Fact]
    public async Task Mini_sticks_are_listed_and_shown_live_but_never_read_or_changed()
    {
        var entries = _view.PageList.Cast<SettingsPage>().ToList();
        Assert.Equal((11, 2), (entries.Count, entries.OfType<MiniStickPage>().Count()));
        var page = entries.OfType<MiniStickPage>().Single(p => p.Unit == X56Unit.Throttle);
        _view.SelectedPage = page;
        await _view.Reading;
        Assert.Null(_view.ShownAxis);
        Assert.Equal((false, true, false), (_view.HasSelection, _view.HasMiniStick, _view.HasNoSelection));
        _view.UpdateLive(_ => new(ReportLayout.Throttle, [0, 0, 0, 0, 0, 0, 51, 255], HatDirection.Centered, 0));
        Assert.Equal(("20%", "100%"), (page.Picture.Across.Text, page.Picture.Along.Text));
        Assert.Empty(_read);
        Assert.Empty(_sent);

        var opened = 0;
        await new MiniStickPage(X56Unit.Stick, () => opened++).OpenCommand.RunAsync(null);
        Assert.Equal(1, opened);
    }

    [Fact]
    public async Task Pending_edits_are_listed_until_applied_or_undone()
    {
        Assert.Null(_view.PendingEdits);
        var lever = await OpenAsync(X56Unit.Throttle, "X");
        lever.Deadband.Text = "20";
        var stick = await OpenAsync(X56Unit.Stick, "X");
        stick.Deadband.Text = "abc"; // Even an edit that can't be applied would be lost.
        Assert.Equal("You haven't applied your changes to Stick X, Left throttle.", _view.PendingEdits);
        await stick.UndoCommand.RunAsync(null);

        var pending = new TaskCompletionSource<ChangeResult>();
        _sendReply = _ => pending.Task;
        var running = lever.ApplyCommand.RunAsync(null);
        Assert.Null(_view.PendingEdits); // It's being applied now.
        pending.SetResult(new(ChangeOutcome.NotSent, "Close the HUD."));
        await running;
        Assert.Contains("Left throttle", _view.PendingEdits);
    }

    [Fact]
    public async Task Undo_goes_back_to_what_is_stored()
    {
        var page = await OpenAsync(X56Unit.Stick, "Rz");
        (page.Deadband.Text, page.IsOneWay) = ("abc", true);
        Assert.True(page.IsEdited);
        await page.UndoCommand.RunAsync(null);
        Assert.Equal((false, true, "0"), (page.IsEdited, page.IsCentered, page.Deadband.Text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("91")]
    [InlineData("1e1")]
    public async Task Invalid_values_are_explained_and_never_sent(string text)
    {
        var page = await OpenAsync(X56Unit.Stick, "X");
        page.Deadband.Text = text;
        Assert.Equal((false, true, text), (page.CanApply, page.HasProblem, page.Deadband.Text));
        Assert.StartsWith("Deadband: enter a percentage from 0 to 90", page.Problem);
        await page.ApplyCommand.RunAsync(null);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task Settings_that_do_not_fit_together_are_explained()
    {
        var page = await OpenAsync(X56Unit.Stick, "X");
        page.Deadband.Percent = 50;
        page.XSaturation.Percent = 40;
        Assert.Contains("more than the deadband", page.Problem);
        Assert.False(page.CanApply);
    }

    [Fact]
    public void Typed_values_keep_their_tenths_and_the_slider_uses_whole_percents()
    {
        var setting = new PercentSetting("Test", "", 0, 900, () => { });
        foreach (var (text, expected) in new[] { (0.1m.ToString(), 1), (12.5m + "%", 125), (" 90 % ", 900), ("0", 0) })
        {
            setting.Text = text;
            Assert.Equal((true, expected, text), (setting.IsValid, setting.Value, setting.Text));
        }
        setting.Text = 12.5m.ToString();
        setting.Percent = 12.5; // The slider repeating what it was given mustn't round it.
        Assert.Equal(125, setting.Value);
        setting.Percent = 33.4;
        Assert.Equal((330, "33"), (setting.Value, setting.Text));
        setting.Text = 1.25m.ToString();
        Assert.False(setting.IsValid);
    }

    [Fact]
    public async Task Live_value_is_exactly_what_the_control_reports()
    {
        var page = await OpenAsync(X56Unit.Throttle, "X");
        _view.UpdateLive(_ => null);
        Assert.Null(page.Live);
        Assert.Contains("Move the control", page.LiveText);

        _view.UpdateLive(unit => unit == X56Unit.Throttle ? Throttle(512) : null);
        Assert.Equal(512 / 1023.0, page.Live);
        // Editing the curve doesn't move it, because the X56 is still using the old one.
        (page.Deadband.Text, page.YSaturation.Text) = ("80", "50");
        Assert.Equal(512 / 1023.0, page.Live);
        _view.UpdateLive(_ => Throttle(1023));
        Assert.Equal(1, page.Live);
    }

    [Fact]
    public async Task Presets_fill_in_the_settings_without_sending_them()
    {
        var page = await OpenAsync(X56Unit.Stick, "X");
        Assert.Equal("Standard for this axis", page.SelectedPreset?.Name); // It matches what's stored.
        page.SelectedPreset = page.Presets.Cast<PresetChoice>().Single(p => p.Name == "One-way, gentle");
        Assert.Equal((true, 750, true), (page.IsOneWay, page.Curvature.Value, page.IsEdited));
        Assert.Empty(_sent);
        page.SelectedPreset = null; // What the list reports while it's being refilled.
        Assert.NotNull(page.SelectedPreset);

        page.Deadband.Percent = 10;
        Assert.True(page.IsCustom); // It no longer matches.
        page.Deadband.Percent = 0;
        Assert.Equal("One-way, gentle", page.SelectedPreset?.Name);
    }

    [Fact]
    public async Task Saved_presets_work_on_other_axes_and_after_restarting()
    {
        var page = await OpenAsync(X56Unit.Throttle, "X");
        page.Deadband.Text = "15";
        Assert.False(page.CanSavePreset);
        page.PresetName = "Idle/detent";
        Assert.Equal((false, true), (page.CanSavePreset, page.HasPresetProblem));
        page.PresetName = "Idle detent";
        Assert.Equal((true, "Save"), (page.CanSavePreset, page.SaveLabel));
        await page.SaveCommand.RunAsync(null);
        Assert.Equal(("Idle detent", ""), (page.SelectedPreset?.Name, page.PresetName));
        Assert.Contains("Saved the preset", _view.Status);

        // Saving over it has to be chosen.
        page.Deadband.Text = "25";
        page.PresetName = "idle detent";
        Assert.Equal("Replace", page.SaveLabel);

        foreach (var view in new[] { _view, Create() })
        {
            var stick = await OpenAsync(X56Unit.Stick, "X", view);
            stick.SelectedPreset = stick.Presets.Cast<PresetChoice>().Single(p => p.Name == "Idle detent");
            Assert.Equal(new(1000, 1000, 150, 500, 1, 31762), stick.Draft); // This axis's own center.
        }
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task Only_one_thing_happens_at_a_time_and_a_change_is_visible_while_it_runs()
    {
        var x = await OpenAsync(X56Unit.Stick, "X");
        var pending = new TaskCompletionSource<ChangeResult>();
        _sendReply = _ => pending.Task;
        var running = x.ApplyCommand.RunAsync(null);
        Assert.Equal((true, false), (_view.IsChanging, _view.IsIdle));
        Assert.Contains("Don't unplug", _view.Status);

        _view.Selected = _view.Pages[1];
        await _view.Pages[1].ReadCommand.RunAsync(null);
        Assert.Single(_read); // Nothing is read during a change.
        pending.SetResult(new(ChangeOutcome.Confirmed, "Done.", null, x.Draft));
        await running;
        Assert.Equal((false, true), (_view.IsChanging, _view.IsIdle));
        Assert.Equal(["X", "Y"], _read.Select(r => r.Axis)); // The axis chosen meanwhile is read afterwards.
        Assert.Single(_sent);
    }

    [Fact]
    public async Task Failures_are_never_shown_as_success()
    {
        var page = await OpenAsync(X56Unit.Stick, "X");
        async Task ApplyAsync(Func<AxisConfiguration, Task<ChangeResult>> reply)
        {
            (_sendReply, page.Deadband.Text) = (reply, "20");
            await page.ApplyCommand.RunAsync(null);
            Assert.DoesNotContain("Applied", _view.Status);
            Assert.True(_view.IsIdle);
        }

        await ApplyAsync(_ => Task.FromResult(new ChangeResult(ChangeOutcome.NotSent, "Close the HUD.")));
        Assert.Equal(("Stick X wasn't changed. Close the HUD.", 0, true), (_view.Status, page.Stored!.Deadband, page.IsEdited));

        await ApplyAsync(wanted => Task.FromResult(new ChangeResult(ChangeOutcome.Incomplete, "Sending failed partway.", null, wanted)));
        Assert.Contains("failed partway", _view.Status);
        Assert.True(page.CanApply); // It can be sent again.

        await ApplyAsync(_ => throw new InvalidOperationException("boom"));
        Assert.Contains("boom", _view.Status);
        Assert.Equal((true, 1), (page.IsUnknown, _read.Count));

        // Reading again finds the old settings but keeps the edit.
        await page.ReadCommand.RunAsync(null);
        Assert.Equal((200, true), (page.Deadband.Value, page.IsEdited));
    }
}
