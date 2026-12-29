using System.Windows;
using System.Windows.Threading;
using OpenX56.App.ViewModels;
using OpenX56.Core;
using OpenX56.Core.Configuration;
using OpenX56.Core.Diagnostics;
using OpenX56.Core.Input;
using OpenX56.Core.Lighting;

namespace OpenX56.App;

public partial class MainWindow : Window
{
    private readonly CancellationTokenSource _closing = new();
    private readonly (InputFeed Feed, HalfViewModel View)[] _halves;
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(33) };

    public MainWindow()
    {
        InitializeComponent();
        _halves = [.. X56Ids.AllUnits.Select(u => (new InputFeed(u), new HalfViewModel(u)))];
        LiveTab.DataContext = _halves.Select(h => h.View).ToList();
        LightingTab.DataContext = new LightingViewModel(ColorSender.Send);
        AxesTab.DataContext = new AxisSettingsViewModel((unit, axis) => Task.Run(() => AxisSettings.ReadAsync(unit, axis)));
        var health = new HealthViewModel(() => Task.Run(async () => Doctor.Examine(await SystemSnapshot.CaptureAsync())));
        HealthTab.DataContext = health;

        // Reports can arrive hundreds of times a second, so sample them instead of redrawing for each one.
        _refresh.Tick += (_, _) => Refresh();
        Loaded += (_, _) =>
        {
            foreach (var (feed, _) in _halves) _ = Task.Run(() => feed.RunAsync(_closing.Token));
            _refresh.Start();
            health.CheckCommand.Execute(null);
        };
        Closed += (_, _) =>
        {
            _refresh.Stop();
            _closing.Cancel();
        };
    }

    private void ChoosePreset(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ColorPreset preset }) ((LightingViewModel)LightingTab.DataContext).Color = preset.Color;
    }

    private void Refresh()
    {
        if (WindowState == WindowState.Minimized || !LiveTab.IsSelected) return;
        foreach (var (feed, view) in _halves) view.Update(feed.Latest, feed.IsConnected, feed.Status);
    }
}
