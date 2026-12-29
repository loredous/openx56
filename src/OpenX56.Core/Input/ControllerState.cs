namespace OpenX56.Core.Input;

public enum HatDirection { Centered, Up, UpRight, Right, DownRight, Down, DownLeft, Left, UpLeft }

/// <param name="Axes">Raw values, in the same order as <see cref="ReportLayout.Axes"/>.</param>
/// <param name="ButtonBits">Bit 0 is button 1.</param>
public sealed record ControllerState(ReportLayout Layout, IReadOnlyList<int> Axes, HatDirection Hat, ulong ButtonBits)
{
    public bool IsPressed(int button) =>
        button >= 1 && button <= Layout.ButtonCount && (ButtonBits >> (button - 1) & 1) != 0;

    public IEnumerable<int> PressedButtons => Enumerable.Range(1, Layout.ButtonCount).Where(IsPressed);

    public double AxisFraction(int index) => (double)Axes[index] / Layout.Axes[index].Maximum;
}
