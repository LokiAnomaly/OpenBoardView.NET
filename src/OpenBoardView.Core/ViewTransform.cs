namespace OpenBoardView.Core;

/// <summary>Maps board coordinates (Y up) to screen coordinates (Y down).</summary>
public sealed class ViewTransform
{
    public double CenterX { get; private set; }
    public double CenterY { get; private set; }
    public double Scale { get; private set; } = 1;
    public double Width { get; private set; }
    public double Height { get; private set; }
    /// <summary>Quarter turns clockwise.</summary>
    public int Rotation { get; private set; }
    public bool BottomSide { get; private set; }

    /// <summary>Left and right swapped, on either side of the board.</summary>
    public bool Mirrored { get; private set; }

    private int Horizontal => BottomSide ^ Mirrored ? -1 : 1;

    public void Mirror() => Mirrored = !Mirrored;

    public ViewTransform Clone() => (ViewTransform)MemberwiseClone();

    /// <summary>A view of the top side, not turned, of the same size and with the same way of showing sides.</summary>
    public ViewTransform Upright() => new()
    {
        Width = Width, Height = Height, FlipVertically = FlipVertically, BothSides = BothSides, SideBySide = SideBySide,
    };

    public void Resize(double width, double height) => (Width, Height) = (width, height);

    public void Fit(Bounds b)
    {
        (CenterX, CenterY) = ((b.Left + b.Right) / 2, (b.Bottom + b.Top) / 2);
        var (w, h) = Rotation % 2 == 0 ? (b.Width, b.Height) : (b.Height, b.Width);
        Scale = w > 0 && h > 0 && Width > 0 && Height > 0 ? Math.Min((SideBySide ? Width / 2 : Width) / w, Height / h) / 1.1 : 1;
    }

    /// <summary>Brings an area into view without zooming in further than <paramref name="maxScale"/>.</summary>
    /// <param name="zoomOut">Room left around it; 1 would fill the window.</param>
    public void Focus(Bounds b, double maxScale = 1, double zoomOut = 1.65)
    {
        Fit(b);
        Scale = Math.Min(Scale * 1.1 / zoomOut, maxScale); // Fit already leaves a tenth
    }

    public (double X, double Y) ToScreen(double x, double y)
    {
        var dx = (x - CenterX) * Scale * Horizontal;
        var dy = -(y - CenterY) * Scale;
        (dx, dy) = Rotation switch { 1 => (-dy, dx), 2 => (-dx, -dy), 3 => (dy, -dx), _ => (dx, dy) };
        return (dx + Left + Width / 2, dy + Height / 2);
    }

    public (double X, double Y) ToBoard(double screenX, double screenY)
    {
        double dx = screenX - Left - Width / 2, dy = screenY - Height / 2;
        (dx, dy) = Rotation switch { 1 => (dy, -dx), 2 => (-dx, -dy), 3 => (-dy, dx), _ => (dx, dy) };
        return (CenterX + dx / Scale * Horizontal, CenterY - dy / Scale);
    }

    /// <summary>Moves the picture by a distance in screen pixels.</summary>
    /// <param name="at">Side by side, the place that was dragged: the halves are mirror images.</param>
    public void Pan(double dx, double dy, double at = 0)
    {
        if (!SideBySide)
        {
            (CenterX, CenterY) = ToBoard(Left + Width / 2 - dx, Height / 2 - dy);
            return;
        }
        var pane = At(at);
        pane.Pan(dx, dy);
        Follow(pane);
    }

    /// <summary>Zooms while the board point under (x, y) stays there.</summary>
    public void Zoom(double factor, double x, double y)
    {
        if (SideBySide)
        {
            var pane = At(x);
            pane.Zoom(factor, x, y);
            Follow(pane);
            return;
        }
        var before = ToBoard(x, y);
        Scale = Math.Clamp(Scale * factor, 0.001, 50);
        var after = ToBoard(x, y);
        CenterX += before.X - after.X;
        CenterY += before.Y - after.Y;
    }

    /// <summary>Flip top to bottom rather than left to right.</summary>
    public bool FlipVertically { get; set; }

    public void Flip()
    {
        BottomSide = !BottomSide;
        // The sides differ along the board's own width, which lies up and down after a quarter turn.
        if (FlipVertically == (Rotation % 2 == 0)) Rotate(2);
    }

    /// <summary>Flips while the board point under (x, y) stays there.</summary>
    public void FlipAround(double x, double y)
    {
        var point = ToBoard(x, y);
        Flip();
        var (nowX, nowY) = ToScreen(point.X, point.Y);
        Pan(x - nowX, y - nowY);
    }

    public void Rotate(int quarterTurns = 1) => Rotation = ((Rotation + quarterTurns) % 4 + 4) % 4;

    public void CenterOn(double x, double y) => (CenterX, CenterY) = (x, y);

    /// <summary>Both sides at once, still looked at from the side <see cref="BottomSide"/> says.</summary>
    public bool BothSides { get; set; }

    public bool Shows(Side side) => BothSides || SideBySide || Faces(side);

    /// <summary>
    /// Top in the left half and bottom in the right. Both halves have the same board point in their middle and
    /// the same zoom, so that they are always looking at the same place.
    /// </summary>
    public bool SideBySide { get; set; }

    /// <summary>Where this view starts on the screen; only the right half of a split view has one.</summary>
    public double Left { get; private set; }

    /// <summary>One half of a side by side view.</summary>
    public ViewTransform Pane(bool bottom)
    {
        var pane = Clone();
        pane.SideBySide = pane.BothSides = false;
        pane.Width = Width / 2;
        pane.Left = bottom ? Width / 2 : 0;
        if (pane.BottomSide != bottom) pane.Flip();
        return pane;
    }

    /// <summary>The view that a point of the screen is in: this one, or one of its halves.</summary>
    public ViewTransform At(double screenX) => SideBySide ? Pane(screenX >= Width / 2) : this;

    private void Follow(ViewTransform pane) => (CenterX, CenterY, Scale) = (pane.CenterX, pane.CenterY, pane.Scale);

    /// <summary>Whether something is on the side towards the viewer.</summary>
    public bool Faces(Side side) => side == Side.Both || side == (BottomSide ? Side.Bottom : Side.Top);
}
