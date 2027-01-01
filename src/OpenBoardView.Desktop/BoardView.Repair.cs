using Avalonia.Media;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>Going back and forward through selections, and the check marks on parts.</summary>
public partial class BoardView
{
    private sealed record Selection(Component[] Parts, string[] Found, string? Net, Pin? Pin, string? CopperNet);

    private History<Selection> _history = NewHistory();

    private static History<Selection> NewHistory() => new((a, b) => a.Net == b.Net && a.Pin == b.Pin
        && a.Parts.SequenceEqual(b.Parts) && a.Found.SequenceEqual(b.Found));

    private Selection Current() => new([.. _parts], [.. _found], _net, _pin, _copperNet);

    private void Apply(Selection to)
    {
        _parts.Clear();
        _parts.AddRange(to.Parts);
        _found.Clear();
        _found.UnionWith(to.Found);
        (_net, _pin, _copperNet) = (to.Net, to.Pin, to.CopperNet);
    }

    public void Back() => Step(-1);
    public void Forward() => Step(1);

    private void Step(int step)
    {
        if (_board is null || !_history.TryMove(step, out var to)) return;
        Apply(to);

        // Bring what was selected back into view: the pin's part, else the last part, else the net.
        var part = _pin is not null ? _board.ComponentOf(_pin) : _parts.Count > 0 ? _parts[^1] : null;
        if (part is { IsTestPads: false }) Show(part.Part.Side, part.Bounds);
        else if (_net is not null && _board.Nets[_net].ToList() is { Count: > 0 } pins) ShowNet(pins);
        Report(part is { IsTestPads: false } ? part.Name : _net is not null ? $"Net {_net}" : "");
    }

    private IReadOnlyDictionary<string, PartMark> _marks = new Dictionary<string, PartMark>();
    public IReadOnlyDictionary<string, PartMark> Marks
    {
        get => _marks;
        set { _marks = value; InvalidateVisual(); }
    }

    private static readonly IPen CheckedPen = new Pen(Brushes.LimeGreen, 2);
    private static readonly IPen SuspectPen = new Pen(Brushes.Orange, 2);
    private static readonly IPen ReplacedPen = new Pen(Brushes.DeepSkyBlue, 2);

    private IReadOnlyDictionary<string, DiffKind> _differences = new Dictionary<string, DiffKind>();
    public IReadOnlyDictionary<string, DiffKind> Differences
    {
        get => _differences;
        set { _differences = value; InvalidateVisual(); }
    }

    private static readonly IPen AddedPen = new Pen(Brushes.Lime, 2, DashStyle.Dash);
    private static readonly IPen RemovedPen = new Pen(Brushes.Red, 2, DashStyle.Dash);
    private static readonly IPen ReconnectedPen = new Pen(Brushes.Yellow, 2, DashStyle.Dash);

    private void DrawMarks(DrawingContext context)
    {
        foreach (var (name, kind) in _differences)
        {
            if (_board!.FindComponent(name) is not { } part || !_view.Shows(part.Part.Side)) continue;
            var pen = kind == DiffKind.Added ? AddedPen : kind == DiffKind.Removed ? RemovedPen : ReconnectedPen;
            context.DrawRectangle(null, pen, ScreenBox(part).Inflate(6));
        }
        foreach (var (name, mark) in _marks)
        {
            if (_board!.FindComponent(name) is not { } part || !_view.Shows(part.Part.Side)) continue;
            var pen = mark == PartMark.Checked ? CheckedPen : mark == PartMark.Suspect ? SuspectPen : ReplacedPen;
            context.DrawRectangle(null, pen, ScreenBox(part).Inflate(3));
        }
    }
}
