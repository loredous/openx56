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
