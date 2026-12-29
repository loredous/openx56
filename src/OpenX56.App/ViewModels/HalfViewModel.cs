using OpenX56.Core;
using OpenX56.Core.Input;

namespace OpenX56.App.ViewModels;

public sealed class AxisRow(AxisField axis) : Observable
{
    private double _fraction;
    private string _text = "–";
    private bool _isKnown;

    public string Name { get; } = axis.Name;
    public string Label { get; } = axis.Label;
    public string GameName { get; } = GameNames.Axis(axis.Name);
    public double Fraction { get => _fraction; private set => Set(ref _fraction, value); }
    public string Text { get => _text; private set { if (Set(ref _text, value)) Notify(nameof(Description)); } }
    public string Description => $"{Label}: {Text}";
    public bool IsKnown { get => _isKnown; private set => Set(ref _isKnown, value); }

    public void Update(double? fraction)
    {
        Fraction = fraction ?? 0;
        IsKnown = fraction is not null;
        Text = fraction is { } f ? $"{f * 100:0}%" : "–";
    }
}

public sealed class ButtonChip(int number, string name) : Observable
{
    private bool _isOn;
    private LabelStyle _labels;

    public int Number { get; } = number;
    public string Label { get; } = name;
    /// <summary>A direction of the POV hat isn't a numbered button, so its number is 0.</summary>
    public string Description => Number == 0 ? Label : $"Button {GameNumber}: {Label}";
    public int GameNumber => GameNames.Button(Number, _labels);

    public void Relabel(LabelStyle labels)
    {
        _labels = labels;
        Notify("");
    }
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
    private readonly LeverLock _lock = new();
    private readonly LastInput _last = new();
    private LabelStyle _labels;
    private string _lastButton = "–", _lastAxis = "–";
    private string _status = "Connecting…";

    public HalfViewModel(X56Unit unit)
    {
        var layout = ReportLayout.For(unit);
        Unit = unit;
        Axes = [.. layout.Axes.Select(a => new AxisRow(a))];
        Buttons = [.. layout.ButtonNames.Select((name, i) => name is null ? null : new ButtonChip(i + 1, name)).OfType<ButtonChip>()];
        Pov = layout.Hat is null ? [] : [.. new[] { "up", "right", "down", "left" }.Select(d => new ButtonChip(0, $"POV {d}"))];
        Parts = ControlPicture.For(unit, name => Buttons.Single(b => b.Label == name), name => Axes.Single(a => a.Name == name), Pov);
    }

    public X56Unit Unit { get; }
    public string Name => Unit.ToString();
    public IReadOnlyList<AxisRow> Axes { get; }
    /// <summary>Leaves out the buttons that no control is known for, such as the stick's 15 to 17.</summary>
    public IReadOnlyList<ButtonChip> Buttons { get; }
    /// <summary>The POV hat's up, right, down and left. Two are on when it's pushed diagonally.</summary>
    public IReadOnlyList<ButtonChip> Pov { get; }
    /// <summary>What to draw, from back to front.</summary>
    public IReadOnlyList<ControlPart> Parts { get; }
    /// <summary>The button pressed last, under the number a game would show.</summary>
    public string LastButton { get => _lastButton; private set => Set(ref _lastButton, value); }
    /// <summary>The axis moved last, under the name a game would show, and its value.</summary>
    public string LastAxis { get => _lastAxis; private set => Set(ref _lastAxis, value); }

    public LabelStyle Labels
    {
        get => _labels;
        set
        {
            if (!Set(ref _labels, value)) return;
            foreach (var button in Buttons) button.Relabel(value);
            foreach (var part in Parts) part.Relabel(value);
            LastButton = _last.DescribeButton(value);
        }
    }

    public string Status { get => _status; private set => Set(ref _status, value); }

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
        foreach (var button in Buttons) button.IsOn = state?.IsPressed(button.Number) == true;
        if (Pov.Count > 0)
        {
            var hat = state?.Hat ?? HatDirection.Centered;
            Pov[0].IsOn = hat is HatDirection.Up or HatDirection.UpLeft or HatDirection.UpRight;
            Pov[1].IsOn = hat is HatDirection.Right or HatDirection.UpRight or HatDirection.DownRight;
            Pov[2].IsOn = hat is HatDirection.Down or HatDirection.DownLeft or HatDirection.DownRight;
            Pov[3].IsOn = hat is HatDirection.Left or HatDirection.UpLeft or HatDirection.DownLeft;
        }
        if (Parts.OfType<LockPart>().FirstOrDefault() is { } lockPart)
        {
            if (state is null || !isConnected) _lock.Reset();
            else _lock.Update(state.Axes[0], state.Axes[1], state.Layout.Axes[0].Maximum); // The left and right levers.
            lockPart.State = _lock.State;
        }
        foreach (var part in Parts) part.Refresh();
        _last.Update(isConnected ? state : null);
        LastButton = _last.DescribeButton(Labels);
        LastAxis = _last.DescribeAxis();
    }
}
