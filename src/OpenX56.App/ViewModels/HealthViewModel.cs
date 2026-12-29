using OpenX56.Core.Diagnostics;

namespace OpenX56.App.ViewModels;

public sealed record CheckRow(string Tag, string Name, string Detail, CheckStatus Status);

public sealed class HealthViewModel : Observable
{
    private readonly Func<Task<Diagnosis>> _examine;
    private string _summary = "Not checked yet.";
    private IReadOnlyList<CheckRow> _checks = [];
    private IReadOnlyList<string> _nextSteps = [];

    public HealthViewModel(Func<Task<Diagnosis>> examine)
    {
        _examine = examine;
        CheckCommand = new(_ => CheckAsync());
    }

    public AsyncCommand CheckCommand { get; }
    public string Summary { get => _summary; private set => Set(ref _summary, value); }
    public IReadOnlyList<CheckRow> Checks { get => _checks; private set => Set(ref _checks, value); }
    public IReadOnlyList<string> NextSteps { get => _nextSteps; private set => Set(ref _nextSteps, value); }

    private async Task CheckAsync()
    {
        Summary = "Checking…";
        try
        {
            var diagnosis = await _examine();
            Checks = [.. diagnosis.Checks.Select(c => new CheckRow(Tag(c.Status), c.Name, c.Detail, c.Status))];
            NextSteps = [.. diagnosis.NextSteps.Select((step, i) => $"{i + 1}. {step}")];
            Summary = diagnosis.Summary;
        }
        catch (Exception e)
        {
            Checks = [];
            NextSteps = [];
            Summary = $"The check couldn't finish. {e.Message}";
        }
    }

    private static string Tag(CheckStatus status) => status switch
    {
        CheckStatus.Ok => "OK",
        CheckStatus.Info => "Info",
        CheckStatus.Warning => "Warning",
        CheckStatus.Failed => "Problem",
        _ => "Unknown",
    };
}
