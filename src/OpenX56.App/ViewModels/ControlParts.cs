using System.Windows;
using System.Windows.Media;
using OpenX56.Core;
using OpenX56.Core.Input;

namespace OpenX56.App.ViewModels;

/// <summary>Something drawn on a picture of the stick or throttle. X is its center and Y its top.</summary>
public abstract class ControlPart(double x, double y, double width) : Observable
{
    public double Left { get; } = x - width / 2;
    public double Top { get; } = y;
    public double Width { get; } = width;

    /// <summary>The buttons and axes this part shows, so tests can check that none is missing.</summary>
    public virtual IReadOnlyList<ButtonChip> Buttons => [];
    public virtual IReadOnlyList<AxisRow> Axes => [];

    /// <summary>Recalculates what's drawn after the axes have changed.</summary>
    public virtual void Refresh() { }

    /// <summary>Whether to show the names on the hardware or the ones games use.</summary>
    protected LabelStyle Labels { get; private set; }

    /// <summary>Changes what the part's labels say. Its buttons must have been changed already.</summary>
    public virtual void Relabel(LabelStyle labels)
    {
        Labels = labels;
        Notify(""); // Every property.
    }

    protected string Label(string onHardware, ButtonChip button) => Labels == LabelStyle.Hardware ? onHardware : $"{button.GameNumber}";
    protected string Label(string onHardware, AxisRow axis) => Labels == LabelStyle.Hardware ? onHardware : axis.GameName;
}

/// <summary>What an outline stands for: a body, a panel set into one, or a side that faces away from the pilot.</summary>
public enum OutlineKind { Body, Inset, Hidden }

/// <summary>The outline of a body, in the picture's own coordinates.</summary>
public sealed class OutlinePart(string shape, OutlineKind kind = OutlineKind.Body) : ControlPart(0, 0, 0)
{
    public string Shape { get; } = shape;
    public OutlineKind Kind { get; } = kind;
}

public enum DecorKind { Print, Metal, Groove }

/// <summary>Decoration that shows no input, such as printed stripes or the switch guards.</summary>
public sealed class DecorPart(string shape, DecorKind kind) : ControlPart(0, 0, 0)
{
    public string Shape { get; } = shape;
    public DecorKind Kind { get; } = kind;
}

public sealed class CaptionPart(double x, double y, double width, string text) : ControlPart(x, y, width)
{
    public string Text { get; } = text;
}

/// <param name="isOverEdge">For a button that sits on an outline, which would otherwise show through it.</param>
public sealed class ButtonPart(double x, double y, double width, ButtonChip chip, string text, bool isOverEdge = false) : ControlPart(x, y, width)
{
    public bool IsOverEdge { get; } = isOverEdge;
    public ButtonChip Chip { get; } = chip;
    public string Text => Label(text, Chip);
    public override IReadOnlyList<ButtonChip> Buttons => [Chip];
}

/// <summary>A switch, rocker or wheel with two directions.</summary>
public sealed class PairPart(double x, double y, double width, string caption, ButtonChip upper, string upperText, ButtonChip lower, string lowerText, bool isSwitch = false)
    : ControlPart(x, y, width)
{
    /// <summary>For a toggle, which is drawn with a metal lever.</summary>
    public bool IsSwitch { get; } = isSwitch;
    public string Caption { get; } = caption;
    public ButtonChip Upper { get; } = upper;
    public string UpperText => Label(upperText, Upper);
    public ButtonChip Lower { get; } = lower;
    public string LowerText => Label(lowerText, Lower);
    public override IReadOnlyList<ButtonChip> Buttons => [Upper, Lower];
}

/// <summary>One of a hat's eight directions, clockwise from up.</summary>
public sealed class HatSection(int index, ButtonChip? button, string diagonal) : Observable
{
    private bool _isOn;

