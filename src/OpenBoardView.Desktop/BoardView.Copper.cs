using Avalonia;
using Avalonia.Media;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>Traces and vias. Ported in part from udaravima/OpenBoardView (see NOTICE.md).</summary>
public sealed partial class BoardView
{
    /// <summary>The side of the squares traces are sorted into, in mil, so that those off screen are skipped.</summary>
    private const int Tile = 1000;

    private static readonly Color TopCopper = Color.FromArgb(0x99, 0xe0, 0x66, 0x44);
    private static readonly Color BottomCopper = Color.FromArgb(0x99, 0x44, 0x88, 0xe0);
    private static readonly Color[] InnerCopper =
    [
        Color.FromArgb(0x99, 0x66, 0xc8, 0x44), Color.FromArgb(0x99, 0x44, 0xc8, 0xc8),
        Color.FromArgb(0x99, 0xe0, 0xb8, 0x44), Color.FromArgb(0x99, 0xc8, 0x66, 0xc8),
        Color.FromArgb(0x99, 0x44, 0xc8, 0x88), Color.FromArgb(0x99, 0xb8, 0x88, 0xe0),
    ];
    private static readonly Color ViaColor = Color.FromArgb(0xaa, 0xbb, 0xbb, 0xbb);

    private sealed record Batch(Rect Area, double Width, StreamGeometry Lines);

    /// <summary>Built once per layer, in board coordinates.</summary>
    private readonly Dictionary<int, List<Batch>> _copper = [];
    /// <summary>Layers switched away from how they start: outer ones on, inner ones off.</summary>
    private readonly HashSet<int> _toggled = [];
    private string? _copperNet;
    private bool _showTraces = true, _showVias = true;

    public bool ShowTraces { get => _showTraces; set { _showTraces = value; InvalidateVisual(); } }
    public bool ShowVias { get => _showVias; set { _showVias = value; InvalidateVisual(); } }

    public bool LayerOn(int layer) => (_board!.Layers[layer].Side != Side.Both) != _toggled.Contains(layer);

    public void SetLayer(int layer, bool on)
    {
        if (LayerOn(layer) != on && !_toggled.Remove(layer)) _toggled.Add(layer);
        InvalidateVisual();
    }

    public Color LayerColor(int layer)
    {
        var side = _board!.Layers[layer].Side;
        if (side == Side.Top) return TopCopper;
        if (side == Side.Bottom) return BottomCopper;
        return InnerCopper[_board.Layers.Take(layer).Count(l => l.Side == Side.Both) % InnerCopper.Length];
    }

    /// <summary>An outer layer is only seen from its own side.</summary>
    private bool LayerShown(int layer) =>
        _showTraces && LayerOn(layer) && (_board!.Layers[layer].Side == Side.Both || _view.Shows(_board.Layers[layer].Side));

    private List<Batch> Batches(int layer)
    {
        if (_copper.TryGetValue(layer, out var batches)) return batches;
        batches = _board!.Traces
            .Where(t => t.Layer == layer)
            .GroupBy(t => (X: t.From.X / Tile, Y: t.From.Y / Tile, t.Width))
            .Select(group =>
            {
                var lines = new StreamGeometry();
                using (var path = lines.Open())
                    foreach (var t in group)
                    {
                        path.BeginFigure(new Point(t.From.X, t.From.Y), false);
                        path.LineTo(new Point(t.To.X, t.To.Y));
                        path.EndFigure(false);
                    }
                double left = group.Min(t => Math.Min(t.From.X, t.To.X)), right = group.Max(t => Math.Max(t.From.X, t.To.X));
                double low = group.Min(t => Math.Min(t.From.Y, t.To.Y)), high = group.Max(t => Math.Max(t.From.Y, t.To.Y));
                var area = new Rect(left, low, right - left, high - low).Inflate(group.Key.Width);
                return new Batch(area, group.Key.Width, lines);
            })
            .ToList();
        return _copper[layer] = batches;
    }

