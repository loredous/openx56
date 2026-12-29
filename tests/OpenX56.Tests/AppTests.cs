using OpenX56.App.ViewModels;
using OpenX56.Core;
using OpenX56.Core.Diagnostics;
using OpenX56.Core.Input;
using OpenX56.Core.Lighting;

namespace OpenX56.Tests;

public class AppTests
{
    private static ControllerState StickWithTrigger()
    {
        var report = Convert.FromHexString("00A5803982FF070000007F80");
        report[7] |= 1;
        return ReportLayout.Stick.Decode(report);
    }

    [Fact]
    public void Shows_live_state_and_clears_it_on_disconnect()
    {
        var view = new HalfViewModel(X56Unit.Stick);
        view.Update(StickWithTrigger(), true, "connected");
        Assert.Equal("Connected", view.Status);
        Assert.Equal("50%", view.Axes[0].Text);
        Assert.Equal(["Trigger"], view.Buttons.Where(b => b.IsOn).Select(b => b.Label));

        view.Update(null, false, "not found");
        Assert.Contains("plugged in", view.Status);
        Assert.Equal("–", view.Axes[0].Text);
        Assert.DoesNotContain(view.Buttons, b => b.IsOn);
    }

    [Fact]
    public void Idle_device_is_explained()
    {
        var view = new HalfViewModel(X56Unit.Throttle);
        view.Update(null, true, "connected");
        Assert.Contains("Move a control", view.Status);
    }

    [Theory]
    [InlineData(X56Unit.Stick)]
    [InlineData(X56Unit.Throttle)]
    public void Every_button_and_axis_is_drawn_once_inside_the_picture(X56Unit unit)
    {
        var view = new HalfViewModel(unit);
        var names = ReportLayout.For(unit).ButtonNames;
        Assert.Equal(Enumerable.Range(1, names.Count).Where(n => names[n - 1] is not null), view.Buttons.Select(b => b.Number)); // Not the stick's 15 to 17.
        Assert.Equal([.. view.Buttons.Concat(view.Pov).Select(b => b.Description).Order()],
            view.Parts.SelectMany(p => p.Buttons).Select(b => b.Description).Order());
        Assert.Equal([.. view.Axes.Select(a => a.Name).Order()], view.Parts.SelectMany(p => p.Axes).Select(a => a.Name).Order());
        Assert.All(view.Parts, p => Assert.True(p is { Left: >= 0, Top: >= 0 and < 620 } && p.Left + p.Width <= 480, p.ToString()));
    }

    [Theory]
    [InlineData(HatDirection.Centered, "")]
    [InlineData(HatDirection.Up, "POV up")]
    [InlineData(HatDirection.DownRight, "POV right,POV down")]
    [InlineData(HatDirection.UpLeft, "POV up,POV left")]
    public void Pov_lights_the_sections_it_points_at(HatDirection hat, string expected)
    {
        var view = new HalfViewModel(X56Unit.Stick);
        view.Update(new(ReportLayout.Stick, [0, 0, 0, 0, 0], hat, 0), true, "connected");
        Assert.Equal(expected, string.Join(",", view.Pov.Where(p => p.IsOn).Select(p => p.Label)));
        view.Update(null, false, "not found");
        Assert.DoesNotContain(view.Pov, p => p.IsOn);
    }

    [Fact]
    public void Hats_light_one_section_for_each_of_eight_directions()
    {
        static string Lit(HatPart hat) => string.Join(",", hat.Sections.Where(s => s.IsOn).Select(s => s.Angle));
        var view = new HalfViewModel(X56Unit.Stick);
        var pov = view.Parts.OfType<HatPart>().Single(h => h.Caption == "POV");
        for (var hat = HatDirection.Centered; hat <= HatDirection.UpLeft; hat++)
        {
            view.Update(new(ReportLayout.Stick, [0, 0, 0, 0, 0], hat, 0), true, "connected");
            Assert.Equal(hat == HatDirection.Centered ? "" : $"{((int)hat - 1) * 45}", Lit(pov));
        }

        // The other hats send four buttons each.
        foreach (var unit in new[] { X56Unit.Stick, X56Unit.Throttle })
        {
            var half = new HalfViewModel(unit);
            var layout = ReportLayout.For(unit);
            foreach (var hat in half.Parts.OfType<HatPart>().Where(h => h.Caption != "POV"))
            {
                string Press(params int[] sides)
                {
                    var bits = sides.Aggregate(0UL, (all, side) => all | 1UL << (hat.Buttons[side].Number - 1));
                    half.Update(new(layout, new int[layout.Axes.Count], HatDirection.Centered, bits), true, "connected");
                    return Lit(hat);
                }
                Assert.Equal(["0", "45", "90", "135", "180", "225", "270", "315", ""],
                    new[] { Press(0), Press(0, 1), Press(1), Press(1, 2), Press(2), Press(2, 3), Press(3), Press(3, 0), Press() });
                Assert.Equal("0,180", Press(0, 2)); // Shouldn't happen, but is shown as reported.
            }
        }
    }

