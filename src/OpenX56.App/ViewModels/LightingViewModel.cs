using System.Windows.Media;
using OpenX56.Core;
using OpenX56.Core.Lighting;

namespace OpenX56.App.ViewModels;

public sealed record ColorPreset(string Name, RgbColor Color)
{
    public Brush Brush { get; } = LightingViewModel.ToBrush(Color);
}

public sealed class LightingViewModel : Observable
{
    private readonly Func<RgbColor, X56Unit, SendResult> _send;
    private RgbColor _color = new(0x00, 0x40, 0xFF);
    private string _hex, _status = "";

    public LightingViewModel(Func<RgbColor, X56Unit, SendResult> send)
    {
        _send = send;
        _hex = _color.ToString();
        SendCommand = new(SendAsync);
    }

    public static IReadOnlyList<ColorPreset> Presets { get; } =
    [
        new("Red", new(255, 0, 0)), new("Orange", new(255, 96, 0)), new("Green", new(0, 255, 0)), new("Cyan", new(0, 255, 255)),
        new("Blue", new(0, 0, 255)), new("Purple", new(160, 0, 255)), new("White", new(255, 255, 255)), new("Black", new(0, 0, 0)),
    ];

    /// <summary>Takes an <see cref="X56Unit"/>, or null for both halves.</summary>
    public AsyncCommand SendCommand { get; }

    public RgbColor Color
    {
        get => _color;
        set
        {
            _color = value;
            // Leave text alone when it already means this color, so typing isn't interrupted.
            if (!RgbColor.TryParse(_hex, out var typed) || typed != value) _hex = value.ToString();
            foreach (var name in new[] { nameof(Hex), nameof(IsHexValid), nameof(Red), nameof(Green), nameof(Blue), nameof(Preview) }) Notify(name);
        }
    }

    public string Hex
    {
        get => _hex;
        set
        {
            _hex = value;
            if (RgbColor.TryParse(value, out var color)) Color = color;
            else
            {
                Notify(nameof(Hex));
                Notify(nameof(IsHexValid));
            }
        }
    }

    public bool IsHexValid => RgbColor.TryParse(_hex, out _);
    public byte Red { get => _color.Red; set => Color = _color with { Red = value }; }
    public byte Green { get => _color.Green; set => Color = _color with { Green = value }; }
    public byte Blue { get => _color.Blue; set => Color = _color with { Blue = value }; }
    public Brush Preview => ToBrush(_color);
    public string Status { get => _status; private set => Set(ref _status, value); }

    internal static Brush ToBrush(RgbColor color)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(color.Red, color.Green, color.Blue));
        brush.Freeze();
        return brush;
    }

    private async Task SendAsync(object? parameter)
    {
        if (!IsHexValid)
        {
            Status = "Nothing sent. Enter six hex digits, such as #00FF00.";
            return;
        }
        var color = _color;
        IReadOnlyList<X56Unit> units = parameter is X56Unit only ? [only] : X56Ids.AllUnits;
        Status = "Sending…";
        var messages = await Task.Run(() => units.Select(u => _send(color, u).Message).Distinct().ToList());
        Status = string.Join(Environment.NewLine, messages);
    }
}
