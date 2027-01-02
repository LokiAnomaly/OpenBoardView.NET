using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

public sealed partial class BoardView
{
    /// <summary>Selects a pin picked from a list and goes to it, rather than zooming out to its whole net.</summary>
    public void JumpTo(Pin pin)
    {
        var zoom = ZoomOnNet;
        ZoomOnNet = false;
        ShowPin(pin);
        ZoomOnNet = zoom;
        const int around = 150; // mil
        var at = pin.Position;
        Show(pin.Side, new Core.Bounds(at.X - around, at.Y - around, at.X + around, at.Y + around));
    }
}
