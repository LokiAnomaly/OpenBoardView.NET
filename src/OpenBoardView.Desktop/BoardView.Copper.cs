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
    /// <summary>Layers switched by hand. The others follow the side being viewed: its outer layer only.</summary>
    private readonly Dictionary<int, bool> _chosen = [];
    private List<(Rect Area, double Radius, StreamGeometry Rings)>? _viaBatches;
    private ILookup<string, Via>? _viaNets;
    private string? _copperNet;
    private bool _showTraces = true, _showVias = true;

    public bool ShowTraces { get => _showTraces; set { _showTraces = value; InvalidateVisual(); } }
    public bool ShowVias { get => _showVias; set { _showVias = value; InvalidateVisual(); } }

    public bool LayerOn(int layer) => _chosen.TryGetValue(layer, out var on)
        ? on
        : _board!.Layers[layer].Side != Side.Both && _view.Shows(_board.Layers[layer].Side);

    public void SetLayer(int layer, bool on)
    {
        _chosen[layer] = on;
        InvalidateVisual();
    }

    /// <summary>Shows or hides every layer, or with null goes back to following the side being viewed.</summary>
    public void SetAllLayers(bool? on)
    {
        _chosen.Clear();
        if (on is { } value)
            for (var i = 0; i < _board?.Layers.Count; i++) _chosen[i] = value;
        InvalidateVisual();
    }

    public Color LayerColor(int layer)
    {
        var side = _board!.Layers[layer].Side;
        if (side == Side.Top) return TopCopper;
        if (side == Side.Bottom) return BottomCopper;
        return InnerCopper[_board.Layers.Take(layer).Count(l => l.Side == Side.Both) % InnerCopper.Length];
    }

    /// <summary>Any layer can be looked at from either side.</summary>
    private bool LayerShown(int layer) => _showTraces && LayerOn(layer);

    /// <summary>From the bottom of the pile: the outer layer facing away, the inner ones, the one facing us.</summary>
    private int Depth(int layer) =>
        _board!.Layers[layer].Side == Side.Both ? 1 : _view.Shows(_board.Layers[layer].Side) ? 2 : 0;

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

            var order = Enumerable.Range(0, _board.Layers.Count).Where(LayerShown).OrderBy(Depth);
            using (context.PushOpacity(picked ? 0.35 : 1))
            using (context.PushTransform(toScreen))
                foreach (var layer in order)
                {
                    var brush = new SolidColorBrush(LayerColor(layer));
                    foreach (var batch in Batches(layer))
                        if (batch.Area.Intersects(seen))
                            // Round ends cost more to draw and cannot be seen on thin lines.
                            context.DrawGeometry(null,
                                new Pen(brush, Math.Max(batch.Width, 1 / _view.Scale),
                                    lineCap: batch.Width * _view.Scale < 3 ? PenLineCap.Flat : PenLineCap.Round),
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

        if (_showVias && _board.Vias.Count > 0) DrawVias(context, visible, picked);
    }

    /// <summary>One shape per square and size of via, which is far cheaper than a call for each via.</summary>
    private List<(Rect Area, double Radius, StreamGeometry Rings)> ViaBatches() => _viaBatches ??= _board!.Vias
        .GroupBy(v => (X: v.At.X / Tile, Y: v.At.Y / Tile, v.Radius))
        .Select(group =>
        {
            var radius = group.Key.Radius;
            var size = new Size(radius, radius);
            var rings = new StreamGeometry();
            using (var path = rings.Open())
                foreach (var via in group)
                {
                    var left = new Point(via.At.X - radius, via.At.Y);
                    var right = new Point(via.At.X + radius, via.At.Y);
                    path.BeginFigure(left, false);
                    path.ArcTo(right, size, 0, false, SweepDirection.Clockwise);
                    path.ArcTo(left, size, 0, false, SweepDirection.Clockwise);
                    path.EndFigure(false);
                }
            var area = new Rect(group.Key.X * (double)Tile, group.Key.Y * (double)Tile, Tile, Tile).Inflate(radius);
            return (area, radius, rings);
        })
        .ToList();

    private void DrawVias(DrawingContext context, Rect visible, bool picked)
    {
        var a = _view.ToBoard(visible.Left, visible.Top);
        var b = _view.ToBoard(visible.Right, visible.Bottom);
        var seen = new Rect(new Point(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)),
            new Point(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
        Point origin = Screen(0, 0), x = Screen(Tile, 0), y = Screen(0, Tile);
        var toScreen = new Matrix((x.X - origin.X) / Tile, (x.Y - origin.Y) / Tile,
            (y.X - origin.X) / Tile, (y.Y - origin.Y) / Tile, origin.X, origin.Y);

        var plain = new Pen(new SolidColorBrush(ViaColor, picked ? 0.35 : 1), 1 / _view.Scale);
        using (context.PushTransform(toScreen))
            foreach (var (area, radius, rings) in ViaBatches())
                // Too small to make out when zoomed far out.
                if (radius * _view.Scale >= 1.5 && area.Intersects(seen))
                    context.DrawGeometry(null, plain, rings);

        if (!picked) return;
        _viaNets ??= _board!.Vias.ToLookup(v => v.Net, StringComparer.OrdinalIgnoreCase);
        var lit = new SolidColorBrush(ViaColor);
        var names = _net is null ? _found.AsEnumerable() : _found.Append(_net).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var via in names.Where(n => n.Length > 0).SelectMany(n => _viaNets[n]))
        {
            var at = Screen(via.At.X, via.At.Y);
            var radius = Math.Max(via.Radius * _view.Scale, 2.5);
            if (visible.Contains(at)) context.DrawEllipse(lit, null, at, radius, radius);
        }
    }

    /// <summary>The net of the trace or via under the pointer, among those on screen.</summary>
    private string? CopperAt(Point at)
    {
        var (x, y) = _view.ToBoard(at.X, at.Y);
        return _board?.CopperNetAt(x, y, 4 / _view.Scale, LayerShown, _showVias);
    }
}
