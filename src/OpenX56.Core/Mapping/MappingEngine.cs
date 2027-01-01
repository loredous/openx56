using OpenX56.Core.Input;

namespace OpenX56.Core.Mapping;

/// <summary>How long a held key waits before it repeats, and the time between repeats.</summary>
public readonly record struct KeyRepeat(TimeSpan Delay, TimeSpan Interval);

/// <summary>
/// Turns the X56's reports into key presses. It decides what to press and when; <c>send</c> does the pressing, so
/// the same rules can be used some other way later. It can be called from any thread.
/// </summary>
public sealed class MappingEngine : IDisposable
{
    /// <summary>Long enough for games that check the keyboard once per frame.</summary>
    public static readonly TimeSpan TapLength = TimeSpan.FromMilliseconds(50);

    private readonly Func<OutputKey, bool, string?> _send;
    private readonly Action<TimeSpan, Action> _schedule;
    private readonly Func<KeyRepeat> _getRepeat;
    private readonly Lock _gate = new();
    private readonly Dictionary<X56Unit, IReadOnlySet<string>> _pressed = [];
    private readonly Dictionary<(X56Unit Unit, string Control), IReadOnlyList<OutputKey>> _holding = [];
    private readonly Dictionary<OutputKey, int> _down = [];
    private Dictionary<ModePosition, Dictionary<(X56Unit Unit, string Control), (IReadOnlyList<OutputKey> Keys, PressStyle Press)>> _byMode = [];
    private readonly HashSet<X56Unit> _leftToDriver = [];
    private ModePosition? _mode;
    private bool _isOn, _isPaused, _isDisposed;
    private int _taps; // Changes when everything is released, so that a tap which was waiting to finish does nothing.
    private OutputKey? _repeating;
    private int _repeats; // Changes when another key starts repeating or this one stops.
    private volatile string? _problem;

    /// <param name="send">Presses (true) or releases (false) a key, and returns a problem or null. Must not throw.</param>
    /// <param name="getRepeat">How fast held keys repeat.</param>
    /// <param name="schedule">Runs something later. Replaced in tests.</param>
    public MappingEngine(Func<OutputKey, bool, string?> send, Func<KeyRepeat> getRepeat, Action<TimeSpan, Action>? schedule = null) =>
        (_send, _getRepeat, _schedule) = (send, getRepeat, schedule ?? ((delay, action) => Task.Delay(delay).ContinueWith(_ => action(), TaskScheduler.Default)));

    /// <summary>Why the last key couldn't be sent, or null.</summary>
    public string? Problem => _problem;

    /// <summary>Off until the user turns it on.</summary>
    public bool IsOn { get { lock (_gate) return _isOn; } set => SetState(value, null); }

    /// <summary>True while OpenX56's own window is in front, so that mapped keys can't work its buttons.</summary>
    public bool IsPaused { get { lock (_gate) return _isPaused; } set => SetState(null, value); }

    /// <summary>Where the Mode switch is, or was before the throttle was unplugged. Null until the throttle reports it.</summary>
    public ModePosition? Mode { get { lock (_gate) return _mode; } }

    /// <summary>The position whose profile is used: M1 until the switch's own is known.</summary>
    public ModePosition ActiveMode => Mode ?? ModePosition.M1;

    /// <summary>Releases everything. Controls that are already on do nothing until they're used again.</summary>
    /// <param name="profiles">What each position of the Mode switch uses. A position that's left out presses nothing.</param>
    public void SetMappings(IReadOnlyDictionary<ModePosition, MappingProfile> profiles)
    {
        // Positions with the same profile share one table, so that turning between them doesn't let go of anything.
        var tables = profiles.Values.Distinct(ReferenceEqualityComparer.Instance).Cast<MappingProfile>().ToDictionary(p => p, p => ToTable(p.Mappings), (IEqualityComparer<MappingProfile>)ReferenceEqualityComparer.Instance);
        var next = profiles.ToDictionary(p => p.Key, p => tables[p.Value]);
        lock (_gate)
        {
            ReleaseAll();
            _byMode = next;
        }
    }

    /// <summary>Says whether the OpenX56 driver presses that half's keys, so that they aren't pressed twice.</summary>
    public void LeaveToDriver(X56Unit unit, bool isLeft)
    {
        lock (_gate)
        {
            if (!(isLeft ? _leftToDriver.Add(unit) : _leftToDriver.Remove(unit)) || !isLeft) return;
            foreach (var held in _holding.Keys.Where(k => k.Unit == unit).ToList()) Release(held);
        }
    }

