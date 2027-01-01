using System.Globalization;

namespace OpenBoardView.Core;

public static class Distance
{
    private const double MillimetresPerMil = 0.0254;

    /// <summary>The distance between two board positions, which are in mils.</summary>
    public static string Between(double x1, double y1, double x2, double y2)
    {
        var mils = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
        return string.Create(CultureInfo.InvariantCulture, $"{mils * MillimetresPerMil:0.00} mm / {mils:0} mil");
    }
}
