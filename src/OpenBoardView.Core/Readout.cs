using System.Globalization;

namespace OpenBoardView.Core;

/// <summary>Text for the line under the board.</summary>
public static class Readout
{
    /// <summary>A board position, given in mils, as the original shows it.</summary>
    public static string Position(double x, double y) => string.Format(CultureInfo.InvariantCulture,
        "Position: {0:0.000}\", {1:0.000}\" ({2:0.00}, {3:0.00} mm)", x / 1000, y / 1000, x * 0.0254, y * 0.0254);
}
