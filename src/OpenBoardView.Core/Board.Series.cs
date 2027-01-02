namespace OpenBoardView.Core;

/// <summary>A net on the far side of a two-pin part that a signal or supply passes through.</summary>
public sealed record SeriesLink(string Net, Component Through);

public sealed partial class Board
{
    // Resistors, coils, ferrite beads and fuses, by the letters their names start with.
    private static readonly HashSet<string> Resistors = new(StringComparer.OrdinalIgnoreCase) { "R", "PR", "RS" };
    private static readonly HashSet<string> Conductors = new(StringComparer.OrdinalIgnoreCase)
        { "L", "PL", "LB", "FB", "F", "PF", "FS" };

    /// <summary>A net with more pins than this counts as a supply, whatever its name.</summary>
    private const int SupplyPins = 40;

    private static bool IsGroundLike(string net) => net.Contains("GND", StringComparison.OrdinalIgnoreCase) ||
                                                    net.Equals("GROUND", StringComparison.OrdinalIgnoreCase);

    private bool IsSupply(string net) => RailVoltage.Of(net) is not null || Nets[net].Count() > SupplyPins;

    /// <summary>
    /// Where a net probably goes on to, one part away. A guess from the part's name: the file does not say what a
    /// part is. A resistor between a supply and something else is left out, as it is a pull-up or a divider.
    /// </summary>
    public IReadOnlyList<SeriesLink> SeriesLinks(string net)
    {
        var links = new List<SeriesLink>();
        if (!IsConnected(net) || IsGroundLike(net)) return links;
        var seen = new HashSet<Component>();
        foreach (var pin in Nets[net])
        {
            var part = ComponentOf(pin);
            if (part.IsTestPads || part.Pins.Count != 2 || !seen.Add(part)) continue;
            var letters = new string(part.Name.TakeWhile(char.IsLetter).ToArray());
            var resistor = Resistors.Contains(letters);
            if (!resistor && !Conductors.Contains(letters)) continue;

            var other = (part.Pins[0] == pin ? part.Pins[1] : part.Pins[0]).Net;
            if (!IsConnected(other) || IsGroundLike(other) || other.Equals(net, StringComparison.OrdinalIgnoreCase))
                continue;
            if (resistor && IsSupply(net) != IsSupply(other)) continue;
            links.Add(new(other, part));
        }
        return links.OrderBy(l => l.Net, NaturalOrder.Instance).ThenBy(l => l.Through.Name, NaturalOrder.Instance)
            .ToList();
    }
}
