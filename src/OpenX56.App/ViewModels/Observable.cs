using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace OpenX56.App.ViewModels;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Notify(name);
        return true;
    }

    protected void Notify(string? name) => PropertyChanged?.Invoke(this, new(name));
}

/// <summary>A command that's disabled while it runs.</summary>
public sealed class AsyncCommand(Func<object?, Task> run) : ICommand
{
    private bool _isRunning;

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => !_isRunning;

    public async void Execute(object? parameter) => await RunAsync(parameter);

    public async Task RunAsync(object? parameter)
    {
        if (_isRunning) return;
        SetRunning(true);
        try { await run(parameter); }
        finally { SetRunning(false); }
    }

    private void SetRunning(bool value)
    {
        _isRunning = value;
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
