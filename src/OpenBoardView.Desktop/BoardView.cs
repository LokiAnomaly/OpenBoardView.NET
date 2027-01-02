using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>Draws a board and handles pan, zoom and selection. Colours follow the original's dark scheme.</summary>
public sealed partial class BoardView : Control
{
    private IBrush Background = null!;
    private IBrush BoardFill = null!;
    private IBrush PartFill = null!;
    private IBrush FoundFill = null!;
    private IBrush FoundLabel = null!;
    private IBrush FoundText = null!;
    private IPen HullPen = null!;
    private IPen GroundPen = null!;
    private IBrush PartText = null!;
    private IBrush TestPad = null!;
    private IBrush SameNet = null!;
    private IBrush Selected = null!;
    private IBrush PinOne = null!;
    private IBrush PinText = null!;
    private IBrush SameNetText = null!;
    private IBrush SelectedText = null!;
    private IBrush PinTextBack = null!;
    private IBrush TipBack = null!;
    private IBrush TipText = null!;
    private IPen TestPadPen = null!;
    private IPen HaloPen = null!;
    private IPen OutlinePen = null!;
    private IPen PartPen = null!;
    private IPen FoundPen = null!;
    private IPen PinPen = null!;
    private IPen UnconnectedPen = null!;
    private IPen DimPinPen = null!;
    private IPen DimUnconnectedPen = null!;
    private IPen WebPen = null!;
    private IPen OtherWebPen = null!;
    private IPen BoardFillPen = null!;
    private IBrush NoteBox = null!;
    private IPen NotePen = null!;

    private (BackgroundImage Place, Bitmap? Picture) _top = (new(), null), _bottom = (new(), null);
    private bool _showImages = true;

    private IReadOnlyDictionary<string, uint> _colors = BoardColors.For(light: false);
    private Tuning _tuning = new();
    private Typeface _face = Typeface.Default;

    public Tuning Tuning
    {
        get => _tuning;
        set
        {
            _tuning = value;
            _view.FlipVertically = value.ChangeSideUpsideDown;
            _face = FontFinder.Find(value.FontName) is { } family ? new Typeface(family) : Typeface.Default;
            RenderOptions.SetEdgeMode(this, value.SlowCpu ? EdgeMode.Aliased : EdgeMode.Unspecified);
            SetColors(_colors); // also the widths of the lines, and the labels in the old font
        }
    }

    public void SetColors(IReadOnlyDictionary<string, uint> colors)
    {
        _colors = colors;
        Color Of(string name, double opacity = 1)
        {
            var c = colors[name];
            return Color.FromArgb((byte)((c & 0xff) * opacity), (byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8));
        }
        IBrush Fill(string name) => new SolidColorBrush(Of(name));
        IPen Line(string name, double width = 1, double opacity = 1) =>
            new Pen(new SolidColorBrush(Of(name, opacity)), width);

        (Background, BoardFill, PartFill) = (Fill("backgroundColor"), Fill("boardFillColor"), Fill("partFillColor"));
        (FoundFill, FoundLabel, FoundText) = (Fill("partHighlightedFillColor"),
            Fill("partHighlightedTextBackgroundColor"), Fill("partHighlightedTextColor"));
        (PartText, TestPad) = (Fill("partTextColor"), Fill("pinTestPadFillColor"));
        (GroundPen, SameNet, NoteBox) = (Line("pinGroundColor"), Fill("pinSameNetFillColor"), Fill("annotationBoxColor"));
        (OutlinePen, HullPen, PartPen) = (Line("boardOutlineColor", 1.5), Line("partHullColor"), Line("partOutlineColor"));
        (FoundPen, WebPen) = (Line("partHighlightedColor", 2), Line("pinNetWebColor", _tuning.NetWebThickness));
        (OtherWebPen, BoardFillPen) = (Line("pinNetWebOSColor", _tuning.NetWebThickness), Line("boardFillColor"));
        (Selected, PinOne, PinTextBack) = (Fill("pinSelectedFillColor"), Fill("pinA1PadColor"), Fill("pinTextBackgroundColor"));
        (PinText, SameNetText, SelectedText) =
            (Fill("pinDefaultTextColor"), Fill("pinSameNetTextColor"), Fill("pinSelectedTextColor"));
        (TipBack, TipText) = (Fill("annotationPopupBackgroundColor"), Fill("annotationPopupTextColor"));
        (TestPadPen, HaloPen) = (Line("pinTestPadColor"), Line("pinHaloColor", _tuning.HaloThickness));
        _labels.Clear();
        (PinPen, UnconnectedPen) = (Line("pinDefaultColor"), Line("pinNotConnectedColor"));
        (DimPinPen, DimUnconnectedPen) = (Line("pinDefaultColor", 1, 0.3), Line("pinNotConnectedColor", 1, 0.3));
        NotePen = Line("annotationStalkColor");
        InvalidateVisual();
    }

    public void SetImages(BackgroundImage top, Bitmap? topPicture, BackgroundImage bottom, Bitmap? bottomPicture)
    {
        (_top, _bottom) = ((top, topPicture), (bottom, bottomPicture));
        InvalidateVisual();
    }

    public bool ShowImages
    {
        get => _showImages;
        set { _showImages = value; InvalidateVisual(); }
    }

