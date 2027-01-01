namespace OpenBoardView.Desktop;

/// <summary>What one board tab keeps while another is shown.</summary>
public sealed partial class BoardView
{
    public sealed class State
    {
        internal State(Action restore) => Restore = restore;
        internal Action Restore { get; }
    }

    public State SaveState()
    {
        var view = _view.Clone();
        var selection = Current();
        var history = _history;
        var layers = _chosen.ToArray();
        var needsFit = _needsFit;
        return new State(() =>
        {
            _view = view;
            _view.FlipVertically = _tuning.ChangeSideUpsideDown;
            _needsFit = needsFit;
            _history = history;
            _chosen.Clear();
            foreach (var (layer, on) in layers) _chosen[layer] = on;
            Apply(selection);
        });
    }

    /// <summary>Call after setting <see cref="Board"/> to the board the state was saved from.</summary>
    public void RestoreState(State state)
    {
        state.Restore();
        ForgetHover();
        SelectionChanged?.Invoke();
    }
}
