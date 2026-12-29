using System.Text;
using OpenX56.Core;
using OpenX56.Core.Input;

namespace OpenX56.Cli;

internal static class MonitorCommand
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(33);

    /// <returns>Whether at least one half of the X56 could be opened.</returns>
    public static async Task<bool> RunAsync(MonitorOptions options, CancellationToken stop)
    {
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(stop);
        if (options.Duration is { } duration) ending.CancelAfter(duration);

        IReadOnlyList<X56Unit> units = options.Unit is { } only ? [only] : X56Ids.AllUnits;
        var feeds = units.Select(u => new InputFeed(u)).ToList();
        if (options.Mode != MonitorMode.Live)
            foreach (var feed in feeds) PrintChanges(feed, options.Mode);
        var tasks = feeds.Select(f => f.RunAsync(ending.Token)).ToList();

        // The live view redraws in place, which only works in a real console.
        if (options.Mode == MonitorMode.Live && !Console.IsOutputRedirected)
            await DrawAsync(feeds, ending.Token);
        await Task.WhenAll(tasks);

        if (options.Mode == MonitorMode.Live && Console.IsOutputRedirected)
            foreach (var line in feeds.SelectMany(Render)) Console.WriteLine(line);
        return feeds.Any(f => f.WasConnected);
    }

    private static void PrintChanges(InputFeed feed, MonitorMode mode)
    {
        var tracker = new ChangeTracker();
        var previous = Array.Empty<byte>();
        feed.StatusChanged += status =>
        {
            tracker = new ChangeTracker(); // Start afresh after a reconnect.
            Print($"[{status}]");
        };
        feed.ReportReceived += (report, state) =>
        {
            if (mode == MonitorMode.Events)
                foreach (var change in tracker.Update(state)) Print(change);
            else if (!report.AsSpan().SequenceEqual(previous))
            {
                Print(BitConverter.ToString(report));
                previous = report;
            }
        };

        void Print(string text) => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {feed.Unit,-8} {text}");
    }

    private static async Task DrawAsync(List<InputFeed> feeds, CancellationToken cancel)
    {
        Console.Clear();
        Console.CursorVisible = false;
        try
        {
            while (!cancel.IsCancellationRequested)
            {
                int width = Math.Max(1, Console.WindowWidth - 1), height = Math.Max(1, Console.WindowHeight - 1);
                var lines = feeds.SelectMany(Render).Append("Press Ctrl+C to stop.").Take(height).ToList();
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

    private static IEnumerable<string> Render(InputFeed feed)
    {
        yield return $"{feed.Unit.ToString().ToUpperInvariant()}  {feed.Status}, {feed.ReportCount} reports";
        if (feed.Latest is { } state)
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
        else if (feed.IsConnected) yield return "  Waiting for input. The X56 only reports changes, so move a control.";
        yield return "";
    }
}
