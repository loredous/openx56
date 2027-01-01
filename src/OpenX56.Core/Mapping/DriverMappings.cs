using System.ComponentModel;
using OpenX56.Core.Windows;

namespace OpenX56.Core.Mapping;

/// <summary>
/// Keeps the OpenX56 driver's mappings the same as the app's. The driver decides what to press by itself, so this only tells it when
/// something changes. Can be called from any thread.
/// </summary>
/// <param name="send">Gives the driver a table.</param>
/// <param name="readStatus">Asks the driver what it's doing.</param>
public sealed class DriverMappings(Action<HidInterface, byte[]> send, Func<HidInterface, DriverStatus> readStatus)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<X56Unit, HidInterface?> _connected = []; // Null for a half that uses Windows' own driver.
    private byte[] _table = DriverTable.Empty;
    private string? _tableProblem;
    private bool _isOn, _isPaused, _isClosed, _wasSet, _isOtherVersion;
    private volatile string? _sendProblem;

    /// <summary>
    /// Raised once if the driver was already pressing keys when the app found it, because it was left on. Can be on any thread.
    /// </summary>
    public event Action? WasAlreadyOn;

    public bool IsInUse { get { lock (_gate) return _connected.Values.Any(d => d is not null); } }

    /// <summary>Whether the driver presses this half's keys. It also hides the half's mapped buttons from games.</summary>
    public bool IsUsedBy(X56Unit unit) { lock (_gate) return _connected.GetValueOrDefault(unit) is not null; }

    /// <summary>Why keys may not work, or null.</summary>
    public string? Problem
    {
        get
        {
            lock (_gate)
            {
                if (_connected.Values.All(d => d is null)) return null;
                if ((_sendProblem ?? _tableProblem) is { } problem) return problem;
                var without = _connected.Where(c => c.Value is null).Select(c => c.Key.ToString().ToLowerInvariant()).ToList();
                return without.Count == 0 ? null
                    : $"The {without[0]} isn't using the OpenX56 driver, so the Mode switch may not work for both halves. Install the driver again.";
            }
        }
    }

    public bool IsOn
    {
        get { lock (_gate) return _isOn; }
        set { lock (_gate) { _wasSet = true; Change(ref _isOn, value); } }
    }

    /// <summary>True while OpenX56's own window is in front, as with <see cref="MappingEngine"/>.</summary>
    public bool IsPaused
    {
        get { lock (_gate) return _isPaused; }
        set { lock (_gate) Change(ref _isPaused, value); }
    }

    public void SetMappings(IReadOnlyDictionary<ModePosition, MappingProfile> profiles)
    {
        var (table, tooLong) = DriverTable.Build(profiles);
        lock (_gate)
        {
            _tableProblem = tooLong.Count == 0 ? null
                : $"The OpenX56 driver can press up to {DriverTable.MaxKeys} keys for a control, so it leaves out {string.Join(" and ", tooLong)}.";
            if (table.AsSpan().SequenceEqual(_table)) return; // Sending it again would let go of every key.
            _table = table;
            if (IsSending) Send();
        }
    }

    /// <param name="driver">The driver's interface, or null when that half uses Windows' own driver.</param>
    public void Connect(X56Unit unit, HidInterface? driver)
    {
        var wasAlreadyOn = false;
        lock (_gate)
        {
            _connected[unit] = driver;
            if (driver is null || _isClosed) return;
            try
            {
                var status = readStatus(driver);
                _isOtherVersion = status.TableVersion != DriverTable.Version;
                if (_isOtherVersion)
                {
                    _sendProblem = "The OpenX56 driver is a different version from this app. Install the ones from the same release.";
                    return;
                }
                if (status.Entries > 0 && !_wasSet) _isOn = _wasSet = wasAlreadyOn = true;
            }
            catch (Exception e) when (e is IOException or Win32Exception)
            {
                _sendProblem = $"The OpenX56 driver didn't answer. {e.Message}";
                return;
            }
            Send();
        }
        if (wasAlreadyOn) WasAlreadyOn?.Invoke();
    }

    public void Disconnect(X56Unit unit)
    {
        lock (_gate) _connected.Remove(unit);
    }

    /// <summary>Leaves the driver pressing keys if mapping is on, because it doesn't need the app for that.</summary>
    public void Close()
    {
        lock (_gate)
        {
            if (_isClosed) return;
            Change(ref _isPaused, false);
            _isClosed = true;
        }
    }

    private bool IsSending => _isOn && !_isPaused;

    private void Change(ref bool field, bool value)
    {
        var before = IsSending;
        field = value;
        if (IsSending != before) Send();
    }

    // Both halves share one table inside the driver, so it's enough to give it to either.
    private void Send()
    {
        if (_isClosed || _isOtherVersion || _connected.Values.FirstOrDefault(d => d is not null) is not { } driver) return;
        try
        {
            send(driver, IsSending ? _table : DriverTable.Empty);
            _sendProblem = null;
        }
        catch (Exception e) when (e is IOException or Win32Exception)
        {
            _sendProblem = $"The OpenX56 driver couldn't be given the mappings. {e.Message}";
        }
    }
}
