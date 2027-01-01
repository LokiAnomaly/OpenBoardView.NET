namespace OpenBoardView.Core;

/// <summary>Back and forward through states, as in a web browser.</summary>
public sealed class History<T>(Func<T, T, bool> same)
{
    private const int Kept = 100;
    private readonly List<T> _states = [];
    private int _at = -1;

    public void Clear() { _states.Clear(); _at = -1; }

    /// <summary>A new state drops everything that was ahead.</summary>
    public void Add(T state)
    {
        if (_at >= 0 && same(_states[_at], state)) return;
        _states.RemoveRange(_at + 1, _states.Count - _at - 1);
        _states.Add(state);
        if (_states.Count > Kept) _states.RemoveAt(0);
        _at = _states.Count - 1;
    }

    /// <param name="step">-1 goes back, 1 forward.</param>
    public bool TryMove(int step, out T state)
    {
        var to = _at + step;
        if (to < 0 || to >= _states.Count) { state = default!; return false; }
        state = _states[_at = to];
        return true;
    }
}
