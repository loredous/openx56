using System.Diagnostics;
using OpenX56.Core;
using OpenX56.Core.Input;

namespace OpenX56.App.ViewModels;

/// <summary>An entry in the axis list.</summary>
public abstract class SettingsPage(X56Unit unit, string label) : Observable
{
    public X56Unit Unit { get; } = unit;
    public string Label { get; } = label;
    public string Group => Unit.ToString();
    public virtual bool IsEdited => false;
    public string ListName => IsEdited ? $"{Label}, not applied" : Label;

    internal abstract void UpdateLive(ControllerState? state);
}

/// <summary>
/// Shows a mini-stick live and says where its deadzone is. The X56 isn't known to store settings for the
/// mini-sticks; Logitech's Windows driver handles them, so there's nothing here to read or apply.
/// </summary>
public sealed class MiniStickPage : SettingsPage
{
    private readonly int _x, _y;

    public MiniStickPage(X56Unit unit, Action? openGameControllers = null) : base(unit, "Mini-stick")
    {
        var axes = ReportLayout.For(unit).Axes;
        (_x, _y) = (axes.ToList().FindIndex(a => a.Name == "Rx"), axes.ToList().FindIndex(a => a.Name == "Ry"));
        Picture = new(110, 0, 220, "", new(axes[_x]), new(axes[_y]));
        OpenCommand = new(_ =>
        {
            (openGameControllers ?? OpenGameControllers)();
            return Task.CompletedTask;
        });
    }

    public StickPart Picture { get; }
    public AsyncCommand OpenCommand { get; }
    public string Explanation => "The X56 isn't known to store settings for its mini-sticks, so OpenX56 can't change them. "
        + $"Logitech's driver has a deadzone for them instead. To change it, open Game Controllers, choose the X56 {Group.ToLowerInvariant()}, then Properties.";

    internal override void UpdateLive(ControllerState? state)
    {
        Picture.Across.Update(state?.AxisFraction(_x));
        Picture.Along.Update(state?.AxisFraction(_y));
        Picture.Refresh();
    }

    private static void OpenGameControllers() => Process.Start(new ProcessStartInfo("control.exe", "joy.cpl") { UseShellExecute = true })?.Dispose();
}