    private ViewTransform _view = new();
    /// <summary>Highlighted parts, the latest last.</summary>
    private readonly List<Component> _parts = [];
    private readonly Dictionary<(string Text, IBrush Brush), FormattedText> _labels = [];
    private IReadOnlyList<Annotation> _notes = [];
    private Board? _board;
    private Pin? _pin, _hoverPin;
    /// <summary>Nets picked out by a search, beside the selected one.</summary>
    private readonly HashSet<string> _found = new(StringComparer.OrdinalIgnoreCase);
    private Point? _pointer;
    private Component? _hoverPart;
    private Annotation? _hoverNote;
    private string? _net;
    private Point _pressed, _last;
    private bool _dragging, _needsFit;
    private bool _showPins = true, _showPinNames = true, _showPartNames = true, _showNetWeb, _showNotes = true,
        _fillParts = true, _fillBoard = true;

    public BoardView()
    {
        ClipToBounds = true;
        Focusable = true;
        SetColors(_colors);
        _view.FlipVertically = _tuning.ChangeSideUpsideDown;
    }

    /// <summary>A line describing the selection.</summary>
    public event Action<string>? Status;

    /// <summary>The selected parts, pin or net changed.</summary>
    public event Action? SelectionChanged;

    /// <summary>A note was clicked, or a place was right-clicked to add one.</summary>
    public event Action<NoteTarget>? NoteRequested;

    public IReadOnlyList<Annotation> Notes
    {
        get => _notes;
        set { _notes = value; _hoverNote = null; InvalidateVisual(); }
    }

    public bool ShowPins { get => _showPins; set { _showPins = value; InvalidateVisual(); } }
    public bool ShowPinNames { get => _showPinNames; set { _showPinNames = value; InvalidateVisual(); } }
    public bool ShowPartNames { get => _showPartNames; set { _showPartNames = value; InvalidateVisual(); } }
    private bool _highlightNames;
    /// <summary>Every part's name on the highlight colour, also where it would otherwise be too small to show.</summary>
    public bool HighlightPartNames { get => _highlightNames; set { _highlightNames = value; InvalidateVisual(); } }
    public bool ShowNetWeb { get => _showNetWeb; set { _showNetWeb = value; InvalidateVisual(); } }
    public bool ShowNotes { get => _showNotes; set { _showNotes = value; InvalidateVisual(); } }
    public bool FillParts { get => _fillParts; set { _fillParts = value; InvalidateVisual(); } }
    public bool FillBoard { get => _fillBoard; set { _fillBoard = value; InvalidateVisual(); } }

    private bool _codeOnBoard;
    /// <summary>Put the manufacturer's code under a selected part's name, for when the info panel is away.</summary>
    public bool ShowCodeOnBoard { get => _codeOnBoard; set { _codeOnBoard = value; InvalidateVisual(); } }

    /// <summary>Selecting a net brings all of it into view.</summary>
    public bool ZoomOnNet { get; set; } = true;

    /// <summary>Selecting a net also highlights the parts on it.</summary>
    public bool PartsOnNet { get; set; } = true;

    public bool HasDrawn { get; private set; }

    /// <summary>The board position under the pointer, or null when it is not over a board.</summary>
    public event Action<(double X, double Y)?>? CursorMoved;

    private double _textSize = 14;

    /// <summary>The size of the hover details and the selected part's name. Pin and part names fit their shapes.</summary>
    public double TextSize { get => _textSize; set { _textSize = value; InvalidateVisual(); } }

    public IReadOnlyList<Component> SelectedParts => _parts;
    public Pin? SelectedPin => _pin;
    public string? SelectedNet => _net;
    /// <summary>What to look up in the PDF: the part picked last, or the net. A test pad stands for its net.</summary>
    public string? SelectedName => _parts.Count > 0 && !(_pin is not null && _board!.ComponentOf(_pin).IsTestPads)
        && !(_pin is null && _net is not null && _net == _copperNet)
        ? _parts[^1].Name
        : _net ?? (_found.Count == 1 ? _found.First() : null);

    public Board? Board
    {
        get => _board;
        set
        {
            _parts.Clear();
            _found.Clear();
            _labels.Clear();
            _copper.Clear();
            _shapes.Clear();
            _areas.Clear();
            foreach (var cache in _caches)
            {
                cache.Picture?.Dispose();
                cache.Picture = null;
            }
            _chosen.Clear();
            _viaBatches = null;
            _viaNets = null;
            _copperNet = null;
            (_board, _net, _pin, _hoverPin, _hoverPart, _hoverNote, _notes, _needsFit, HasDrawn) =
                (value, null, null, null, null, null, [], true, false);
            if (value is { ShowAllLayers: true })
                for (var i = 0; i < value.Layers.Count; i++) _chosen[i] = true;
            _history = NewHistory();
            _history.Add(Current());
            (_from, _to) = (null, null);
            SelectionChanged?.Invoke();
            InvalidateVisual();
        }
    }

    public void Fit() { _needsFit = true; InvalidateVisual(); }

    /// <summary>Top side, neither turned nor mirrored, and fitted to the window.</summary>
    public void ResetOrientation()
    {
        _view = _view.Upright();
        _needsFit = true;
        ForgetHover();
    }
    /// <param name="shift">Does the opposite of the "flip around the pointer" setting.</param>
    public void Flip(bool shift = false)
    {
        if (_view.SideBySide) return; // both are on screen already
        if (_tuning.FlipAroundPointer ^ shift && _pointer is { } at) _view.FlipAround(at.X, at.Y);
        else _view.Flip();
        ForgetHover();
    }
    public bool BottomSide => _view.BottomSide;

    /// <summary>Raised whenever the side shown may have changed.</summary>
    public event Action? SideChanged;

    /// <summary>Top and bottom drawn together, the far side faintly.</summary>
    public bool BothSides
    {
        get => _view.BothSides;
        set { _view.BothSides = value; _view.SideBySide &= !value; ForgetHover(); }
    }

