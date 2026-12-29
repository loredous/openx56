using System.ComponentModel;
using System.Text;
using OpenX56.Core;
using OpenX56.Core.Input;
using OpenX56.Core.Windows;

namespace OpenX56.Cli;

internal static class MonitorCommand
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(33), ReconnectDelay = TimeSpan.FromSeconds(1);

    /// <returns>Whether at least one half of the X56 could be opened.</returns>
    public static async Task<bool> RunAsync(MonitorOptions options, CancellationToken stop)
    {
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(stop);
        if (options.Duration is { } duration) ending.CancelAfter(duration);

        IReadOnlyList<X56Unit> units = options.Unit is { } only ? [only] : X56Ids.AllUnits;
        var feeds = units.Select(u => new Feed(u, options.Mode)).ToList();
        var tasks = feeds.Select(f => f.RunAsync(ending.Token)).ToList();

        // The live view redraws in place, which only works in a real console.
        if (options.Mode == MonitorMode.Live && !Console.IsOutputRedirected)
            await DrawAsync(feeds, ending.Token);
        await Task.WhenAll(tasks);

        if (options.Mode == MonitorMode.Live && Console.IsOutputRedirected)
            foreach (var line in feeds.SelectMany(f => f.Render())) Console.WriteLine(line);
        return feeds.Any(f => f.WasConnected);
    }

    private static async Task DrawAsync(List<Feed> feeds, CancellationToken cancel)
    {
        Console.Clear();
        Console.CursorVisible = false;
        try
        {
            while (!cancel.IsCancellationRequested)
            {
                int width = Math.Max(1, Console.WindowWidth - 1), height = Math.Max(1, Console.WindowHeight - 1);
                var lines = feeds.SelectMany(f => f.Render()).Append("Press Ctrl+C to stop.").Take(height).ToList();
                while (lines.Count < height) lines.Add("");
                var frame = string.Join(Environment.NewLine, lines.Select(l => (l.Length > width ? l[..width] : l).PadRight(width)));
                Console.SetCursorPosition(0, 0);
                Console.Write(frame);
                await Task.Delay(FrameTime, cancel).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
        finally
        {
            Console.CursorVisible = true;
            Console.WriteLine();
        }
    }

    /// <summary>Reads one half of the X56, reconnecting if it's unplugged.</summary>
    private sealed class Feed(X56Unit unit, MonitorMode mode)
    {
        private volatile ControllerState? _latest;
        private volatile string _status = "connecting";
        private int _reports;

        public bool WasConnected { get; private set; }

        public async Task RunAsync(CancellationToken cancel)
        {
            while (!cancel.IsCancellationRequested)
            {
                try
                {
                    var device = HidDevice.FindX56().FirstOrDefault(d => d.IsJoystick && d.Unit == unit);
                    if (device is null) SetStatus("not found");
                    else await ReadAsync(device, cancel);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception e) when (e is IOException or Win32Exception or InvalidOperationException or ArgumentException)
                {
                    SetStatus(e.Message);
                }
                await Task.Delay(ReconnectDelay, cancel).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }

        private async Task ReadAsync(HidInterface device, CancellationToken cancel)
        {
            await using var stream = HidDevice.OpenForReading(device);
            WasConnected = true;
            SetStatus("connected");
            var layout = ReportLayout.For(unit);
            var tracker = new ChangeTracker();
            var buffer = new byte[device.InputReportLength];
            var previous = Array.Empty<byte>();
            while (true)
            {
                var length = await stream.ReadAsync(buffer, cancel);
                if (length == 0) throw new IOException("disconnected");
                var report = buffer.AsSpan(0, length);
                var state = layout.Decode(report);
                _latest = state;
                Interlocked.Increment(ref _reports);

                if (mode == MonitorMode.Events)
                    foreach (var change in tracker.Update(state)) Print(change);
                else if (mode == MonitorMode.Raw && !report.SequenceEqual(previous))
                {
                    Print(BitConverter.ToString(buffer, 0, length));
                    previous = report.ToArray();
                }
            }
        }

        private void SetStatus(string status)
        {
            if (status == _status) return;
            _status = status;
            if (mode != MonitorMode.Live) Print($"[{status}]");
        }

        private void Print(string text) => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {unit,-8} {text}");

        public IEnumerable<string> Render()
        {
            yield return $"{unit.ToString().ToUpperInvariant()}  {_status}, {Volatile.Read(ref _reports)} reports";
            if (_latest is { } state)
            {
                for (var i = 0; i < state.Axes.Count; i++)
                {
                    var axis = state.Layout.Axes[i];
                    var filled = (int)Math.Round(state.AxisFraction(i) * 30);
                    var bar = new StringBuilder().Append('#', filled).Append('.', 30 - filled);
                    yield return $"  {axis.Name,-6} {axis.Label,-20} [{bar}] {state.Axes[i],5} / {axis.Maximum}";
                }
                if (state.Layout.Hat is not null) yield return $"  Hat    {state.Hat}";
                var pressed = string.Join(", ", state.PressedButtons.Select(b => $"{b} {state.Layout.ButtonNames[b - 1]}".TrimEnd()));
                yield return $"  Buttons on: {(pressed.Length == 0 ? "none" : pressed)}";
            }
            else if (_status == "connected") yield return "  Waiting for input. The X56 only reports changes, so move a control.";
            yield return "";
        }
    }
}