    /// <param name="state">Null when that half was disconnected.</param>
    public void Update(X56Unit unit, ControllerState? state)
    {
        lock (_gate)
        {
            if (state is null)
            {
                _pressed.Remove(unit);
                foreach (var held in _holding.Keys.Where(k => k.Unit == unit).ToList()) Release(held);
                return;
            }

            if (ModeSwitch.Read(state) is { } mode) SetMode(mode);
            var now = MappableControls.Pressed(state);
            var isFirst = !_pressed.TryGetValue(unit, out var before);
            _pressed[unit] = now;
            // Switches can be on already when the X56 connects, and nobody has just used them.
            if (isFirst || before is null) return;
            foreach (var control in before.Except(now)) Release((unit, control));
            foreach (var control in now.Except(before)) Press((unit, control));
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _isDisposed = true;
            ReleaseAll();
        }
    }

    private static Dictionary<(X56Unit, string), (IReadOnlyList<OutputKey>, PressStyle)> ToTable(IEnumerable<ControlMapping> mappings) => mappings.ToDictionary(m => (m.Unit, m.Control),
        m => ((IReadOnlyList<OutputKey>)[.. m.Keys.Select(k => OutputKey.Find(k) ?? throw new ArgumentException($"There's no key named {k}."))], m.Press));

    private void SetMode(ModePosition mode)
    {
        var before = _byMode.GetValueOrDefault(_mode ?? ModePosition.M1);
        _mode = mode;
        if (_byMode.GetValueOrDefault(mode) != before) ReleaseAll();
    }

    private bool IsSending => _isOn && !_isPaused && !_isDisposed;

    private void SetState(bool? isOn, bool? isPaused)
    {
        lock (_gate)
        {
            (_isOn, _isPaused) = (isOn ?? _isOn, isPaused ?? _isPaused);
            if (isOn == true) _problem = null;
            if (!IsSending) ReleaseAll();
        }
    }

    private void Press((X56Unit Unit, string) control)
    {
        if (!IsSending || _leftToDriver.Contains(control.Unit) || !_byMode.TryGetValue(_mode ?? ModePosition.M1, out var mappings) || !mappings.TryGetValue(control, out var mapping)) return;
        foreach (var key in mapping.Keys) KeyDown(key);
        StopRepeating(); // As on a keyboard, only the key pressed last repeats.
        if (mapping.Press == PressStyle.Hold)
        {
            _holding[control] = mapping.Keys;
            if (mapping.Keys[^1] is { Mouse: null } last) StartRepeating(last);
            return;
        }
        var tap = _taps;
        _schedule(TapLength, () =>
        {
            lock (_gate)
            {
                if (tap == _taps) KeysUp(mapping.Keys);
            }
        });
    }

    private void Release((X56Unit, string) control)
    {
        if (_holding.Remove(control, out var keys)) KeysUp(keys);
    }

    // A real keyboard keeps sending a key that's held, and Windows doesn't do that for simulated ones.
    private void StartRepeating(OutputKey key)
    {
        var (delay, interval) = _getRepeat();
        var repeat = _repeats;
        _repeating = key;
        _schedule(delay, Again);

        void Again()
        {
            lock (_gate)
            {
                if (repeat != _repeats) return;
                Send(key, true);
                _schedule(interval, Again);
            }
        }
    }

    private void StopRepeating()
    {
        _repeats++;
        _repeating = null;
    }

    private void ReleaseAll()
    {
        StopRepeating();
        _taps++;
        _holding.Clear();
        foreach (var key in _down.Keys.Reverse().ToList()) Send(key, false);
        _down.Clear();
    }

    // Two controls can press the same key, so it goes up when the last of them lets go.
    private void KeyDown(OutputKey key)
    {
        var count = _down.GetValueOrDefault(key);
        _down[key] = count + 1;
        if (count == 0) Send(key, true);
    }

    private void KeysUp(IReadOnlyList<OutputKey> keys)
    {
        foreach (var key in keys.Reverse())
        {
            if (!_down.TryGetValue(key, out var count)) continue;
            if (count > 1) { _down[key] = count - 1; continue; }
            _down.Remove(key);
            if (key == _repeating) StopRepeating();
            Send(key, false);
        }
    }

    private void Send(OutputKey key, bool isDown)
    {
        if (_send(key, isDown) is { } problem) _problem = problem;
    }
}
