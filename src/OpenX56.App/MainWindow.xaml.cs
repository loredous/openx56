using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using OpenX56.App.ViewModels;
using OpenX56.Core;
using OpenX56.Core.Configuration;
using OpenX56.Core.Diagnostics;
using OpenX56.Core.Input;
using OpenX56.Core.Lighting;
using OpenX56.Core.Mapping;
using OpenX56.Core.Windows;

namespace OpenX56.App;

public partial class MainWindow : Window
{
    private readonly CancellationTokenSource _closing = new();
    private readonly (InputFeed Feed, HalfViewModel View)[] _halves;
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(33) };

    private readonly MappingEngine _mapping = new(KeySender.Send, KeySender.GetRepeat);
    private readonly DriverMappings _driver = new(HidDevice.SendMappings, HidDevice.ReadDriverStatus);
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
        MappingTab.DataContext = new MappingViewModel(_mapping, new ProfileStore(ProfileStore.DefaultFolder), new ModeStore(ModeStore.DefaultFolder), _driver);
        _driver.WasAlreadyOn += () => Dispatcher.BeginInvoke(() => Mapping.IsOn = true);
        foreach (var (feed, _) in _halves)
        {
            // Every report counts here, because a quick press could come and go between two redraws.
            feed.ReportReceived += (_, state) => _mapping.Update(feed.Unit, state);
            feed.StatusChanged += status =>
            {
                if (status != "connected")
                {
                    _mapping.Update(feed.Unit, null);
                    _driver.Disconnect(feed.Unit);
                    return;
                }
                _mapping.LeaveToDriver(feed.Unit, feed.Driver is not null);
                _driver.Connect(feed.Unit, feed.Driver);
            };
        }
        // For the whole app, so that mapped keys can't answer its messages either.
        Application.Current.Activated += (_, _) => _mapping.IsPaused = _driver.IsPaused = true;
        Application.Current.Deactivated += (_, _) =>
        {
            Mapping.IsCapturing = false;
            _mapping.IsPaused = _driver.IsPaused = false;
        };
        // Without this, a key that's held during a crash would stay down.
        AppDomain.CurrentDomain.UnhandledException += (_, _) => _mapping.Dispose();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => _mapping.Dispose();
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
            _mapping.Dispose();
            _driver.Close(); // Unlike the engine, it keeps pressing keys after this.
            _refresh.Stop();
            _closing.Cancel();
        };
    }

    private MappingViewModel Mapping => (MappingViewModel)MappingTab.DataContext;

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (!Mapping.IsCapturing) { base.OnPreviewKeyDown(e); return; }
        Mapping.CaptureDown(KeyFrom(e));
        e.Handled = true; // So that Space or Alt+F4, for example, doesn't do anything else.
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        if (!Mapping.IsCapturing) { base.OnPreviewKeyUp(e); return; }
        var key = KeyFrom(e);
        if (key?.Name == "Print Screen") Mapping.CaptureDown(key); // It only reports being let go.
        Mapping.CaptureUp(key);
        e.Handled = true; // Letting go of Space would press the button again.
    }

    private static OutputKey? KeyFrom(KeyEventArgs e) => KeySender.FromVirtualKey(KeyInterop.VirtualKeyFromKey(e.Key == Key.System ? e.SystemKey : e.Key));

    private void StopCapture(object sender, KeyboardFocusChangedEventArgs e) => Mapping.IsCapturing = false;

    private void ShowChosenControl(object sender, SelectionChangedEventArgs e)
    {
        if (MappingList.SelectedItem is { } row) MappingList.ScrollIntoView(row);
    }

    /// <summary>The button drawn at a place on the live picture, or null where there's nothing to map.</summary>
    private static (X56Unit Unit, string Control)? FindControl(object source)
    {
        ButtonChip? found = null;
        for (var at = source as DependencyObject; at is not null; at = VisualTreeHelper.GetParent(at))
        {
            var shown = (at as FrameworkElement)?.DataContext;
            found ??= shown switch { ButtonChip chip => chip, HatSection section => section.Button, StickPart stick => stick.Press, _ => null };
            if (shown is HalfViewModel half) return found is null ? null : (half.Unit, found.Label);
        }
        return null;
    }

    private void ShowWhatCanBeMapped(object sender, MouseEventArgs e) => LivePanel.Cursor = FindControl(e.OriginalSource) is null ? null : Cursors.Hand;

    private void MapClickedControl(object sender, MouseButtonEventArgs e)
    {
        if (FindControl(e.OriginalSource) is not { } picked) return;
        var mode = ModeSwitch.FromControl(picked.Control);
        if (mode is { } position) Mapping.ShowMode(position);
        else Mapping.Select(picked.Unit, picked.Control);
        MappingTab.IsSelected = true;
        // The tab's contents aren't ready until it has been laid out.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (mode is not null) { ProfileBox.Focus(); return; }
            MappingList.ScrollIntoView(Mapping.Selected);
            CaptureButton.Focus();
        });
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
        if (MappingTab.IsSelected && IsActive) Mapping.UpdateLive(unit => _halves.First(h => h.Feed.Unit == unit).Feed is { IsConnected: true } feed ? feed.Latest : null);
        else Mapping.PauseLive();
        if (!LiveTab.IsSelected) return;
        foreach (var (feed, view) in _halves) view.Update(feed.Latest, feed.IsConnected, feed.Status);
    }
}
