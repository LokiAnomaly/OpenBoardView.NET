namespace OpenBoardView.Core;

/// <summary>Divides a height among lists: short ones get what they need, long ones share the rest.</summary>
public static class SpaceShare
{
    /// <param name="wanted">The full height of each list.</param>
    /// <param name="least">What a long list gets even when there is no room left.</param>
    /// <returns>How high each list may be, in the same order.</returns>
    public static double[] Split(double available, IReadOnlyList<double> wanted, double least)
    {
        var shares = new double[wanted.Count];
        var waiting = wanted.Count;
        foreach (var i in Enumerable.Range(0, wanted.Count).OrderBy(i => wanted[i]))
        {
            var fair = Math.Max(least, available / waiting--);
            shares[i] = Math.Min(wanted[i], fair);
            available -= shares[i];
        }
        return shares;
    }
}