    /// <summary>Null for a diagonal, which is two buttons at once.</summary>
    public ButtonChip? Button => button;
    /// <summary>How far to turn from the top, in degrees.</summary>
    public double Angle { get; } = index * 45;
    public string Description => button?.Description ?? diagonal;
    public string State => IsOn ? "On" : "Off";
    /// <summary>An arrow, or the number of the button for this direction.</summary>
    public string Text { get; private set; } = "▲";
    /// <summary>Turns a number back upright. The arrows turn with their section.</summary>
    public double TextAngle => IsNumber ? -Angle : 0;
    public bool IsNumber => Text != "▲";

    public void Relabel(LabelStyle labels)
    {
        // The POV's directions aren't numbered buttons.
        Text = labels != LabelStyle.Hardware && button is { Number: > 0 } ? $"{button.GameNumber}" : "▲";
        Notify("");
    }

    public bool IsOn
    {
        get => _isOn;
        set { if (Set(ref _isOn, value)) Notify(nameof(State)); }
    }
}

/// <summary>
/// A hat: a circle in eight sections. The hardware has four contacts, and pushing a hat diagonally presses two
/// neighbors at once. That lights the section between them instead of the two themselves.
/// </summary>
public sealed class HatPart : ControlPart
{
    public HatPart(double x, double y, double width, string caption, ButtonChip up, ButtonChip right, ButtonChip down, ButtonChip left, bool isMetal = true)
        : base(x, y, width)
    {
        (Caption, IsMetal, Buttons) = (caption, isMetal, [up, right, down, left]);
        string[] diagonals = ["up-right", "down-right", "down-left", "up-left"];
        Sections = [.. Enumerable.Range(0, 8).Select(i => new HatSection(i, i % 2 == 0 ? Buttons[i / 2] : null, $"{caption} {diagonals[i / 2]}"))];
    }

    public bool IsMetal { get; }
    public string Caption { get; }
    public IReadOnlyList<HatSection> Sections { get; }

    public override void Relabel(LabelStyle labels)
    {
        base.Relabel(labels);
        foreach (var section in Sections) section.Relabel(labels);
    }

    public override IReadOnlyList<ButtonChip> Buttons { get; }

    public override void Refresh()
    {
        for (var i = 0; i < 4; i++)
        {
            bool isOn = Buttons[i].IsOn, next = Buttons[(i + 1) % 4].IsOn, previous = Buttons[(i + 3) % 4].IsOn;
            Sections[i * 2].IsOn = isOn && !next && !previous;
            Sections[i * 2 + 1].IsOn = isOn && next;
        }
    }
}

/// <summary>The three-way mode switch: a circle with a quarter each for M1, M2 and M3, as on the hardware. The left one is unused.</summary>
public sealed class ModePart(double x, double y, double width, string caption, ButtonChip first, ButtonChip second, ButtonChip third)
    : ControlPart(x, y, width)
{
    public string Caption { get; } = caption;
    public ButtonChip First { get; } = first;
    public ButtonChip Second { get; } = second;
    public ButtonChip Third { get; } = third;
    public string FirstText => Label("M1", First);
    public string SecondText => Label("M2", Second);
    /// <summary>The hardware calls the third position S1.</summary>
    public string ThirdText => Label("S1", Third);
    public override IReadOnlyList<ButtonChip> Buttons => [First, Second, Third];
}

