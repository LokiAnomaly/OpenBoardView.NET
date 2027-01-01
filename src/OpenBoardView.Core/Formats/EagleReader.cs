using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace OpenBoardView.Core.Formats;

/// <summary>
/// Eagle boards (.brd) in the XML form of Eagle 6 and later. Copper pours are not shown.
/// </summary>
public static class EagleReader
{
    private const double MilPerMm = 1000 / 25.4;
    private const string EdgeLayer = "20";

    public static bool Matches(ReadOnlySpan<byte> data)
    {
        var head = data[..Math.Min(data.Length, 1024)];
        return head.IndexOf("<?xml"u8) >= 0 && (head.IndexOf("<eagle "u8) >= 0 || head.IndexOf("eagle.dtd"u8) >= 0);
    }

    public static BoardFile Read(byte[] data)
    {
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(data),
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            document = XDocument.Load(reader);
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"Cannot read this Eagle file: {ex.Message}");
        }
        var board = document.Root?.Element("drawing")?.Element("board")
            ?? throw new InvalidDataException("This Eagle file holds no board. Open the .brd, not the schematic.");

        var file = new BoardFile { HasPadSizes = true };
        foreach (var item in board.Element("plain")?.Elements() ?? [])
            Outline(file, item, p => (p.X * MilPerMm, p.Y * MilPerMm), mirrored: false);

        // Libraries can share a name; the urn tells them apart.
        var packages = new Dictionary<(string, string, string), XElement>();
        foreach (var library in board.Element("libraries")?.Elements("library") ?? [])
            foreach (var package in library.Element("packages")?.Elements("package") ?? [])
                packages[(Text(library, "name"), Text(library, "urn"), Text(package, "name"))] = package;

        var nets = new Dictionary<(string Element, string Pad), string>();
        foreach (var signal in board.Element("signals")?.Elements("signal") ?? [])
            foreach (var contact in signal.Elements("contactref"))
                nets[(Text(contact, "element"), Text(contact, "pad"))] = Text(signal, "name");

        Copper(file, board);

        var missing = 0;
        foreach (var element in board.Element("elements")?.Elements("element") ?? [])
        {
            var key = (Text(element, "library"), Text(element, "library_urn"), Text(element, "package"));
            if (!packages.TryGetValue(key, out var package)) { missing++; continue; }
            Element(file, element, package, nets);
        }
        if (missing > 0) file.Warnings.Add($"{missing} parts have no package in the file and were left out.");
        if (file.Pins.Count == 0) throw new InvalidDataException("The Eagle board has no pads.");
        return file;
    }

    private static void Copper(BoardFile file, XElement board)
    {
        foreach (var signal in board.Element("signals")?.Elements("signal") ?? [])
        {
            var net = Text(signal, "name");
            foreach (var via in signal.Elements("via"))
            {
                var diameter = Number(via, "diameter");
                if (diameter <= 0) diameter = Number(via, "drill") * 1.5;
                file.Vias.Add(new(CadShapes.Point((Number(via, "x") * MilPerMm, Number(via, "y") * MilPerMm)),
                    diameter * MilPerMm / 2, net));
            }
            foreach (var wire in signal.Elements("wire"))
            {
                // 1 is the top, 16 the bottom; others between are inner layers. 19 marks what is not yet routed.
                var number = (int)Number(wire, "layer");
                if (number is < 1 or > 16) continue;
                var layer = file.LayerOf(number == 1 ? "Top" : number == 16 ? "Bottom" : $"Layer {number}",
                    number == 1 ? Side.Top : number == 16 ? Side.Bottom : Side.Both);
                var points = WirePoints(wire, p => (p.X * MilPerMm, p.Y * MilPerMm), mirrored: false);
                for (var i = 0; i + 1 < points.Count; i++)
                    file.AddTrace(CadShapes.Point(points[i]), CadShapes.Point(points[i + 1]),
                        Number(wire, "width") * MilPerMm, layer, net);
            }
        }
    }

    private static void Element(BoardFile file, XElement element, XElement package,
        Dictionary<(string, string), string> nets)
    {
        var name = Text(element, "name");
        var (degrees, mirrored) = Rotation(element);
        var turn = degrees * Math.PI / 180;
        double cos = Math.Cos(turn), sin = Math.Sin(turn), x = Number(element, "x"), y = Number(element, "y");

        // Turn, then mirror for a part on the bottom.
        (double X, double Y) Place((double X, double Y) p)
        {
            var across = p.X * cos - p.Y * sin;
            return ((x + (mirrored ? -across : across)) * MilPerMm, (y + p.X * sin + p.Y * cos) * MilPerMm);
        }

        var part = new Part
        {
            Name = name,
            ManufacturerCode = $"{Text(element, "value")} {Text(element, "package")}".Trim(),
            Side = mirrored ? Side.Bottom : Side.Top,
        };

        var pins = new List<(Pin Pin, bool Through)>();
        foreach (var item in package.Elements())
        {
            var through = item.Name.LocalName == "pad";
            if (!through && item.Name.LocalName != "smd")
            {
                Outline(file, item, Place, mirrored);
                continue;
            }
            var pad = Text(item, "name");
            double diameter;
            if (through)
            {
                diameter = Number(item, "diameter");
                // Without one, the size comes from the design rules. This is close enough to draw.
                if (diameter <= 0) diameter = Number(item, "drill") * 1.5;
            }
            else diameter = Math.Min(Number(item, "dx"), Number(item, "dy"));

            var onBottom = (Text(item, "layer") == "16") != mirrored;
            pins.Add((new Pin
            {
                Position = CadShapes.Point(Place((Number(item, "x"), Number(item, "y")))),
                Side = through ? Side.Both : onBottom ? Side.Bottom : Side.Top,
                Net = nets.GetValueOrDefault((name, pad), "UNCONNECTED"),
                Number = pad,
                Radius = diameter * MilPerMm / 2,
            }, through));
        }

        if (pins.Count == 0) return; // logos, frames and the like
        CadShapes.Finish(part, pins);
        file.Parts.Add(part);
        foreach (var (pin, _) in pins)
        {
            pin.Part = file.Parts.Count;
            file.Pins.Add(pin);
        }
    }

    /// <summary>Adds a line or circle to the outline if it is on the dimension layer.</summary>
    private static void Outline(BoardFile file, XElement item,
        Func<(double X, double Y), (double X, double Y)> place, bool mirrored)
    {
        if (Text(item, "layer") != EdgeLayer) return;
        if (item.Name.LocalName == "circle")
        {
            CadShapes.Arc(file, place((Number(item, "x"), Number(item, "y"))), Number(item, "radius") * MilPerMm,
                0, 2 * Math.PI);
            return;
        }
        if (item.Name.LocalName != "wire") return;

        var points = WirePoints(item, place, mirrored);
        for (var i = 0; i + 1 < points.Count; i++) CadShapes.Line(file, points[i], points[i + 1]);
    }

    /// <summary>The ends of a wire, with the points between them if it is curved.</summary>
    private static List<(double X, double Y)> WirePoints(XElement wire,
        Func<(double X, double Y), (double X, double Y)> place, bool mirrored)
    {
        var from = place((Number(wire, "x1"), Number(wire, "y1")));
        var to = place((Number(wire, "x2"), Number(wire, "y2")));
        var sweep = Number(wire, "curve") * Math.PI / 180;
        if (mirrored) sweep = -sweep;
        double dx = to.X - from.X, dy = to.Y - from.Y;
        if (Math.Abs(sweep) < 1e-6 || dx == 0 && dy == 0) return [from, to];
        // The centre lies on the line across the middle of the chord.
        var offset = 0.5 / Math.Tan(sweep / 2);
        var centre = ((from.X + to.X) / 2 - dy * offset, (from.Y + to.Y) / 2 + dx * offset);
        var radius = Math.Sqrt(dx * dx + dy * dy) / (2 * Math.Abs(Math.Sin(sweep / 2)));
        return CadShapes.ArcPoints(centre, radius, Math.Atan2(from.Y - centre.Item2, from.X - centre.Item1), sweep);
    }

    /// <summary>From text such as "R90" or "MR270".</summary>
    private static (double Degrees, bool Mirrored) Rotation(XElement element)
    {
        var text = Text(element, "rot");
        var digits = text.TrimStart('S', 'M', 'R');
        double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var degrees);
        return (double.IsFinite(degrees) ? degrees : 0, text[..(text.Length - digits.Length)].Contains('M'));
    }

    private static string Text(XElement element, string attribute) => element.Attribute(attribute)?.Value ?? "";

    private static double Number(XElement element, string attribute) =>
        double.TryParse(Text(element, attribute), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)
            ? v : 0;
}
