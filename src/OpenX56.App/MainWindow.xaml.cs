using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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

    private bool _isLeaving;

    /// <summary>Asks a yes or no question. Replaced when testing the window.</summary>
    public Func<string, bool> Ask { get; set; }

    public MainWindow()
    {
        InitializeComponent();
        Ask = question => MessageBox.Show(this, question, "Changes not applied", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        _halves = [.. X56Ids.AllUnits.Select(u => (new InputFeed(u), new HalfViewModel(u)))];
        LivePanel.ItemsSource = _halves.Select(h => h.View).OrderByDescending(v => v.Name).ToList(); // The throttle is on the pilot's left.
        LightingTab.DataContext = new LightingViewModel(ColorSender.Send);
        AxesTab.DataContext = new AxisSettingsViewModel(
            (unit, axis) => Task.Run(() => AxisSettings.ReadAsync(unit, axis)),
            (unit, axis, wanted) => Task.Run(() => AxisChanger.ForDevice(AxisChanger.DefaultBackupFolder).ChangeAsync(unit, axis, wanted)),
            new PresetStore(PresetStore.DefaultFolder));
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

    private AxisSettingsViewModel Axes => (AxisSettingsViewModel)AxesTab.DataContext;

    private void ChangeTab(object sender, SelectionChangedEventArgs e)
    {
        // Lists inside the tabs raise this event too.
        if (e.OriginalSource != Tabs || _isLeaving || !e.RemovedItems.Contains(AxesTab) || Tabs.SelectedItem is not TabItem target) return;
        if (Axes.PendingEdits is not { } pending) return;
        // The tab has already changed, so go back while asking.
        AxesTab.IsSelected = true;
        Dispatcher.BeginInvoke(() =>
        {
            if (!Ask($"{pending} Leave this tab anyway? Your edits will still be here until you close OpenX56.")) return;
            _isLeaving = true;
            target.IsSelected = true;
            _isLeaving = false;
        });
    }

    // The choices are in the same order as LabelStyle.
    private void ChangeLabels(object sender, SelectionChangedEventArgs e)
    {
        if (_halves is null) return; // The first choice is made while the window loads.
        var labels = (LabelStyle)LabelsBox.SelectedIndex;
        foreach (var (_, view) in _halves) view.Labels = labels;
        LabelsNote.Visibility = labels == LabelStyle.Hardware ? Visibility.Collapsed : Visibility.Visible;
    }

    // Side by side when there's room, and stacked when there isn't.
    private void ArrangeLive(object sender, SizeChangedEventArgs e) => ((UniformGrid)sender).Columns = e.NewSize.Width < 820 ? 1 : 2;

    // Closing now would stop the change partway.
    protected override void OnClosing(CancelEventArgs e)
    {
        if (Axes is { IsChanging: true } axes)
        {
            e.Cancel = true;
            axes.ExplainWhyOpen();
            AxesTab.IsSelected = true;
        }
        else if (Axes.PendingEdits is { } pending)
        {
            e.Cancel = !Ask($"{pending} Close OpenX56 and lose them?");
        }
        base.OnClosing(e);
    }

    private void ChoosePreset(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ColorPreset preset }) ((LightingViewModel)LightingTab.DataContext).Color = preset.Color;
    }

    private void Refresh()
    {
        if (WindowState == WindowState.Minimized) return;
        if (AxesTab.IsSelected)
            Axes.UpdateLive(unit => _halves.First(h => h.Feed.Unit == unit).Feed is { IsConnected: true } feed ? feed.Latest : null);
        if (!LiveTab.IsSelected) return;
        foreach (var (feed, view) in _halves) view.Update(feed.Latest, feed.IsConnected, feed.Status);
    }
}