    [Fact]
    public void Pictures_follow_the_reported_axes()
    {
        var view = new HalfViewModel(X56Unit.Throttle);
        var lever = view.Parts.OfType<LeverPart>().First();
        var dials = view.Parts.OfType<DialPart>().ToList();
        var stick = view.Parts.OfType<StickPart>().Single();
        Assert.False(stick.IsKnown);
        Assert.All(dials, d => Assert.True(d.Ring.IsEmpty())); // Nothing has been reported, which isn't the same as 0%.
        view.Update(new(ReportLayout.Throttle, [1023, 0, 255, 0, 255, 51, 255, 0], HatDirection.Centered, 0), true, "connected");
        Assert.Equal(lever.Height, lever.Fill);
        // The handle's rotaries fill either way from the top, and the base's go all the way around.
        Assert.Equal([("Upper", 180.0), ("Lower", -180.0), ("RTY3", 72.0), ("RTY4", 360.0)], dials.Select(d => (d.Caption, Math.Round(d.Sweep, 6))));
        Assert.All(dials, d => Assert.False(d.Ring.IsEmpty()));
        Assert.True(dials[0].Ring.Bounds.Left > 29 && dials[1].Ring.Bounds.Right < 31);
        Assert.Equal((true, stick.Width - StickPart.DotSize, 0.0), (stick.IsKnown, stick.DotLeft, stick.DotTop));
    }

    [Fact]
    public void Lock_is_shown_only_after_the_levers_match_exactly_at_many_positions()
    {
        var view = new HalfViewModel(X56Unit.Throttle);
        var part = view.Parts.OfType<LockPart>().Single();
        void Move(int left, int right) => view.Update(new(ReportLayout.Throttle, [left, right, 0, 0, 0, 0, 0, 0], HatDirection.Centered, 0), true, "connected");

        for (var i = 0; i < 50; i++) Move(1023, 1023); // Resting at an end proves nothing.
        for (var i = 0; i < 50; i++) Move(500, 500); // Neither does staying still.
        Assert.Equal(LockState.Unknown, part.State);
        for (var i = 1; i < LeverLock.PositionsNeeded; i++) Move(500 + i, 500 + i);
        Assert.Equal((LockState.Locked, "Locked together"), (part.State, part.Text));

        Move(600, 603);
        Assert.Equal(LockState.Unknown, part.State);
        Move(600, 700);
        Assert.Equal(LockState.Separate, part.State);
        for (var i = 0; i < 100; i++) Move(300 + i, 300 + i + i % 2); // Moved together by hand, so not quite equal.
        Assert.Equal(LockState.Separate, part.State);

        for (var i = 0; i < 20; i++) Move(300 + i, 300 + i);
        Assert.True(part.IsLocked);
        view.Update(null, false, "not found");
        Assert.Equal(LockState.Unknown, part.State);
    }

    [Fact]
    public void Labels_can_show_the_names_games_use()
    {
        var view = new HalfViewModel(X56Unit.Throttle);
        var k1 = view.Parts.OfType<PairPart>().Single(p => p.Caption == "K1");
        var h3 = view.Parts.OfType<HatPart>().Single(p => p.Caption == "H3");
        string Dials() => string.Join(",", view.Parts.OfType<DialPart>().Select(d => d.Caption));
        Assert.Equal(("2", "1", "▲", "Upper,Lower,RTY3,RTY4"), (k1.UpperText, k1.LowerText, h3.Sections[2].Text, Dials()));

        view.Labels = LabelStyle.ButtonsFromOne;
        Assert.Equal(("29", "28", "21", "▲", "Z,RZ,Dial,Slider"), (k1.UpperText, k1.LowerText, h3.Sections[2].Text, h3.Sections[1].Text, Dials()));
        Assert.Equal("Button 21: H3 right", h3.Sections[2].Description);
        view.Labels = LabelStyle.ButtonsFromZero;
        Assert.Equal(("28", "27", "20"), (k1.UpperText, k1.LowerText, h3.Sections[2].Text));
        view.Labels = LabelStyle.Hardware;
        Assert.Equal(("2", "1", "▲", "Upper,Lower,RTY3,RTY4"), (k1.UpperText, k1.LowerText, h3.Sections[2].Text, Dials()));

        var stick = new HalfViewModel(X56Unit.Stick) { Labels = LabelStyle.ButtonsFromOne };
        Assert.All(stick.Parts.OfType<HatPart>().Single(p => p.Caption == "POV").Sections, s => Assert.Equal("▲", s.Text));
        Assert.Equal("Press: 4", stick.Parts.OfType<StickPart>().First().Caption);
    }