    /// <summary>Top and bottom next to each other. The board is fitted again, as the room for it changes.</summary>
    public bool SideBySide
    {
        get => _view.SideBySide;
        set
        {
            if (value == _view.SideBySide) return;
            _view.SideBySide = value;
            _view.BothSides &= !value;
            _needsFit = true;
            ForgetHover();
        }
    }

    /// <summary>Looks something up in the half of the view that a point is in.</summary>
    private T At<T>(Point at, Func<T> read)
    {
        var whole = _view;
        _view = whole.At(at.X);
        try { return read(); }
        finally { _view = whole; }
    }

    private const double FarSide = 0.4;

    /// <summary>Turns the board to the given side alone, if it is not showing already.</summary>
    public void ShowSide(Side side)
    {
        _view.BothSides = false;
        SideBySide = false;
        if (!_view.Faces(side)) _view.Flip();
        ForgetHover();
    }

    public void Rotate(int quarterTurns = 1) { _view.Rotate(quarterTurns); ForgetHover(); }
    public void Mirror() { _view.Mirror(); ForgetHover(); }
    /// <summary>Turns the picture over along the other axis from Mirror, staying on the same side.</summary>
    public void FlipPicture() { _view.Mirror(); _view.Rotate(2); ForgetHover(); }
    public void Pan(double dx, double dy) { _view.Pan(dx, dy); ForgetHover(); }

    /// <summary>One zoom step in, or out with a negative count.</summary>
    public void Zoom(double steps, bool fine = false)
    {
        // Side by side, the middle of the window is between the halves.
        _view.Zoom(ZoomFactor(steps, fine), Bounds.Width / (_view.SideBySide ? 4 : 2), Bounds.Height / 2);
        ForgetHover();
    }

    private double ZoomFactor(double steps, bool fine) =>
        Math.Pow(1 + _tuning.ZoomStep / 100, fine ? steps / _tuning.ZoomModifier : steps);

    private void ForgetHover()
    {
        (_hoverPin, _hoverPart, _hoverNote) = (null, null, null);
        InvalidateVisual();
        SideChanged?.Invoke();
    }

    /// <summary>Highlights a part, or failing that a net, and brings it into view.</summary>
    public bool Find(string name) => FindPart(name) || FindNet(name);

    public bool FindPart(string name)
    {
        if (_board?.FindComponent(name) is not { } part) return false;
        ShowPart(part);
        return true;
    }

    /// <summary>Makes a part the only selection and brings it into view.</summary>
    public void ShowPart(Component part)
    {
        _parts.Clear();
        _found.Clear();
        _parts.Add(part);
        (_net, _pin) = (null, null);
        Show(part.Part.Side, part.Bounds);
        Report($"{part.Name}: {part.Pins.Count} pins  {part.Part.ManufacturerCode}");
    }

    public bool FindNet(string name)
    {
        var pins = _board?.Nets[name].ToList();
        if (pins is null || pins.Count == 0) return false;
        _parts.Clear();
        _found.Clear();
        (_net, _pin) = (pins[0].Net, null);
        AddPartsOnNet(_net);
        ShowNet(pins);
        Report($"Net {_net}: {pins.Count} pins");
        return true;
    }

    /// <summary>A pin picked from a list rather than on the board.</summary>
    public void ShowPin(Pin pin)
    {
        if (_board is null) return;
        var owner = _board.ComponentOf(pin);
        // The part whose list was used stays highlighted and last.
        _parts.Clear();
        _found.Clear();
        _pin = pin;
        _net = Board.IsConnected(pin.Net) ? pin.Net : null;
        if (_net is not null && !IsGround(_net))
        {
            AddPartsOnNet(_net);
            if (ZoomOnNet) ShowNet(_board.Nets[_net].ToList());
        }
        if (!owner.IsTestPads)
        {
            _parts.Remove(owner);
            _parts.Add(owner);
        }
        if (!_view.Shows(pin.Side)) Flip();
        Report(PinStatus(owner, pin));
    }

    public void ClearSelection()
    {
        _parts.Clear();
        _found.Clear();
        (_net, _pin) = (null, null);
        Report("");
    }

    /// <summary>Highlights everything a search turned up and brings it into view.</summary>
    public void ShowFound(IReadOnlyList<Component> parts, IReadOnlyList<string> nets)
    {
        if (_board is null) return;
        _parts.Clear();
        _parts.AddRange(parts);
        _found.Clear();
        _found.UnionWith(nets);
        (_net, _pin) = (null, null);
        var pins = parts.SelectMany(p => p.Pins).Concat(_found.SelectMany(n => _board.Nets[n])).ToList();
        if (pins.Count > 0 && _tuning.CenterSearchResults)
        {
            // Stay on this side if any of it can be seen here.
            var side = pins.Any(p => _view.Faces(p.Side)) ? _view.BottomSide ? Side.Bottom : Side.Top : pins[0].Side;
            Show(side, AreaOf(pins.Where(p => _view.BothSides || _view.SideBySide || p.Side == Side.Both || p.Side == side)));
        }
        Report($"Found {parts.Count} parts and {_found.Count} nets.");
    }

