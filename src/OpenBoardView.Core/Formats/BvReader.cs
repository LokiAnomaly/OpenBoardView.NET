using System.Buffers.Binary;

namespace OpenBoardView.Core.Formats;

/// <summary>
/// The older BoardView .bv files: an Access database with the tables Pin, Nail and Layout.
/// Port of FileFormats/BVFile.cpp from https://github.com/IamMrCupp/OpenBoardView (branch feat/bv-import).
/// </summary>
public static class BvReader
{
    public static bool Matches(ReadOnlySpan<byte> data) =>
        data.Length >= 0x18 && (data[4..].StartsWith("Standard Jet DB\0"u8) || data[4..].StartsWith("Standard ACE DB\0"u8));

    public static BoardFile Read(byte[] data)
    {
        if (data.Length < 3 * 4096) throw new InvalidDataException("This .bv file is too short.");
        if (BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0x14)) == 0)
            throw new InvalidDataException("This .bv file is an Access 97 database. Only Access 2000 and later are supported.");

        var database = new JetDatabase(data);
        var pins = database.Open("Pin") ?? throw new InvalidDataException(
            "No Pin table found: this database is not a boardview file, or it is encrypted.");

        var file = new BoardFile();
        ReadPins(file, pins);
        if (file.Pins.Count == 0) throw new InvalidDataException("The Pin table is empty.");
        if (database.Open("Layout") is { } layout) ReadOutline(file, layout);
        if (database.Open("Nail") is { } nails) ReadNails(file, nails);
        return file;
    }

    /// <summary>The tables store inches.</summary>
    private static int Mil(double inches) => (int)Math.Round(inches * 1000, MidpointRounding.AwayFromZero);

    private static void ReadPins(BoardFile file, JetDatabase.Table table)
    {
        int part = table.Find("Part"), side = table.Find("TB"), number = table.Find("Pin"), name = table.Find("Name"),
            x = table.Find("X"), y = table.Find("Y"), layer = table.Find("Layer"), net = table.Find("Net");
        if (part < 0 || x < 0 || y < 0) throw new InvalidDataException("The Pin table has no Part, X or Y column.");

        // One row per pin. The pins of a part need not be next to each other.
        var parts = new List<(string Name, List<Pin> Pins, bool Top)>();
        var places = new Dictionary<string, int>();
        foreach (var row in table.Rows)
        {
            if (row[part] is null || row[x] is null || row[y] is null) continue;
            var title = table.Text(row, part);
            var top = table.Text(row, side) == "(T)";
            if (!places.TryGetValue(title, out var place))
            {
                places[title] = place = parts.Count;
                parts.Add((title, [], top));
            }
            var pinNumber = (int)table.Number(row, number);
            var pinName = table.Text(row, name);
            parts[place].Pins.Add(new Pin
            {
                Position = new BoardPoint(Mil(table.Number(row, x)), Mil(table.Number(row, y))),
                Number = pinNumber > 0 ? pinNumber.ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
                Name = pinName.Length > 0 ? pinName : null,
                Net = table.Text(row, net),
                // Layer 1 is top, 2 bottom, and 0 a through-hole pin that is on both.
                Side = table.Number(row, layer, -1) == 0 ? Side.Both : top ? Side.Top : Side.Bottom,
            });
        }

        foreach (var (title, partPins, top) in parts)
        {
            file.Parts.Add(new Part { Name = title, Side = top ? Side.Top : Side.Bottom });
            foreach (var pin in partPins)
            {
                pin.Part = file.Parts.Count;
                file.Pins.Add(pin);
            }
        }
    }

    private static void ReadOutline(BoardFile file, JetDatabase.Table table)
    {
        int x = table.Find("X"), y = table.Find("Y"), group = table.Find("Group");
        if (x < 0 || y < 0) return;
        var points = table.Rows.Where(r => r[x] is not null && r[y] is not null)
            .Select(r => (Group: (int)table.Number(r, group), At: new BoardPoint(Mil(table.Number(r, x)), Mil(table.Number(r, y)))))
            .ToList();
        if (points.All(p => p.Group == points[0].Group)) file.Outline.AddRange(points.Select(p => p.At));
        else
            // Several lines: the end of one is not joined to the start of the next.
            for (var i = 1; i < points.Count; i++)
                if (points[i].Group == points[i - 1].Group)
                    file.Segments.Add((points[i - 1].At, points[i].At));
    }

    private static void ReadNails(BoardFile file, JetDatabase.Table table)
    {
        int x = table.Find("X"), y = table.Find("Y"), side = table.Find("TB"), net = table.Find("NetName");
        if (x < 0 || y < 0) return;
        foreach (var row in table.Rows)
        {
            if (row[x] is null || row[y] is null) continue;
            file.Nails.Add(new Nail
            {
                Probe = file.Nails.Count + 1,
                Position = new BoardPoint(Mil(table.Number(row, x)), Mil(table.Number(row, y))),
                Side = table.Text(row, side) == "(T)" ? Side.Top : Side.Bottom,
                Net = table.Text(row, net),
            });
        }

        // Shown as the pins of a dummy part for each side, as the other readers do.
        foreach (var face in (ReadOnlySpan<Side>)[Side.Bottom, Side.Top])
        {
            var nails = file.Nails.Where(n => n.Side == face).ToList();
            if (nails.Count == 0) continue;
            file.Parts.Add(new Part { Name = BoardFile.TestPadPart, Side = face });
            file.Pins.AddRange(nails.Select(n => new Pin
                { Position = n.Position, Side = face, Part = file.Parts.Count, Probe = n.Probe, Net = n.Net }));
        }
    }
}
