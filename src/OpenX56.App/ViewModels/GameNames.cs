using OpenX56.Core.Input;

namespace OpenX56.App.ViewModels;

/// <summary>What to call the controls. DirectInput counts buttons from 0, but many games show the first as 1.</summary>
public enum LabelStyle { Hardware, ButtonsFromOne, ButtonsFromZero }

/// <summary>The names that games show, which come from Windows and say nothing about which control it is.</summary>
public static class GameNames
{
    /// <param name="number">Counted from 1, as in the X56's reports.</param>
    public static int Button(int number, LabelStyle style) => style == LabelStyle.ButtonsFromZero ? number - 1 : number;

    public static string Axis(string name) => name.StartsWith('R') ? name.ToUpperInvariant() : name;
}

/// <summary>Follows which button and which axis were used last, under the names a game would show.</summary>
public sealed class LastInput
{
    /// <summary>How far an axis must move to count, as a fraction of its travel. Resting axes can flicker a little.</summary>
    public const double AxisStep = 0.03;

    private ControllerState? _previous;
    private double[] _anchors = [];
    private IReadOnlyList<int> _buttons = [];
    private HatDirection _hat;
    private int? _axis;

    public void Update(ControllerState? state)
    {
        if (state is null || _previous is null)
        {
            // Whatever is already on when we connect wasn't just used.
            (_buttons, _hat, _axis) = ([], HatDirection.Centered, null);
            if (state is not null) _anchors = Fractions(state);
            _previous = state;
            return;
        }

        var pressed = state.PressedButtons.Where(b => !_previous.IsPressed(b) && state.Layout.ButtonNames[b - 1] is not null).ToList();
        if (pressed.Count > 0) (_buttons, _hat) = (pressed, HatDirection.Centered);
        else if (state.Hat != _previous.Hat && state.Hat != HatDirection.Centered) (_buttons, _hat) = ([], state.Hat);

        var now = Fractions(state);
        var moved = Enumerable.Range(0, now.Length).MaxBy(i => Math.Abs(now[i] - _anchors[i]));
        if (Math.Abs(now[moved] - _anchors[moved]) >= AxisStep) (_axis, _anchors) = (moved, now);
        _previous = state;
    }

    /// <summary>The buttons pressed last, or the POV's direction. A diagonal push on another hat presses two at once.</summary>
    public string DescribeButton(LabelStyle style)
    {
        if (_previous is not { } state) return "–";
        if (_hat != HatDirection.Centered)
            return $"POV {string.Concat(_hat.ToString().Select((c, n) => n > 0 && char.IsUpper(c) ? $"-{char.ToLowerInvariant(c)}" : $"{char.ToLowerInvariant(c)}"))}";
        return _buttons.Count == 0 ? "–" : string.Join(" + ", _buttons.Select(b => $"{GameNames.Button(b, style)} ({state.Layout.ButtonNames[b - 1]})"));
    }

    /// <summary>The axis moved last and its current value.</summary>
    public string DescribeAxis()
    {
        if (_previous is not { } state || _axis is not { } i) return "–";
        var axis = state.Layout.Axes[i];
        return $"{GameNames.Axis(axis.Name)} ({axis.Label}), {state.Axes[i]} of {axis.Maximum}, {state.AxisFraction(i) * 100:0}%";
    }

    private static double[] Fractions(
ControllerState state) => [.. Enumerable.Range(0, state.Axes.Count).Select(state.AxisFraction)];
}