    private void Report(string status)
    {
        Status?.Invoke(status);
        _history.Add(Current());
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    private static bool IsGround(string net) => net is "GND" or "GROUND";

    private void AddPartsOnNet(string net)
    {
        // Nearly everything is on ground, so highlighting it all would say nothing.
        if (!PartsOnNet || _board is null || IsGround(net)) return;
        foreach (var pin in _board.Nets[net])
        {
            var part = _board.ComponentOf(pin);
            if (!part.IsTestPads && !_parts.Contains(part)) _parts.Add(part);
        }
    }

    private void ShowNet(IReadOnlyList<Pin> pins)
    {
        // Stay on this side if the net can be seen here.
        var side = pins.Any(p => _view.Faces(p.Side)) ? _view.BottomSide ? Side.Bottom : Side.Top : pins[0].Side;
        if (ZoomOnNet) Show(side, AreaOf(pins.Where(p => _view.BothSides || _view.SideBySide || p.Side == Side.Both || p.Side == side)));
        else if (!_view.Shows(side)) Flip();
    }

    private static Core.Bounds AreaOf(IEnumerable<Pin> pins) => Core.Bounds.Of(pins.Select(p => p.Position).ToList());

    private void Show(Side side, Core.Bounds area)
    {
        if (!_view.Shows(side)) _view.Flip();
        _view.Focus(area, zoomOut: _tuning.PartZoomOut);
        _needsFit = false;
        ForgetHover();
    }

    /// <summary>Raised each time the board is drawn again.</summary>
    public event Action? Redrawn;

    public override void Render(DrawingContext context)
    {
        Redrawn?.Invoke();
        var area = new Rect(Bounds.Size);
        context.FillRectangle(Background, area); // also makes the whole control receive the pointer
        if (_board is null)
        {
            var hint = Text("Open a board file to begin", _textSize, PartText);
            context.DrawText(hint, new Point((area.Width - hint.Width) / 2, (area.Height - hint.Height) / 2));
            return;
        }
        if (area.Width <= 0 || area.Height <= 0) return;
        _view.Resize(area.Width, area.Height);
        if (_needsFit) { _view.Fit(_board.Bounds); _needsFit = false; }
        // Found once for the whole window: within one half, the pointer would be read as if it were in that half.
        _measureEnd = _measuring && _from is not null && _to is null && _pointer is { } over ? MeasurePoint(over) : null;

        if (!_view.SideBySide) DrawBoard(context, area);
        else
        {
            var whole = _view;
            foreach (var bottom in new[] { false, true })
            {
                _view = whole.Pane(bottom);
                var half = new Rect(_view.Left, 0, _view.Width, _view.Height);
                using (context.PushClip(half)) DrawBoard(context, half);
                var name = Text(bottom ? "Bottom" : "Top", _textSize, PartText);
                context.DrawText(name, new Point(half.X + 8, 6));
            }
            _view = whole;
            context.DrawLine(OutlinePen, new Point(area.Width / 2, 0), new Point(area.Width / 2, area.Height));
        }
        HasDrawn = true;
    }

    /// <summary>The board as the current view sees it, within its part of the control.</summary>
    private void DrawBoard(DrawingContext context, Rect area)
    {
        var (place, picture) = _view.BottomSide ? _bottom : _top;
        if (!_showImages) picture = null;
        if (picture is not null) DrawPicture(context, place, picture);
        DrawOutline(context, picture is null && _fillBoard && !_tuning.SlowCpu, area);
        var visible = area.Inflate(20);

        var highlighted = _parts.ToHashSet();
        // Filled parts would hide the other side's, so with both sides only the selection is filled.
        var fill = picture is null && _fillParts && !_tuning.SlowCpu && !_view.BothSides;
        // With both sides, the far one goes underneath.
        foreach (var far in _view.BothSides ? new[] { true, false } : new[] { false })
            foreach (var part in _board!.DrawOrder)
            {
                var lit = highlighted.Contains(part);
                if (part.IsTestPads || !(_view.Shows(part.Part.Side) || lit)) continue;
                if (_view.BothSides && far == _view.Faces(part.Part.Side)) continue;
                var box = ScreenBox(part);
                if (!box.Intersects(visible)) continue;
                if (far && !lit)
                    using (context.PushOpacity(FarSide))
                        DrawPart(context, part, box, fill, lit);
                else DrawPart(context, part, box, fill, lit);
            }

        DrawCopper(context, visible);

        if (_showNetWeb && _pin is not null && _net is not null && !IsGround(_net))
        {
            var from = Screen(_pin.Position.X, _pin.Position.Y);
            foreach (var other in _board!.Nets[_net])
            {
                var to = Screen(other.Position.X, other.Position.Y);
                var here = _view.Faces(other.Side);
                context.DrawLine(here ? WebPen : OtherWebPen, from, to);
                if (here) continue;
                var size = Math.Max(2, other.Radius * _view.Scale);
                context.DrawEllipse(null, OtherWebPen, to, size, size);
            }
        }

        if (_showPins)
        {
            if (_view.BothSides) DrawPins(context, visible, highlighted, far: true);
            DrawPins(context, visible, highlighted, far: false);
        }
        DrawMarks(context);
        if (_showPartNames || _highlightNames) DrawPartNames(context, visible, highlighted);
        foreach (var part in _parts)
            if (_view.Shows(part.Part.Side)) DrawLabel(context, part);
        if (_showNotes) DrawNotes(context);
        // Only in the half the pointer is over.
        if (_pointer is not { } pointer || area.Contains(pointer)) DrawHover(context, area);
        DrawMeasure(context);
    }

    /// <param name="far">The pins of the side facing away, which are only drawn with both sides.</param>
    private void DrawPins(DrawingContext context, Rect visible, HashSet<Component> highlighted, bool far)
    {
        // Pins too small to show their shape are gathered by style and drawn in one go each.
        var tiny = new Dictionary<(IBrush? Fill, IPen? Ring), List<Rect>>();
        // The selection and its net go on top of those.
        var lit = new List<PinLook>();

        // The far side is faint, except for the selection and its net.
        var faint = context.PushOpacity(far ? FarSide : 1);
        foreach (var pin in _board!.Pins)
        {
            if (!_view.Shows(pin.Side) || far == _view.Faces(pin.Side)) continue;
            var at = Screen(pin.Position.X, pin.Position.Y);
            if (!visible.Contains(at)) continue;

            var part = _board.ComponentOf(pin);
            var selected = pin == _pin;
            var sameNet = _net is not null && pin.Net.Equals(_net, StringComparison.OrdinalIgnoreCase) ||
                          _found.Contains(pin.Net);
            // With a net selected, the other pins step back.
            var dim = (_net is not null || _found.Count > 0) && !sameNet;
            var radius = Math.Max(1.5, pin.Radius * _view.Scale);
            if (!selected && !sameNet && !highlighted.Contains(part) && pin.Radius * _view.Scale < _tuning.MinimumPinSize)
                continue;
            if (selected || sameNet) radius = Math.Max(radius, 6);

            // As in the original, pins are rings; only test pads, pin 1 and the selection are filled.
            IBrush? fill = null;
            IPen? ring = !Board.IsConnected(pin.Net) ? (dim ? DimUnconnectedPen : UnconnectedPen)
                : IsGround(pin.Net) ? GroundPen
                : dim ? DimPinPen : PinPen;
            var text = PinText;
            var labelled = highlighted.Contains(part);
            if (part.IsTestPads) (fill, ring) = (TestPad, TestPadPen);
            if (selected) (fill, ring, text, labelled) = (Selected, null, SelectedText, true);
            else if (sameNet) (fill, ring, text, labelled) = (SameNet, null, SameNetText, true);
            else if (pin.Name == "A1" || pin.Number == "1" && part.Pins.Count >= _tuning.Pin1Threshold) (fill, ring) = (PinOne, null);

            var square = new Rect(at.X - radius, at.Y - radius, radius * 2, radius * 2);
            if (!selected && !sameNet && radius < 2.5)
            {
                if (!tiny.TryGetValue((fill, ring), out var squares)) tiny[(fill, ring)] = squares = [];
                squares.Add(square);
                continue;
            }
            var one = new PinLook(pin, part, at, radius, square, fill, ring, text, labelled);
            if (selected || sameNet) lit.Add(one);
            else DrawPin(context, one);
        }

        foreach (var ((fill, ring), squares) in tiny)
        {
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                path.SetFillRule(FillRule.NonZero); // overlapping squares stay filled
                foreach (var square in squares)
                {
                    path.BeginFigure(square.TopLeft, true);
                    path.LineTo(square.TopRight);
                    path.LineTo(square.BottomRight);
                    path.LineTo(square.BottomLeft);
                    path.EndFigure(true);
                }
            }
            context.DrawGeometry(fill, ring, geometry);
        }
        faint.Dispose();
        foreach (var one in lit) DrawPin(context, one);
    }

