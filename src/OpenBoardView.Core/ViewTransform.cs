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

    public void Resize(double width, double height) => (Width, Height) = (width, height);

    public void Fit(Bounds b)
    {
        (CenterX, CenterY) = ((b.Left + b.Right) / 2, (b.Bottom + b.Top) / 2);
        var (w, h) = Rotation % 2 == 0 ? (b.Width, b.Height) : (b.Height, b.Width);
        Scale = w > 0 && h > 0 && Width > 0 && Height > 0 ? Math.Min(Width / w, Height / h) / 1.1 : 1;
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
        return (dx + Width / 2, dy + Height / 2);
    }

    public (double X, double Y) ToBoard(double screenX, double screenY)
    {
        double dx = screenX - Width / 2, dy = screenY - Height / 2;
        (dx, dy) = Rotation switch { 1 => (dy, -dx), 2 => (-dx, -dy), 3 => (-dy, dx), _ => (dx, dy) };
        return (CenterX + dx / Scale * Horizontal, CenterY - dy / Scale);
    }

    /// <summary>Moves the picture by a distance in screen pixels.</summary>
    public void Pan(double dx, double dy) =>
        (CenterX, CenterY) = ToBoard(Width / 2 - dx, Height / 2 - dy);

    /// <summary>Zooms while the board point under (x, y) stays there.</summary>
    public void Zoom(double factor, double x, double y)
    {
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

    public bool Shows(Side side) => side == Side.Both || side == (BottomSide ? Side.Bottom : Side.Top);
}
