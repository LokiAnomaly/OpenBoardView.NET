using Avalonia;
using Avalonia.Media;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>The distance between two clicked points.</summary>
public sealed partial class BoardView
{
    private bool _measuring;
    private (double X, double Y)? _from, _to;
    /// <summary>The board point under the pointer while the second point is being chosen.</summary>
    private (double X, double Y)? _measureEnd;
    private static readonly IPen MeasurePen = new Pen(Brushes.Magenta, 2);

    public bool Measuring
    {
        get => _measuring;
        set { _measuring = value; ClearMeasure(); }
    }

    public void ClearMeasure() { (_from, _to) = (null, null); InvalidateVisual(); }

    /// <summary>A click close to a pin takes the pin's centre.</summary>
    private (double X, double Y) MeasurePoint(Point at) =>
        PinAt(at) is { } pin ? (pin.Position.X, pin.Position.Y) : _view.At(at.X).ToBoard(at.X, at.Y);

    private void AddMeasurePoint(Point at)
    {
        if (_from is null || _to is not null) (_from, _to) = (MeasurePoint(at), null);
        else _to = MeasurePoint(at);
        InvalidateVisual();
    }

    private void DrawMeasure(DrawingContext context)
    {
        if (_from is not { } from) return;
        var end = _to ?? _measureEnd;
        var start = Screen(from.X, from.Y);
        context.DrawEllipse(null, MeasurePen, start, 4, 4);
        if (end is not { } to) return;
        var stop = Screen(to.X, to.Y);
        context.DrawLine(MeasurePen, start, stop);
        context.DrawEllipse(null, MeasurePen, stop, 4, 4);
        var label = Text(Distance.Between(from.X, from.Y, to.X, to.Y), _textSize, Brushes.White);
        var corner = new Point(stop.X + 10, stop.Y + 10);
        context.FillRectangle(Brushes.Black, new Rect(corner, new Size(label.Width + 8, label.Height + 4)));
        context.DrawText(label, corner + new Point(4, 2));
    }
}