    private readonly record struct PinLook(Pin Pin, Component Part, Point At, double Radius, Rect Square,
        IBrush? Fill, IPen? Ring, IBrush Text, bool Labelled);

    private void DrawPin(DrawingContext context, PinLook look)
    {
        if (_tuning.SquarePins || _tuning.SlowCpu) context.DrawRectangle(look.Fill, look.Ring, look.Square);
        else context.DrawEllipse(look.Fill, look.Ring, look.At, look.Radius, look.Radius);
        if (!look.Part.IsTestPads && look.Part.Pins.Count > 1 && look.Radius >= 9 && (_showPinNames || look.Labelled))
            DrawPinName(context, look.Pin, look.At, look.Radius, look.Text);
    }

    /// <summary>The pin's name above the middle and its net below, fitted to the pin.</summary>
    private void DrawPinName(DrawingContext context, Pin pin, Point at, double radius, IBrush brush)
    {
        var name = pin.Name ?? pin.Number ?? "";
        if (name.Length > 0)
        {
            var label = Label(name, brush);
            var scale = Math.Min(radius * 1.8 / label.Width, radius * 0.75 / label.Height);
            if (scale * LabelSize >= 5) DrawScaled(context, label, at.X - label.Width * scale / 2, at.Y - label.Height * scale, scale);
        }
        if (pin.Net.Length > 0)
        {
            var label = Label(pin.Net, brush);
            var scale = Math.Min(radius * 2.1 / label.Width, radius * 0.7 / label.Height);
            if (scale * LabelSize < 5) return;
            var box = new Rect(at.X - label.Width * scale / 2, at.Y, label.Width * scale, label.Height * scale);
            context.FillRectangle(PinTextBack, box);
            DrawScaled(context, label, box.X, box.Y, scale);
        }
    }

    private const double LabelSize = 20;
    private const double SmallestHighlighted = 8;

    /// <summary>Text is laid out once and scaled when drawn, since there can be thousands of pins.</summary>
    private FormattedText Label(string value, IBrush brush)
    {
        if (!_labels.TryGetValue((value, brush), out var text))
            _labels[(value, brush)] = text = Text(value, LabelSize, brush);
        return text;
    }

