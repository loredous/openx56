namespace OpenX56.Core.Input;

/// <summary>Turns a stream of states into readable events, ignoring axis jitter.</summary>
public sealed class ChangeTracker(double axisThreshold = 0.05)
{
    private ControllerState? _last;
    private double[] _reportedAxes = [];

    public IReadOnlyList<string> Update(ControllerState state)
    {
        var events = new List<string>();
        if (_last is null)
        {
            _reportedAxes = [.. state.Axes.Select((_, i) => state.AxisFraction(i))];
            events.AddRange(state.PressedButtons.Select(b => $"{state.Layout.DescribeButton(b)} is already on"));
            _last = state;
            return events;
        }

        for (var button = 1; button <= state.Layout.ButtonCount; button++)
            if (state.IsPressed(button) != _last.IsPressed(button))
                events.Add($"{state.Layout.DescribeButton(button)} {(state.IsPressed(button) ? "pressed" : "released")}");

        if (state.Hat != _last.Hat)
            events.Add($"Hat {state.Hat}");

        for (var i = 0; i < state.Axes.Count; i++)
        {
            // Compare with the last value announced, so slow movement still adds up to an event.
            var now = state.AxisFraction(i);
            if (Math.Abs(now - _reportedAxes[i]) < axisThreshold) continue;
            _reportedAxes[i] = now;
            var axis = state.Layout.Axes[i];
            events.Add($"Axis {axis.Name} ({axis.Label}) {now * 100:0}%");
        }

        _last = state;
        return events;
    }
}
