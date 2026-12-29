using OpenX56.Core;
using OpenX56.Core.Configuration;
using OpenX56.Core.Input;

namespace OpenX56.App.ViewModels;

public sealed class AxisSettingsRow(X56Unit unit, AxisField axis) : Observable
{
    private AxisConfiguration? _settings;

    public X56Unit Unit { get; } = unit;
    public AxisField Axis { get; } = axis;
    public string Label => Axis.Label;
    public string Saturation => _settings is { } s ? $"{s.XSaturation} / {s.YSaturation}" : "–";
    public string Deadband => _settings?.Deadband.ToString() ?? "–";
    public string Curvature => _settings?.Curvature.ToString() ?? "–";
    public string Profile => _settings is { } s ? (s.Profile == 1 ? "J" : "S") : "–";
    public string HallZero => _settings?.HallZero.ToString() ?? "–";

    /// <summary>The whole row in words, for screen readers.</summary>
    public string Description => _settings is null
        ? $"{Label}: not read"
        : $"{Label}: saturation {Saturation}, deadband {Deadband}, curvature {Curvature}, profile {Profile}, stored center {HallZero}";

    public AxisConfiguration? Settings
    {
        get => _settings;
        set { if (Set(ref _settings, value)) Notify(""); } // An empty name refreshes every property.
    }
}

public sealed record AxisSettingsGroup(string Name, IReadOnlyList<AxisSettingsRow> Rows);

/// <summary>Shows the settings stored on the X56. It can't change them.</summary>
public sealed class AxisSettingsViewModel : Observable
{
    private readonly Func<X56Unit, AxisField, Task<AxisReading>> _read;
    private string _status = "Not read yet.";

    public AxisSettingsViewModel(Func<X56Unit, AxisField, Task<AxisReading>> read)
    {
        _read = read;
        ReadCommand = new(_ => ReadAsync());
    }

    public IReadOnlyList<AxisSettingsGroup> Groups { get; } =
        [.. X56Ids.AllUnits.Select(unit => new AxisSettingsGroup(unit.ToString(),
            [.. ReportLayout.For(unit).Axes.Where(AxisMessages.IsDocumented).Select(axis => new AxisSettingsRow(unit, axis))]))];

    public AsyncCommand ReadCommand { get; }
    public string Status { get => _status; private set => Set(ref _status, value); }

    private async Task ReadAsync()
    {
        var rows = Groups.SelectMany(g => g.Rows).ToList();
        // Clear old values so they can't be mistaken for fresh ones if this read stops early.
        foreach (var row in rows) row.Settings = null;
        foreach (var row in rows)
        {
            Status = $"Reading {row.Label}…";
            var reading = await _read(row.Unit, row.Axis);
            if (reading.Settings is null)
            {
                Status = $"Stopped at {row.Label}. {reading.Problem}";
                return;
            }
            row.Settings = reading.Settings;
        }
        Status = $"Read {rows.Count} axes at {DateTime.Now:t}.";
    }
}