    private void DrawCopper(DrawingContext context, Rect visible)
    {
        if (_board is null) return;
        var picked = _net is not null || _found.Count > 0;
        bool Picked(string net) =>
            net.Length > 0 && (net.Equals(_net, StringComparison.OrdinalIgnoreCase) || _found.Contains(net));

        if (_showTraces && _board.Traces.Count > 0)
        {
            // The part of the board on screen, to skip what is outside it.
            var a = _view.ToBoard(visible.Left, visible.Top);
            var b = _view.ToBoard(visible.Right, visible.Bottom);
            var seen = new Rect(new Point(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)),
                new Point(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
            Point origin = Screen(0, 0), x = Screen(Tile, 0), y = Screen(0, Tile);
            var toScreen = new Matrix((x.X - origin.X) / Tile, (x.Y - origin.Y) / Tile,
                (y.X - origin.X) / Tile, (y.Y - origin.Y) / Tile, origin.X, origin.Y);

            // Inner layers first, so that the outer one lies on top.
            var order = Enumerable.Range(0, _board.Layers.Count).Where(LayerShown)
                .OrderBy(i => _board.Layers[i].Side == Side.Both ? 0 : 1);
            using (context.PushOpacity(picked ? 0.35 : 1))
            using (context.PushTransform(toScreen))
                foreach (var layer in order)
                {
                    var brush = new SolidColorBrush(LayerColor(layer));
                    foreach (var batch in Batches(layer))
                        if (batch.Area.Intersects(seen))
                            context.DrawGeometry(null,
                                new Pen(brush, Math.Max(batch.Width, 1 / _view.Scale), lineCap: PenLineCap.Round),
                                batch.Lines);
                }

            // The selected net is followed through every layer.
            if (picked)
            {
                var pens = new Dictionary<(int, double), Pen>();
                var names = _net is null ? _found.AsEnumerable() : _found.Append(_net).Distinct(StringComparer.OrdinalIgnoreCase);
                foreach (var trace in names.SelectMany(n => _board.TraceNets[n]))
                {
                    Point from = Screen(trace.From.X, trace.From.Y), to = Screen(trace.To.X, trace.To.Y);
                    var box = new Rect(new Point(Math.Min(from.X, to.X), Math.Min(from.Y, to.Y)),
                        new Point(Math.Max(from.X, to.X), Math.Max(from.Y, to.Y)));
                    if (!box.Inflate(1).Intersects(visible)) continue;
                    if (!pens.TryGetValue((trace.Layer, trace.Width), out var pen))
                    {
                        var color = LayerColor(trace.Layer);
                        pens[(trace.Layer, trace.Width)] = pen = new Pen(
                            new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B)),
                            Math.Max(2, trace.Width * _view.Scale), lineCap: PenLineCap.Round);
                    }
                    context.DrawLine(pen, from, to);
                }
            }
        }

        if (!_showVias) return;
        var plain = new Pen(new SolidColorBrush(ViaColor, picked ? 0.35 : 1), 1);
        var lit = new SolidColorBrush(ViaColor);
        foreach (var via in _board.Vias)
        {
            var on = picked && Picked(via.Net);
            var radius = via.Radius * _view.Scale;
            // Too small to make out, unless it is part of what was picked.
            if (radius < 1.5 && !on) continue;
            var at = Screen(via.At.X, via.At.Y);
            if (!visible.Contains(at)) continue;
            radius = Math.Max(radius, 2.5);
            context.DrawEllipse(on ? lit : null, plain, at, radius, radius);
        }
    }

    /// <summary>The net of the trace or via under the pointer, among those on screen.</summary>
    private string? CopperAt(Point at)
    {
        var (x, y) = _view.ToBoard(at.X, at.Y);
        return _board?.CopperNetAt(x, y, 4 / _view.Scale, LayerShown, _showVias);
    }
}
