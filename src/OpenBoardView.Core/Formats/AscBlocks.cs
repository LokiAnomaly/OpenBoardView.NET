namespace OpenBoardView.Core.Formats;

/// <summary>The line layouts shared by BDV files and the separate .asc files.</summary>
internal static class AscBlocks
{
    private static Side Location(string text) => text == "(T)" ? Side.Top : Side.Bottom;

    public static void Point(BoardFile file, byte[] line)
    {
        var r = new LineReader(line);
        file.Outline.Add(RawLines.Thousandths(r.Real(), r.Real()));
    }

    /// <param name="spacedNames">In PINS.ASC a pin name may contain spaces and ends at two of them.</param>
    public static void PartOrPin(BoardFile file, byte[] line, bool spacedNames)
    {
        if (line.AsSpan().StartsWith("Part"u8))
        {
            var p = new LineReader(line.AsSpan(4));
            var name = p.Word();
            file.Parts.Add(new Part { Name = name, Side = Location(p.Word()) });
            return;
        }
        if (file.Parts.Count == 0) throw new InvalidDataException("A pin comes before the first part.");
        var r = new LineReader(line);
        r.Int(); // id
        if (spacedNames) r.WordUntilTwoSpaces(); else r.Word();
        var position = RawLines.Thousandths(r.Real(), r.Real());
        r.Int(); // layer
        var net = r.Word();
        file.Pins.Add(new Pin
        {
            Part = file.Parts.Count, Position = position, Net = net, Probe = r.Int(),
            Side = file.Parts[^1].Side, Radius = 0.5,
        });
        file.Parts[^1].PinIndex = file.Pins.Count;
    }

    public static void Nail(BoardFile file, byte[] line)
    {
        var r = new LineReader(line.AsSpan(1)); // the first character is a marker
        var probe = r.Int();
        var position = RawLines.Thousandths(r.Real(), r.Real());
        r.Int(); // type
        r.Word(); // grid
        var side = Location(r.Word());
        r.Word(); // net id
        file.Nails.Add(new Nail { Probe = probe, Position = position, Side = side, Net = r.Word() });
    }
}
