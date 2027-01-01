using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenBoardView.Core;

/// <summary>The voltage that a rail's name states, such as +3V3, PP1V05_S0, +12V or VCC1.8V.</summary>
public static partial class RailVoltage
{
    [GeneratedRegex(@"^(?:\+|PP|\+?V(?:CC|DD)?_?)?(\d{1,2})(?:V(\d{0,3})|\.(\d{1,3})V)(?![0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();

    // Signals that are only named after a rail.
    [GeneratedRegex(@"_(EN|PG|PGOOD|PWRGD|SENSE|SNS|FB)(_|$)", RegexOptions.IgnoreCase)]
    private static partial Regex Signal();

    /// <returns>The voltage, or null when the name does not clearly state one.</returns>
    public static double? Of(string net)
    {
        var match = Pattern().Match(net);
        if (!match.Success || Signal().IsMatch(net)) return null;
        var decimals = match.Groups[2].Value + match.Groups[3].Value;
        return double.Parse($"{match.Groups[1].Value}.{decimals}0", CultureInfo.InvariantCulture);
    }
}