/// <summary>A dot in a square, for two axes that move together. The square lights up while <paramref name="press"/> is on.</summary>
public sealed class StickPart(double x, double y, double width, string caption, AxisRow across, AxisRow along, ButtonChip? press = null)
    : ControlPart(x, y, width)
{
    public const double DotSize = 12;

    public string Caption => Labels == LabelStyle.Hardware || Press is null ? caption : $"Press: {Press.GameNumber}";
    // Two-letter names leave no room for the percent signs.
    public string AcrossText => Labels == LabelStyle.Hardware ? $"X {Across.Text}" : $"{Across.GameName} {Across.Text.TrimEnd('%')}";
    public string AlongText => Labels == LabelStyle.Hardware ? $"Y {Along.Text}" : $"{Along.GameName} {Along.Text.TrimEnd('%')}";
    public AxisRow Across { get; } = across;
    public AxisRow Along { get; } = along;
    public ButtonChip? Press { get; } = press;
    public bool IsKnown => Across.IsKnown && Along.IsKnown;
    public double DotLeft => Across.Fraction * (Width - DotSize);
    /// <summary>Zero is at the top, as in Windows.</summary>
    public double DotTop => Along.Fraction * (Width - DotSize);
    public override IReadOnlyList<ButtonChip> Buttons => Press is null ? [] : [Press];
    public override IReadOnlyList<AxisRow> Axes => [Across, Along];
    public override void Refresh()
    {
        foreach (var name in new[] { nameof(IsKnown), nameof(DotLeft), nameof(DotTop), nameof(AcrossText), nameof(AlongText) }) Notify(name);
    }
}

/// <summary>Says whether the throttle's levers seem to be locked together.</summary>
public sealed class LockPart(double x, double y, double width) : ControlPart(x, y, width)
{
    private LockState _state;

    public LockState State
    {
        get => _state;
        set
        {
            if (!Set(ref _state, value)) return;
            Notify(nameof(IsLocked));
            Notify(nameof(Text));
        }
    }

    public bool IsLocked => State == LockState.Locked;
    public string Text => State switch
    {
        LockState.Locked => "Locked together",
        LockState.Separate => "Not locked",
        _ => "Move levers to check lock",
    };
}

public sealed class LeverPart(double x, double y, double width, double height, string caption, AxisRow axis) : ControlPart(x, y, width)
{
    public string Caption => Label(caption, Axis);
    public AxisRow Axis { get; } = axis;
    public double Height { get; } = height;
    public double Fill => Axis.Fraction * Height;
    public override IReadOnlyList<AxisRow> Axes => [Axis];
    public override void Refresh() => Notify(nameof(Fill));
}

/// <summary>A rotary, or the stick's twist, as a ring that fills up.</summary>
/// <param name="isCentered">Fills left or right from the top as it leaves the middle, instead of all the way around from 0 to 100%.</param>
public sealed class DialPart(double x, double y, double width, string caption, AxisRow axis, bool isCentered, ButtonChip? inset = null, string insetText = "")
    : ControlPart(x, y, width)
{
    // The template draws the ring in a 60 by 60 square.
    private const double Center = 30, Radius = 24;

    public string Caption => Label(caption, Axis);
    public AxisRow Axis { get; } = axis;
    public bool IsCentered { get; } = isCentered;
    public ButtonChip? Inset { get; } = inset;
    public bool HasInset => Inset is not null;
    public string InsetText => Inset is null ? "" : Label(insetText, Inset);
    public override IReadOnlyList<ButtonChip> Buttons => Inset is null ? [] : [Inset];
    public override IReadOnlyList<AxisRow> Axes => [Axis];

    /// <summary>How far the ring is filled, in degrees clockwise from the top. Negative is to the left.</summary>
    public double Sweep => !Axis.IsKnown ? 0 : IsCentered ? (Axis.Fraction - 0.5) * 360 : Axis.Fraction * 360;

    public Geometry Ring
    {
        get
        {
            var sweep = Sweep;
            if (Math.Abs(sweep) < 0.01) return Geometry.Empty;
            // An arc that ends where it starts would vanish.
            Geometry ring = Math.Abs(sweep) > 359.9
                ? new EllipseGeometry(new Point(Center, Center), Radius, Radius)
                : new PathGeometry([new PathFigure(At(0), [new ArcSegment(At(sweep), new Size(Radius, Radius), 0, Math.Abs(sweep) > 180,
                    sweep > 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true)], false)]);
            ring.Freeze();
            return ring;

            static Point At(double degrees) =>
                new(Center + Radius * Math.Sin(degrees * Math.PI / 180), Center - Radius * Math.Cos(degrees * Math.PI / 180));
        }
    }

    public override void Refresh() => Notify(nameof(Ring));
}