    [Fact]
    public void Last_button_and_axis_are_named_as_games_name_them()
    {
        var view = new HalfViewModel(X56Unit.Stick);
        void Send(int twist = 2000, HatDirection hat = HatDirection.Centered, ulong buttons = 0) =>
            view.Update(new(ReportLayout.Stick, [30000, 30000, twist, 128, 128], hat, buttons), true, "connected");

        Send(buttons: 1); // Already held when it connected.
        Assert.Equal(("–", "–"), (view.LastButton, view.LastAxis));
        Send(buttons: 0b11);
        Assert.Equal(("2 (A)", "–"), (view.LastButton, view.LastAxis));
        view.Labels = LabelStyle.ButtonsFromZero;
        Assert.Equal("1 (A)", view.LastButton);
        Send(twist: 2050, buttons: 1UL << 14); // Too small a movement, and a button with no known control.
        Assert.Equal(("1 (A)", "–"), (view.LastButton, view.LastAxis));
        Send(twist: 2600);
        Assert.Equal(("1 (A)", "RZ (Twist), 2600 of 4095, 63%"), (view.LastButton, view.LastAxis));
        Send(twist: 2601, hat: HatDirection.UpRight);
        Send(twist: 2601);
        Assert.Equal(("POV up-right", "RZ (Twist), 2601 of 4095, 64%"), (view.LastButton, view.LastAxis));
        Send(twist: 3500, buttons: 0b11_0000_0000); // Two buttons of a hat and an axis, all at once.
        Assert.Equal(("8 (H1 down) + 9 (H1 left)", "RZ (Twist), 3500 of 4095, 85%"), (view.LastButton, view.LastAxis));
        view.Update(null, false, "not found");
        Assert.Equal(("–", "–"), (view.LastButton, view.LastAxis));
    }

    [Fact]
    public void Color_fields_stay_in_step()
    {
        var view = new LightingViewModel((_, _) => throw new InvalidOperationException("must not send"));
        view.Hex = "12ab34";
        Assert.Equal((0x12, 0xAB, 0x34), (view.Red, view.Green, view.Blue));
        Assert.Equal("12ab34", view.Hex); // Typing isn't rewritten.
        view.Red = 0xFF;
        Assert.Equal("#FFAB34", view.Hex);
    }

    [Fact]
    public async Task Sends_only_when_asked_and_only_to_the_chosen_half()
    {
        var sent = new List<(RgbColor, X56Unit)>();
        var view = new LightingViewModel((color, unit) => { sent.Add((color, unit)); return new(true, $"Sent to {unit}"); }) { Hex = "#FF0000" };
        Assert.Empty(sent);

        await view.SendCommand.RunAsync(X56Unit.Throttle);
        Assert.Equal([(new RgbColor(255, 0, 0), X56Unit.Throttle)], sent);
        Assert.Equal("Sent to Throttle", view.Status);

        await view.SendCommand.RunAsync(null);
        Assert.Equal(3, sent.Count);
    }

    [Fact]
    public async Task Invalid_color_is_never_sent()
    {
        var view = new LightingViewModel((_, _) => throw new InvalidOperationException("must not send")) { Hex = "#12" };
        Assert.False(view.IsHexValid);
        await view.SendCommand.RunAsync(X56Unit.Stick);
        Assert.StartsWith("Nothing sent", view.Status);
    }

    [Fact]
    public async Task Health_shows_results_and_survives_failure()
    {
        var results = new Queue<Func<Task<Diagnosis>>>([
            () => Task.FromResult(new Diagnosis([new(CheckStatus.Failed, "USB", "Missing")], "Not found", ["Check the cable."])),
            () => throw new InvalidOperationException("boom")]);
        var view = new HealthViewModel(() => results.Dequeue()());

        await view.CheckCommand.RunAsync(null);
        Assert.Equal(("Not found", "Problem", "1. Check the cable."), (view.Summary, view.Checks.Single().Tag, view.NextSteps.Single()));

        await view.CheckCommand.RunAsync(null);
        Assert.Contains("boom", view.Summary);
        Assert.Empty(view.Checks);
    }
}
