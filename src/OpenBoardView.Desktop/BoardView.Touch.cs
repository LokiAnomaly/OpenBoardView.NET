using Avalonia;
using Avalonia.Input;

namespace OpenBoardView.Desktop;

/// <summary>Fingers: one drags or taps, as the mouse does, and two pinch to zoom and move.</summary>
public sealed partial class BoardView
{
    private readonly Dictionary<int, Point> _touches = [];
    /// <summary>Set from the second finger down until the last one is up, so that none of them counts as a tap.</summary>
    private bool _pinched;
    /// <summary>How near a pin a click or tap has to be, and how far it may move before it is a drag, in pixels.</summary>
    private double _reach = 6, _slop = 4;

    /// <returns>True when the press belongs to a pinch and needs nothing else done.</returns>
    private bool TouchPressed(PointerPressedEventArgs e)
    {
        var finger = e.Pointer.Type == PointerType.Touch;
        (_reach, _slop) = finger ? (18, 12) : (6, 4);
        if (!finger) return false;
        _touches[e.Pointer.Id] = e.GetPosition(this);
        if (_touches.Count < 2) return false;
        _pinched = true;
        e.Pointer.Capture(this);
        return true;
    }

    private bool TouchMoved(PointerEventArgs e)
    {
        if (!_touches.ContainsKey(e.Pointer.Id)) return false;
        var (first, second) = Fingers();
        _touches[e.Pointer.Id] = e.GetPosition(this);
        if (!_pinched) return false;
        if (_touches.Count < 2) return true; // the finger left over does nothing until it is lifted

        var (nowFirst, nowSecond) = Fingers();
        Point before = (first + second) / 2, now = (nowFirst + nowSecond) / 2;
        double apart = Apart(first, second), nowApart = Apart(nowFirst, nowSecond);
        _view.Pan(now.X - before.X, now.Y - before.Y, before.X);
        // Fingers that all but touch would make the zoom jump.
        if (apart > 20 && nowApart > 20) _view.Zoom(nowApart / apart, now.X, now.Y);
        ForgetHover();
        return true;
    }

    private bool TouchReleased(PointerReleasedEventArgs e)
    {
        if (!_touches.Remove(e.Pointer.Id) || !_pinched) return false;
        _pinched = _touches.Count > 0;
        e.Pointer.Capture(null);
        return true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_touches.Remove(e.Pointer.Id) && _touches.Count == 0) _pinched = false;
    }

    private (Point, Point) Fingers()
    {
        var points = _touches.Values.Take(2).ToList();
        return (points[0], points.Count > 1 ? points[1] : points[0]);
    }

    private static double Apart(Point a, Point b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
}
