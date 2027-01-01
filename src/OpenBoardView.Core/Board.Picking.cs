namespace OpenBoardView.Core;

/// <summary>
/// What lies under a point. The mouse asks on every move, so pins and parts are sorted into squares of the
/// board first and only those nearby are looked at.
/// </summary>
public sealed partial class Board
{
    private const int Cell = 100; // mil

    private Dictionary<(int, int), List<int>>? _pinCells, _partCells;
    private double _largestPin;

    private static int CellOf(double v) => (int)Math.Floor(v / Cell);

    private static void Put(Dictionary<(int, int), List<int>> cells, int index, double left, double low,
        double right, double high)
    {
        for (var x = CellOf(left); x <= CellOf(right); x++)
            for (var y = CellOf(low); y <= CellOf(high); y++)
            {
                if (!cells.TryGetValue((x, y), out var list)) cells[(x, y)] = list = [];
                list.Add(index);
            }
    }

    /// <summary>The nearest pin whose pad, or the reach around its centre, holds the point.</summary>
    public Pin? PinAt(double x, double y, double reach, Func<Pin, bool> shown)
    {
        if (_pinCells is null)
        {
            _pinCells = [];
            for (var i = 0; i < Pins.Count; i++)
            {
                var at = Pins[i].Position;
                Put(_pinCells, i, at.X, at.Y, at.X, at.Y);
                _largestPin = Math.Max(_largestPin, Pins[i].Radius);
            }
        }

        var around = Math.Max(reach, _largestPin);
        var found = -1;
        var nearest = double.MaxValue;
        void Look(List<int> indices)
        {
            foreach (var i in indices)
            {
                var pin = Pins[i];
                if (!shown(pin)) continue;
                var distance = Math.Sqrt(Math.Pow(pin.Position.X - x, 2) + Math.Pow(pin.Position.Y - y, 2));
                if (distance > Math.Max(pin.Radius, reach)) continue;
                if (distance < nearest || distance == nearest && i < found) (found, nearest) = (i, distance);
            }
        }

        int left = CellOf(x - around), right = CellOf(x + around), low = CellOf(y - around), high = CellOf(y + around);
        // Far zoomed out the reach covers more squares than there are.
        if ((double)(right - left + 1) * (high - low + 1) > _pinCells.Count)
            foreach (var list in _pinCells.Values) Look(list);
        else
            for (var cx = left; cx <= right; cx++)
                for (var cy = low; cy <= high; cy++)
                    if (_pinCells.TryGetValue((cx, cy), out var list)) Look(list);
        return found < 0 ? null : Pins[found];
    }

    /// <summary>The smallest part whose upright surrounding box holds the point. Test pads are not parts.</summary>
    public Component? PartAt(double x, double y, Func<Component, bool> shown)
    {
        static (double Left, double Low, double Right, double High) Box(Component c)
        {
            var o = c.Shape.Outline;
            return (o.Min(p => p.X), o.Min(p => p.Y), o.Max(p => p.X), o.Max(p => p.Y));
        }

        if (_partCells is null)
        {
            _partCells = [];
            for (var i = 0; i < Components.Count; i++)
            {
                if (Components[i].IsTestPads) continue;
                var box = Box(Components[i]);
                Put(_partCells, i, box.Left, box.Low, box.Right, box.High);
            }
        }

        if (!_partCells.TryGetValue((CellOf(x), CellOf(y)), out var near)) return null;
        Component? found = null;
        var smallest = double.MaxValue;
        foreach (var i in near)
        {
            var part = Components[i];
            if (!shown(part)) continue;
            var (left, low, right, high) = Box(part);
            if (x < left || x > right || y < low || y > high) continue;
            var area = (right - left) * (high - low);
            if (area < smallest) (found, smallest) = (part, area);
        }
        return found;
    }
}
