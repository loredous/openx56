using OpenX56.Core;
using OpenX56.Core.Input;

namespace OpenX56.App.ViewModels;

public sealed class AxisRow(AxisField axis) : Observable
{
    private double _fraction;
    private string _text = "–";

    public string Label { get; } = axis.Label;
    public double Fraction { get => _fraction; private set => Set(ref _fraction, value); }
    public string Text { get => _text; private set => Set(ref _text, value); }

    public void Update(double? fraction)
    {
        Fraction = fraction ?? 0;
        Text = fraction is { } f ? $"{f * 100:0}%" : "–";
    }
}

public sealed class ButtonChip(int number, string? name) : Observable
{
    private bool _isOn;

    public string Label { get; } = name ?? $"Button {number}";
    public string Description { get; } = name is null ? $"Button {number}: no known control" : $"Button {number}: {name}";
    public string State => IsOn ? "On" : "Off";

    public bool IsOn
    {
        get => _isOn;
        set { if (Set(ref _isOn, value)) Notify(nameof(State)); }
    }
}

/// <summary>Live input from the stick or the throttle.</summary>
public sealed class HalfViewModel : Observable
{
    private string _status = "Connecting…", _hat = "";

    public HalfViewModel(X56Unit unit)
    {
        var layout = ReportLayout.For(unit);
        Name = unit.ToString();
        HasHat = layout.Hat is not null;
        Axes = [.. layout.Axes.Select(a => new AxisRow(a))];
        Buttons = [.. layout.ButtonNames.Select((name, i) => new ButtonChip(i + 1, name))];
        Hat = "–";
    }

    public string Name { get; }
    public bool HasHat { get; }
    public IReadOnlyList<AxisRow> Axes { get; }
    public IReadOnlyList<ButtonChip> Buttons { get; }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public string Hat { get => _hat; private set => Set(ref _hat, value); }

    public void Update(ControllerState? state, bool isConnected, string status)
    {
        Status = (isConnected, state) switch
        {
            (true, not null) => "Connected",
            // The X56 only reports changes, so an idle one looks exactly like this.
            (true, null) => "Connected. Move a control to see live input.",
            _ => status switch
            {
                "connecting" => "Connecting…",
                "not found" => "Not found. Check that it's plugged in.",
                _ => $"Not connected: {status}",
            },
        };
        for (var i = 0; i < Axes.Count; i++) Axes[i].Update(state?.AxisFraction(i));
        for (var i = 0; i < Buttons.Count; i++) Buttons[i].IsOn = state?.IsPressed(i + 1) == true;
        Hat = state?.Hat switch
        {
            null => "–",
            HatDirection.UpRight => "Up and right",
            HatDirection.DownRight => "Down and right",
            HatDirection.DownLeft => "Down and left",
            HatDirection.UpLeft => "Up and left",
            var direction => direction.ToString()!,
        };
    }
}
