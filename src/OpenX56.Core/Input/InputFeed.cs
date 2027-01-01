using System.ComponentModel;
using OpenX56.Core.Windows;

namespace OpenX56.Core.Input;

/// <summary>Reads live input from one half of the X56, reconnecting if it's unplugged.</summary>
public sealed class InputFeed(X56Unit unit)
{
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(1);
    private volatile ControllerState? _latest;
    private volatile string _status = "connecting";
    private volatile bool _isConnected;
    private int _reports;

    /// <summary>Raised on a background thread for every report.</summary>
    public event Action<byte[], ControllerState>? ReportReceived;

    /// <summary>Raised on a background thread.</summary>
    public event Action<string>? StatusChanged;

    public X56Unit Unit => unit;

    /// <summary>The last known state, or null if nothing has arrived since connecting.</summary>
    public ControllerState? Latest => _latest;

    public string Status => _status;
    public bool IsConnected => _isConnected;

    /// <summary>The joystick, while connected through that driver. Otherwise null.</summary>
    public HidInterface? Driver { get; private set; }
    public bool WasConnected { get; private set; }
    public int ReportCount => Volatile.Read(ref _reports);

    public async Task RunAsync(CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            try
            {
                var device = HidDevice.FindX56().FirstOrDefault(d => d.Unit == unit && d.IsJoystick);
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
        _isConnected = true;
        Driver = device.IsDriver ? device : null;
        SetStatus("connected");
        try
        {
            var layout = ReportLayout.For(unit);
            var buffer = new byte[device.InputReportLength];
            while (true)
            {
                var length = await stream.ReadAsync(buffer, cancel);
                if (length == 0) throw new IOException("disconnected");
                var report = device.IsDriver ? layout.FromDriver(buffer.AsSpan(0, length)) : buffer[..length];
                var state = layout.Decode(report);
                _latest = state;
                Interlocked.Increment(ref _reports);
                ReportReceived?.Invoke(report, state);
            }
        }
        finally
        {
            // Old positions would be misleading once the device is gone.
            _isConnected = false;
            if (!cancel.IsCancellationRequested) _latest = null;
        }
    }

    private void SetStatus(string status)
    {
        if (status == _status) return;
        _status = status;
        StatusChanged?.Invoke(status);
    }
}
