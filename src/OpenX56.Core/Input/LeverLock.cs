namespace OpenX56.Core.Input;

public enum LockState { Unknown, Locked, Separate }

/// <summary>
/// Works out whether the throttle's levers are locked together. The throttle doesn't report its lock, but in
/// recordings of one throttle (revision 0015) both levers gave exactly the same number at every step while
/// locked. Unlocked, each has its own sensor, so matching exactly at many positions in a row is very unlikely.
/// </summary>
public sealed class LeverLock
{
    /// <summary>How many different positions must match in a row.</summary>
    public const int PositionsNeeded = 10;

    /// <summary>A smaller gap was once seen while the levers rested at the end of their travel, so it proves nothing.</summary>
    public const int ClearGap = 10;

    private readonly HashSet<int> _matched = [];

    public LockState State { get; private set; }

    /// <param name="maximum">The levers' highest position. Both ends are ignored, since unlocked levers can rest there together.</param>
    public LockState Update(int left, int right, int maximum)
    {
        if (left != right)
        {
            _matched.Clear();
            if (Math.Abs(left - right) > ClearGap) State = LockState.Separate;
            else if (State == LockState.Locked) State = LockState.Unknown;
        }
        else if (left > 0 && left < maximum && _matched.Count < PositionsNeeded && _matched.Add(left) && _matched.Count == PositionsNeeded)
        {
            State = LockState.Locked;
        }
        return State;
    }

    public void Reset()
    {
        _matched.Clear();
        State = LockState.Unknown;
    }
}