/// <summary>
/// Simple pictures of both halves as the pilot sees them, 480 by 632. The front of the stick faces away from
/// the pilot, so its controls are drawn beside it. The layout comes from an X56 owner and the diagrams in Logitech's manual.
/// </summary>
public static class ControlPicture
{
    public static IReadOnlyList<ControlPart> For(
        X56Unit unit, Func<string, ButtonChip> button, Func<string, AxisRow> axis, IReadOnlyList<ButtonChip> pov) =>
        unit == X56Unit.Stick ? Stick(button, axis, pov) : Throttle(button, axis);

    private static HatPart Hat(double x, double y, string name, Func<string, ButtonChip> button) =>
        new(x, y, 62, name, button($"{name} up"), button($"{name} right"), button($"{name} down"), button($"{name} left"), isMetal: false);

    private static OutlinePart Panel(int x, int y, int width, int height, OutlineKind kind = OutlineKind.Body) =>
        new($"M{x + 14},{y} h{width - 28} a14,14 0 0 1 14,14 v{height - 28} a14,14 0 0 1 -14,14 h-{width - 28} a14,14 0 0 1 -14,-14 v-{height - 28} a14,14 0 0 1 14,-14 Z", kind);

    private static PairPart Toggle(double x, double y, string name, Func<string, ButtonChip> button) =>
        new(x, y, 50, name, button($"{name} up"), "Up", button($"{name} down"), "Down", isSwitch: true);

    /// <summary>A row of slanted bars, like the ones printed on the hardware.</summary>
    private static DecorPart Stripes(int x, int y, int count, int width, int height, int gap) =>
        new(string.Concat(Enumerable.Range(0, count).Select(i => $"M{x + i * (width + gap) + height / 2},{y} h{width} l-{height / 2},{height} h-{width} Z ")), DecorKind.Print);

    private static IReadOnlyList<ControlPart> Stick(
        Func<string, ButtonChip> button, Func<string, AxisRow> axis, IReadOnlyList<ButtonChip> pov) =>
    [
        new OutlinePart("M106,10 H322 Q344,10 344,32 V176 Q344,198 324,202 L312,380 H148 L132,336 H30 Q12,336 12,318 V232 Q12,214 30,214 H116 L104,200 Q84,192 84,172 V32 Q84,10 106,10 Z"),
        new OutlinePart("M400,10 H452 Q470,10 470,28 V362 Q470,380 452,380 H400 Q382,380 382,362 V28 Q382,10 400,10 Z", OutlineKind.Hidden),
        new OutlinePart("M30,396 H450 Q470,396 470,416 V608 Q470,628 450,628 H30 Q10,628 10,608 V416 Q10,396 30,396 Z"),
        // The seam between the head's two halves, the bands down the grip, and the arcs on the base.
        new DecorPart("M237,10 h2 V206 h-2 Z", DecorKind.Groove),
        new DecorPart("M208,250 H304 V252 H208 Z M208,262 H303 V266 H208 Z M208,276 H302 V282 H208 Z M208,292 H301 V300 H208 Z M208,310 H300 V320 H208 Z M208,330 H298 V342 H208 Z M208,352 H296 V368 H208 Z", DecorKind.Print),
        Stripes(424, 604, 4, 5, 14, 5),
        new HatPart(132, 104, 62, "POV", pov[0], pov[1], pov[2], pov[3]),
        new ButtonPart(196, 40, 34, button("A"), "A"),
        Hat(284, 22, "H1", button),
        Hat(288, 110, "H2", button),
        new ButtonPart(350, 112, 34, button("B"), "B", isOverEdge: true),
        new StickPart(62, 222, 72, "Mini-stick", axis("Rx"), axis("Ry"), button("Mini-stick press")),
        new CaptionPart(426, 18, 84, "Front"),
        new ButtonPart(426, 78, 72, button("Trigger"), "Trigger"),
        new ButtonPart(426, 226, 34, button("D"), "D"),
        new ButtonPart(426, 304, 72, button("Pinky lever"), "Pinky"),
        new StickPart(130, 410, 150, "Stick", axis("X"), axis("Y")),
        new DialPart(350, 440, 90, "Twist", axis("Rz"), isCentered: true),
    ];