    private static void DrawScaled(DrawingContext context, FormattedText text, double x, double y, double scale)
    {
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y)))
            context.DrawText(text, default);
    }

    /// <summary>Names go on top of the pins, sized to fit the part and left out where they would be unreadable.</summary>
    private void DrawPartNames(DrawingContext context, Rect visible, HashSet<Component> highlighted)
    {
        foreach (var part in _board!.Components)
        {
            if (part.IsTestPads || highlighted.Contains(part) || !_view.Faces(part.Part.Side)) continue;
            var box = ScreenBox(part);
            if (!box.Intersects(visible) || !_highlightNames && (box.Width < 14 || box.Height < 7)) continue;
            var label = Label(part.Name, _highlightNames ? FoundText : PartText);
            // Names run along the part: tall parts get theirs turned a quarter.
            var turned = box.Height > box.Width * 1.3;
            var (along, across) = turned ? (box.Height, box.Width) : (box.Width, box.Height);
            var scale = Math.Min(along * 0.7 / label.Width, across * 0.7 / label.Height);
            scale = Math.Min(scale, 96 / LabelSize);
            if (_highlightNames) scale = Math.Max(scale, SmallestHighlighted / LabelSize);
            else if (scale * LabelSize < 6) continue;
            var place = Matrix.CreateTranslation(-label.Width / 2, -label.Height / 2) *
                        Matrix.CreateScale(scale, scale) *
                        Matrix.CreateRotation(turned ? -Math.PI / 2 : 0) *
                        Matrix.CreateTranslation(box.Center.X, box.Center.Y);
            // Big names lie across pins, so they are faint.
            using (context.PushOpacity(scale * LabelSize > 24 ? 0.4 : 1))
            using (context.PushTransform(place))
            {
                if (_highlightNames)
                    context.FillRectangle(FoundLabel, new Rect(-2, 0, label.Width + 4, label.Height));
                context.DrawText(label, default);
            }
        }
    }

    private void DrawHover(DrawingContext context, Rect area)
    {
        Point at;
        string tip;
        if (_hoverNote is { } note)
        {
            at = Screen(note.X, note.Y);
            tip = note.Note;
        }
        else if (_hoverPin is { } pin)
        {
            at = Screen(pin.Position.X, pin.Position.Y);
            var radius = Math.Max(4, pin.Radius * _view.Scale);
            context.DrawEllipse(null, HaloPen, at, radius, radius);
            var owner = _board!.ComponentOf(pin);
            tip = $"{(owner.IsTestPads ? "Test pad" : owner.Name)}\n[{pin.Name ?? pin.Number}] {pin.Net}";
        }
        else if (_hoverPart is { } part)
        {
            context.DrawGeometry(null, FoundPen, Polygon(part.Shape.Outline));
            var box = ScreenBox(part);
            at = new Point(box.Center.X, box.Top);
            tip = part.Name;
        }
        else return;

        var text = Text(tip, _textSize - 2, TipText);
        var x = Math.Clamp(at.X + 14, area.X, Math.Max(area.X, area.Right - text.Width - 10));
        var y = Math.Clamp(at.Y + 14, 0, Math.Max(0, area.Height - text.Height - 8));
        context.FillRectangle(TipBack, new Rect(x, y, text.Width + 10, text.Height + 8));
        context.DrawText(text, new Point(x + 5, y + 4));
    }

    private void DrawPart(DrawingContext context, Component part, Rect box, bool filled, bool found)
    {
        var shape = part.Shape;
        var fill = found ? FoundFill : filled ? PartFill : null;
        var pen = found ? FoundPen : PartPen;
        // Nearly every part is an upright rectangle, which needs no shape to be built.
        if (shape.Upright) context.DrawRectangle(fill, pen, box);
        else DrawInBoard(context, fill, pen, Shapes(part).Outline);
        if (shape.Hull.Count > 1) DrawInBoard(context, null, HullPen, Shapes(part).Hull!);
        if (shape.Circle is { } circle)
        {
            var radius = circle.Radius * _view.Scale;
            context.DrawEllipse(null, HullPen, Screen(circle.Centre.X, circle.Centre.Y), radius, radius);
        }
    }

    /// <summary>The other shapes, built once in board coordinates and moved into place when drawn.</summary>
    private readonly Dictionary<Component, (StreamGeometry Outline, StreamGeometry? Hull)> _shapes = [];

    private (StreamGeometry Outline, StreamGeometry? Hull) Shapes(Component part)
    {
        if (_shapes.TryGetValue(part, out var shapes)) return shapes;
        static StreamGeometry Closed(IReadOnlyList<PointD> points)
        {
            var geometry = new StreamGeometry();
            using var path = geometry.Open();
            path.BeginFigure(new Point(points[0].X, points[0].Y), true);
            for (var i = 1; i < points.Count; i++) path.LineTo(new Point(points[i].X, points[i].Y));
            path.EndFigure(true);
            return geometry;
        }
        var hull = part.Shape.Hull.Count > 1 ? Closed(part.Shape.Hull) : null;
        return _shapes[part] = (Closed(part.Shape.Outline), hull);
    }

    private void DrawInBoard(DrawingContext context, IBrush? fill, IPen pen, StreamGeometry geometry)
    {
        // The line keeps its width on screen.
        var line = new Pen(pen.Brush, pen.Thickness / _view.Scale);
        using (context.PushTransform(CopperToScreen()))
            context.DrawGeometry(fill, line, geometry);
    }

    private StreamGeometry Polygon(IReadOnlyList<PointD> points)
    {
        var geometry = new StreamGeometry();
        using var path = geometry.Open();
        path.BeginFigure(Screen(points[0].X, points[0].Y), true);
        for (var i = 1; i < points.Count; i++) path.LineTo(Screen(points[i].X, points[i].Y));
        path.EndFigure(true);
        return geometry;
    }

    /// <summary>The selected part's name, above it.</summary>
    private void DrawLabel(DrawingContext context, Component part)
    {
        var box = ScreenBox(part);
        var text = Text(part.Name, _textSize - 1, FoundText);
        var code = _codeOnBoard && part.Part.ManufacturerCode is { Length: > 0 } c
            ? Text(c, _textSize - 2, FoundText)
            : null;
        var height = text.Height + (code?.Height ?? 0);
        var width = Math.Max(text.Width, code?.Width ?? 0);
        var at = new Point(box.Center.X - width / 2, box.Top - height - 6);
        context.FillRectangle(FoundLabel, new Rect(at.X - 3, at.Y - 1, width + 6, height + 2));
        context.DrawText(text, at);
        if (code is not null) context.DrawText(code, new Point(at.X, at.Y + text.Height));
    }

    private int CurrentSide => _view.BottomSide ? 1 : 0;

    private Rect NoteRect(Point at) => new(at.X + _tuning.NoteFlagOffset,
        at.Y - _tuning.NoteFlagOffset - _tuning.NoteFlagSize, _tuning.NoteFlagSize, _tuning.NoteFlagSize);

    private void DrawNotes(DrawingContext context)
    {
        foreach (var note in _notes)
        {
            if (!_view.BothSides && note.Side != CurrentSide) continue;
            var at = Screen(note.X, note.Y);
            var box = NoteRect(at);
            context.DrawLine(NotePen, at, box.BottomLeft);
            context.DrawEllipse(NoteBox, null, at, 2.5, 2.5);
            context.DrawRectangle(NoteBox, NotePen, box);
        }
    }

    private Annotation? NoteAt(Point at) => At(at, () =>
        _notes.LastOrDefault(n => _showNotes && (_view.BothSides || n.Side == CurrentSide) && NoteRect(Screen(n.X, n.Y)).Inflate(3).Contains(at)));

    private Pin? PinAt(Point at) => At(at, () =>
    {
        var (x, y) = _view.ToBoard(at.X, at.Y);
        // The side towards the viewer is picked first.
        return _board?.PinAt(x, y, _reach / _view.Scale, p => _view.Faces(p.Side))
               ?? (_view.BothSides ? _board?.PinAt(x, y, _reach / _view.Scale, _ => true) : null);
    });

    private Component? PartAt(Point at) => At(at, () =>
    {
        var (x, y) = _view.ToBoard(at.X, at.Y);
        return _board?.PartAt(x, y, c => _view.Faces(c.Part.Side))
               ?? (_view.BothSides ? _board?.PartAt(x, y, _ => true) : null);
    });

    private void RequestNote(Point at)
    {
        if (_board is null) return;
        if (NoteAt(at) is { } existing)
        {
            NoteRequested?.Invoke(new NoteTarget(existing, existing.Side, existing.X, existing.Y,
                existing.Net, existing.Part, existing.Pin));
            return;
        }
        var pin = PinAt(at);
        var part = pin is null ? PartAt(at) : _board.ComponentOf(pin);
        var (x, y) = _view.At(at.X).ToBoard(at.X, at.Y);
        // With both sides, a note belongs to the side of what was clicked.
        var side = (pin?.Side ?? part?.Part.Side) switch
        {
            Side.Top when _view.BothSides => 0,
            Side.Bottom when _view.BothSides => 1,
            _ => At(at, () => CurrentSide),
        };
        NoteRequested?.Invoke(new NoteTarget(null, side,
            pin?.Position.X ?? (int)x, pin?.Position.Y ?? (int)y,
            pin?.Net ?? "", part is null || part.IsTestPads ? "" : part.Name,
            pin?.Name ?? pin?.Number ?? ""));
    }

    private void DrawPicture(DrawingContext context, BackgroundImage place, Bitmap picture)
    {
        double width = picture.PixelSize.Width, height = picture.PixelSize.Height;
        Point At(double u, double v)
        {
            var (x, y) = place.ToBoard(u, v, width, height);
            return Screen(x, y);
        }
        // Three corners fix how the picture lies on the screen, whatever the side and rotation.
        Point origin = At(0, 0), right = At(width, 0), down = At(0, height);
        var matrix = new Matrix((right.X - origin.X) / width, (right.Y - origin.Y) / width,
            (down.X - origin.X) / height, (down.Y - origin.Y) / height, origin.X, origin.Y);
        using (context.PushOpacity(1 - place.Transparency))
        using (context.PushTransform(matrix))
            context.DrawImage(picture, new Rect(0, 0, width, height), new Rect(0, 0, width, height));
    }

    /// <summary>Fills between separate outline lines, which have no order, by crossing them with rows.</summary>
    private void FillSegments(DrawingContext context, Rect area)
    {
        var lines = _board!.Segments
            .Select(s => (A: Screen(s.From.X, s.From.Y), B: Screen(s.To.X, s.To.Y)))
            .ToList();
        var top = Math.Max(0, lines.Min(l => Math.Min(l.A.Y, l.B.Y)));
        var bottom = Math.Min(area.Height, lines.Max(l => Math.Max(l.A.Y, l.B.Y)));
        var hits = new List<double>();
        for (var y = top + 0.5; y < bottom; y += _tuning.FillSpacing)
        {
            hits.Clear();
            foreach (var (a, b) in lines)
                if (a.Y > y != b.Y > y) hits.Add(a.X + (b.X - a.X) * (y - a.Y) / (b.Y - a.Y));
            hits.Sort();
            // Some boards have the same line twice, which would turn inside and outside around.
            var unique = 0;
            for (var i = 0; i < hits.Count; i++)
                if (unique == 0 || hits[i] - hits[unique - 1] > 0.01) hits[unique++] = hits[i];
            for (var i = 0; i + 1 < unique; i += 2)
                context.DrawLine(BoardFillPen, new Point(hits[i], y), new Point(hits[i + 1], y));
        }
    }

    private void DrawOutline(DrawingContext context, bool filled, Rect area)
    {
        if (_board!.Segments.Count >= 3)
        {
            if (filled) FillSegments(context, area);
            foreach (var (from, to) in _board.Segments)
                context.DrawLine(OutlinePen, Screen(from.X, from.Y), Screen(to.X, to.Y));
            return;
        }
        var points = _board!.Outline.Select(p => Screen(p.X, p.Y)).ToList();
        var shape = new StreamGeometry();
        using (var path = shape.Open())
        {
            path.BeginFigure(points[0], true);
            foreach (var point in points.Skip(1)) path.LineTo(point);
            path.EndFigure(true);
        }
        context.DrawGeometry(filled ? BoardFill : null, OutlinePen, shape);
    }

    private Point Screen(double x, double y)
    {
        var (sx, sy) = _view.ToScreen(x, y);
        return new Point(sx, sy);
    }

    private Rect ScreenBox(Component part)
    {
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        foreach (var corner in part.Shape.Outline)
        {
            var p = Screen(corner.X, corner.Y);
            (left, top) = (Math.Min(left, p.X), Math.Min(top, p.Y));
            (right, bottom) = (Math.Max(right, p.X), Math.Max(bottom, p.Y));
        }
        return new Rect(left, top, right - left, bottom - top);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (TouchPressed(e)) return;
        var buttons = e.GetCurrentPoint(this).Properties;
        if (buttons.IsRightButtonPressed) RequestNote(e.GetPosition(this));
        _pointer = e.GetPosition(this);
        if (buttons.IsMiddleButtonPressed) Flip(e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        if (!buttons.IsLeftButtonPressed) return;
        Focus();
        _pressed = _last = e.GetPosition(this);
        _dragging = false;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (TouchMoved(e)) return;
        var at = e.GetPosition(this);
        _pointer = at;
        if (_measuring && _from is not null && _to is null) InvalidateVisual();
        CursorMoved?.Invoke(_board is null ? null : _view.At(at.X).ToBoard(at.X, at.Y));
        if (e.Pointer.Captured != this)
        {
            Hover(at);
            return;
        }
        var total = at - _pressed;
        _dragging |= Math.Abs(total.X) + Math.Abs(total.Y) > _slop;
        if (!_dragging) return;
        _view.Pan(at.X - _last.X, at.Y - _last.Y, _pressed.X);
        _last = at;
        ForgetHover();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _pointer = null;
        CursorMoved?.Invoke(null);
        ForgetHover();
    }

    private void Hover(Point at)
    {
        var note = NoteAt(at);
        var pin = note is null && _showPins ? PinAt(at) : null;
        var part = note is null && pin is null ? PartAt(at) : null;
        if (note == _hoverNote && pin == _hoverPin && part == _hoverPart) return;
        (_hoverNote, _hoverPin, _hoverPart) = (note, pin, part);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (TouchReleased(e)) return;
        if (e.Pointer.Captured != this) return;
        e.Pointer.Capture(null);
        if (!_dragging) Select(e.GetPosition(this), e.KeyModifiers.HasFlag(KeyModifiers.Control));
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var at = e.GetPosition(this);
        _view.Zoom(ZoomFactor(e.Delta.Y, e.KeyModifiers.HasFlag(KeyModifiers.Control)), at.X, at.Y);
        ForgetHover();
        e.Handled = true;
    }

    /// <param name="add">Ctrl: keep what is selected and add to it, or take a part away again.</param>
    private void Select(Point at, bool add)
    {
        if (_board is null) return;
        if (_measuring)
        {
            AddMeasurePoint(at);
            return;
        }
        if (NoteAt(at) is not null)
        {
            RequestNote(at);
            return;
        }
        var pin = _showPins ? PinAt(at) : null;
        _pin = pin;
        _copperNet = null;
        _found.Clear();
        if (pin is not null)
        {
            var owner = _board.ComponentOf(pin);
            if (!add) _parts.Clear();
            _net = Board.IsConnected(pin.Net) ? pin.Net : null;
            if (_net is not null) AddPartsOnNet(_net);
            // The clicked pin's part goes last, as the one picked.
            if (!owner.IsTestPads)
            {
                _parts.Remove(owner);
                _parts.Add(owner);
            }
            Report(PinStatus(owner, pin));
            return;
        }

        // Not on a pin: take the smallest part under the pointer.
        _net = null;
        var part = PartAt(at);
        if (!add) _parts.Clear();
        // Copper lies under the parts, so it is picked only beside them.
        if (part is null && At(at, () => CopperAt(at)) is { } net)
        {
            _net = _copperNet = net;
            AddPartsOnNet(net);
            Report($"Net {net}");
            return;
        }
        if (part is not null && !_parts.Remove(part)) _parts.Add(part);
        Report(part is null ? "" : $"{part.Name}: {part.Pins.Count} pins  {part.Part.ManufacturerCode}");
    }

    private static string PinStatus(Component part, Pin pin) =>
        $"Part: {(part.IsTestPads ? "test pad" : part.Name)}   Pin: {pin.Name ?? pin.Number}   " +
        $"Net: {(pin.Net.Length == 0 ? "(none)" : pin.Net)}   Probe: {pin.Probe}   " +
        $"({(part.Part.ThroughHole ? "DIP" : "SMD")})";

    private FormattedText Text(string value, double size, IBrush brush) =>
        new(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _face, size, brush);

}

/// <param name="Existing">The note that was clicked, or null for a new one.</param>
public sealed record NoteTarget(Annotation? Existing, int Side, int X, int Y, string Net, string Part, string Pin);
