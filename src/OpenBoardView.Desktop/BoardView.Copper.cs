using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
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

    /// <summary>Built once per layer and level of detail, in board coordinates.</summary>
    private readonly Dictionary<(int Layer, int Cell), List<Batch>> _copper = [];

    /// <summary>The copper as last drawn sharp, stretched to follow the view while it moves.</summary>
    private sealed class CopperCache
    {
        public RenderTargetBitmap? Picture;
        public (Board?, string, bool, Size, double) Key;
        public Matrix Drawn, Last;
        public DispatcherTimer? Settle;
        public bool Settled;
    }

    /// <summary>One for the whole view or the left half, and one for the right half.</summary>
    private readonly CopperCache[] _caches = [new(), new()];
    /// <summary>Layers switched by hand. The others follow the side being viewed: its outer layer only.</summary>
    private readonly Dictionary<int, bool> _chosen = [];
    private List<(Rect Area, double Radius, StreamGeometry Rings)>? _viaBatches;
    private ILookup<string, Via>? _viaNets;
    private string? _copperNet;
    private bool _showTraces = true, _showVias = true, _showAreas = true;
    private readonly Dictionary<int, List<(Rect Area, StreamGeometry Shape, string Net)>> _areas = [];

    public bool ShowAreas { get => _showAreas; set { _showAreas = value; InvalidateVisual(); } }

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
        _board!.Layers[layer].Side == Side.Both ? 1 : _view.Faces(_board.Layers[layer].Side) ? 2 : 0;

    private List<Batch> Batches(int layer, int cell)
    {
        if (_copper.TryGetValue((layer, cell), out var batches)) return batches;
        batches = _board!.Traces
            .Where(t => t.Layer == layer)
            // Widths thinner than a cell are all drawn as hairlines, so they go together.
            .GroupBy(t => (X: t.From.X / Tile, Y: t.From.Y / Tile, Width: t.Width < cell ? 0 : t.Width))
            .Select(group =>
            {
                var kept = TraceDetail.Simplify(group, cell).ToList();
                var lines = new StreamGeometry();
                using (var path = lines.Open())
                    foreach (var (from, to) in kept)
                    {
                        path.BeginFigure(new Point(from.X, from.Y), false);
                        path.LineTo(new Point(to.X, to.Y));
                        path.EndFigure(false);
                    }
                if (kept.Count == 0) return null;
                double left = kept.Min(l => Math.Min(l.From.X, l.To.X)), right = kept.Max(l => Math.Max(l.From.X, l.To.X));
                double low = kept.Min(l => Math.Min(l.From.Y, l.To.Y)), high = kept.Max(l => Math.Max(l.From.Y, l.To.Y));
                var area = new Rect(left, low, right - left, high - low).Inflate(Math.Max(group.Key.Width, cell));
                return new Batch(area, group.Key.Width, lines);
            })
            .OfType<Batch>()
            .ToList();
        return _copper[(layer, cell)] = batches;
    }

    private List<(Rect Area, StreamGeometry Shape, string Net)> Areas(int layer)
    {
        if (_areas.TryGetValue(layer, out var shapes)) return shapes;
        shapes = _board!.Areas.Where(a => a.Layer == layer).Select(a =>
        {
            var shape = new StreamGeometry();
            using (var path = shape.Open())
            {
                path.BeginFigure(new Point(a.Points[0].X, a.Points[0].Y), true);
                foreach (var p in a.Points.Skip(1)) path.LineTo(new Point(p.X, p.Y));
                path.EndFigure(true);
            }
            var box = Core.Bounds.Of(a.Points.ToList());
            return (new Rect(box.Left, box.Bottom, box.Width, box.Height), shape, a.Net);
        }).ToList();
        return _areas[layer] = shapes;
    }

    private Rect BoardArea(Rect screen)
    {
        var a = _view.ToBoard(screen.Left, screen.Top);
        var b = _view.ToBoard(screen.Right, screen.Bottom);
        return new Rect(new Point(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)),
            new Point(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
    }

    private Matrix CopperToScreen()
    {
        Point origin = Screen(0, 0), x = Screen(Tile, 0), y = Screen(0, Tile);
        return new Matrix((x.X - origin.X) / Tile, (x.Y - origin.Y) / Tile,
            (y.X - origin.X) / Tile, (y.Y - origin.Y) / Tile, origin.X, origin.Y);
    }

    private void DrawCopper(DrawingContext context, Rect visible)
    {
        if (_board is null) return;
        var traces = _showTraces && _board.Traces.Count > 0;
        var vias = _showVias && _board.Vias.Count > 0;
        var areas = _showAreas && _board.Areas.Count > 0;
        if (!traces && !vias && !areas) return;
        var picked = _net is not null || _found.Count > 0;

        var cache = _caches[_view.Left > 0 ? 1 : 0];
        var size = new Size(_view.Width, _view.Height);
        var left = _view.Left;
        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var layers = traces || areas
            ? Enumerable.Range(0, _board.Layers.Count).Where(LayerOn).OrderBy(Depth).ToList()
            : [];
        var key = (_board, $"{string.Join(',', layers)};{traces};{vias};{areas};{_view.BothSides}", _view.BottomSide, size, scaling);
        var toScreen = CopperToScreen();
        // Room around the window, so that a short pan does not show bare edges.
        double marginX = size.Width / 4, marginY = size.Height / 4;

        if (cache.Picture is null || key != cache.Key || cache.Settled && toScreen != cache.Drawn)
        {
            cache.Picture?.Dispose();
            var whole = new Size(size.Width + 2 * marginX, size.Height + 2 * marginY);
            cache.Picture = new RenderTargetBitmap(PixelSize.FromSize(whole, scaling), new Vector(96 * scaling, 96 * scaling));
            using (var into = cache.Picture.CreateDrawingContext())
            using (into.PushTransform(Matrix.CreateTranslation(marginX - left, marginY)))
                DrawAllCopper(into, new Rect(new Point(left, 0), size).Inflate(new Thickness(marginX, marginY)), layers, vias, scaling);
            (cache.Key, cache.Drawn) = (key, toScreen);
            cache.Settle?.Stop();
        }
        else if (toScreen != cache.Last && toScreen != cache.Drawn)
        {
            // Still moving: wait until it stops before drawing sharp again.
            if (cache.Settle is null)
            {
                cache.Settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                cache.Settle.Tick += (_, _) =>
                {
                    cache.Settle.Stop();
                    cache.Settled = true;
                    InvalidateVisual();
                };
            }
            cache.Settle.Stop();
            cache.Settle.Start();
        }
        (cache.Last, cache.Settled) = (toScreen, false);

        using (context.PushOpacity(picked ? 0.35 : 1))
        using (context.PushTransform(cache.Drawn.Invert() * toScreen))
            // The part to draw is counted in the picture's own pixels, of which a dense screen has several to a unit.
            context.DrawImage(cache.Picture,
                new Rect(0, 0, cache.Picture.PixelSize.Width, cache.Picture.PixelSize.Height),
                new Rect(left - marginX, -marginY, size.Width + 2 * marginX, size.Height + 2 * marginY));

        if (picked) DrawPickedCopper(context, visible, traces, vias);
    }

    private void DrawAllCopper(DrawingContext context, Rect area, List<int> layers, bool vias, double scaling)
    {
        var seen = BoardArea(area);
        // The largest power of two of mil that is no bigger than a pixel.
        var pixel = 1 / (_view.Scale * scaling);
        var cell = pixel < 2 ? 1 : 1 << (int)Math.Log2(pixel);

        using (context.PushTransform(CopperToScreen()))
            foreach (var layer in layers)
            {
                var brush = new SolidColorBrush(LayerColor(layer));
                if (_showAreas)
                {
                    var color = LayerColor(layer);
                    var fill = new SolidColorBrush(Color.FromArgb(0x55, color.R, color.G, color.B));
                    foreach (var (bounds, shape, _) in Areas(layer))
                        if (bounds.Intersects(seen)) context.DrawGeometry(fill, null, shape);
                }
                if (!_showTraces) continue;
                foreach (var batch in Batches(layer, cell))
                    if (batch.Area.Intersects(seen))
                        // Round ends cost more to draw and cannot be seen on thin lines.
                        context.DrawGeometry(null,
                            new Pen(brush, Math.Max(batch.Width, 1 / _view.Scale),
                                lineCap: batch.Width * _view.Scale < 3 ? PenLineCap.Flat : PenLineCap.Round),
                            batch.Lines);
            }

        if (vias) DrawVias(context, seen);
    }

    /// <summary>The selected net is followed through every layer. Drawn live and in full detail.</summary>
    private void DrawPickedCopper(DrawingContext context, Rect visible, bool traces, bool vias)
    {
        var names = (_net is null ? _found.AsEnumerable() : _found.Append(_net).Distinct(StringComparer.OrdinalIgnoreCase))
            .Where(n => n.Length > 0).ToList();
        if (traces)
        {
            var pens = new Dictionary<(int, double), Pen>();
            foreach (var trace in names.SelectMany(n => _board!.TraceNets[n]))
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
        if (_showAreas && _board!.Areas.Count > 0)
            using (context.PushTransform(CopperToScreen()))
                for (var layer = 0; layer < _board.Layers.Count; layer++)
                {
                    if (!LayerOn(layer)) continue;
                    var color = LayerColor(layer);
                    var fill = new SolidColorBrush(Color.FromArgb(0x99, color.R, color.G, color.B));
                    foreach (var (_, shape, net) in Areas(layer))
                        if (names.Contains(net, StringComparer.OrdinalIgnoreCase)) context.DrawGeometry(fill, null, shape);
                }
        if (!vias) return;
        _viaNets ??= _board!.Vias.ToLookup(v => v.Net, StringComparer.OrdinalIgnoreCase);
        var lit = new SolidColorBrush(ViaColor);
        foreach (var via in names.SelectMany(n => _viaNets[n]))
        {
            var at = Screen(via.At.X, via.At.Y);
            var radius = Math.Max(via.Radius * _view.Scale, 2.5);
            if (visible.Contains(at)) context.DrawEllipse(lit, null, at, radius, radius);
        }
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

    private void DrawVias(DrawingContext context, Rect seen)
    {
        var plain = new Pen(new SolidColorBrush(ViaColor), 1 / _view.Scale);
        using (context.PushTransform(CopperToScreen()))
            foreach (var (area, radius, rings) in ViaBatches())
                // Too small to make out when zoomed far out.
                if (radius * _view.Scale >= 1.5 && area.Intersects(seen))
                    context.DrawGeometry(null, plain, rings);
    }

    /// <summary>The net of the trace or via under the pointer, among those on screen.</summary>
    private string? CopperAt(Point at)
    {
        var (x, y) = _view.ToBoard(at.X, at.Y);
        return _board?.CopperNetAt(x, y, 4 / _view.Scale, LayerShown, _showVias);
    }
}