    private static IReadOnlyList<ControlPart> Throttle(Func<string, ButtonChip> button, Func<string, AxisRow> axis) =>
    [
        // The handle's frame holds its front, its levers and its thumb side. The base's right side and near edge are separate.
        Panel(4, 4, 348, 504), Panel(12, 32, 196, 100, OutlineKind.Inset), Panel(12, 140, 196, 360, OutlineKind.Inset), Panel(216, 32, 128, 468, OutlineKind.Inset),
        Panel(360, 4, 118, 504), Panel(4, 516, 474, 112),
        new CaptionPart(178, 10, 200, "Handle"),
        Stripes(24, 12, 9, 6, 12, 6), Stripes(218, 12, 9, 6, 12, 6), Stripes(376, 486, 7, 6, 12, 6),
        // The metal guards between the switches.
        .. new[] { 120, 225, 335, 445 }.Select(x => new DecorPart($"M{x - 3},536 a3,3 0 0 1 6,0 v72 a3,3 0 0 1 -6,0 Z", DecorKind.Metal)),
        new PairPart(44, 50, 50, "Scroll", button("Scroll forward"), "Fwd", button("Scroll back"), "Back"),
        new PairPart(98, 50, 50, "K1", button("K1 rocker, direction 2"), "2", button("K1 rocker, direction 1"), "1"),
        new ButtonPart(145, 58, 34, button("I"), "I"),
        new ButtonPart(184, 58, 34, button("H"), "H"),
        new LeverPart(74, 152, 50, 274, "Left", axis("X")),
        new LeverPart(146, 152, 50, 274, "Right", axis("Y")),
        new LockPart(110, 466, 176),
        new DialPart(280, 44, 62, "Upper", axis("Z"), isCentered: true, button("F"), "F"),
        new ButtonPart(280, 136, 72, button("Slide"), "Slide"),
        new DialPart(280, 178, 62, "Lower", axis("Rz"), isCentered: true, button("G"), "G"),
        new ButtonPart(255, 320, 34, button("E"), "E"),
        new HatPart(318, 320, 46, "H3", button("H3 up"), button("H3 right"), button("H3 down"), button("H3 left")),
        new StickPart(255, 366, 58, "Mini-stick", axis("Rx"), axis("Ry"), button("Mini-stick press")),
        new HatPart(318, 406, 46, "H4", button("H4 up"), button("H4 right"), button("H4 down"), button("H4 left")),
        Toggle(443, 20, "TGL4", button), Toggle(395, 82, "TGL3", button),
        Toggle(443, 144, "TGL2", button), Toggle(395, 206, "TGL1", button),
        new DialPart(443, 314, 52, "RTY3", axis("Dial"), isCentered: false),
        new DialPart(395, 412, 52, "RTY4", axis("Slider"), isCentered: false),
        new ModePart(56, 528, 74, "Mode", button("Mode M1"), button("Mode M2"), button("Mode M3")),
        new PairPart(168, 542, 64, "SW1–2", button("SW1"), "1", button("SW2"), "2", isSwitch: true),
        new PairPart(278, 542, 64, "SW3–4", button("SW3"), "3", button("SW4"), "4", isSwitch: true),
        new PairPart(388, 542, 64, "SW5–6", button("SW5"), "5", button("SW6"), "6", isSwitch: true),
    ];
}
