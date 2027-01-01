using System.Globalization;
using System.Text;

namespace OpenBoardView.Core.Formats;

/// <summary>KiCad boards (.kicad_pcb), from KiCad 5 on. Zones show where the file has them filled.</summary>
public static class KiCadReader
{
    private const double MilPerMm = 1000 / 25.4;

    /// <summary>A list such as (at 1 2 90): its first word, the other words, and the lists inside it.</summary>
    private sealed class Node
    {
        public string Name = "";
        public readonly List<string> Words = [];
        public readonly List<Node> Lists = [];

        public Node? Find(string name) => Lists.FirstOrDefault(n => n.Name == name);
        public string Word(int i) => i < Words.Count ? Words[i] : "";
        public double Number(int i) =>
            double.TryParse(Word(i), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : 0;
    }

    public static bool Matches(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) data = data[3..];
        return data.TrimStart(" \t\r\n"u8).StartsWith("(kicad_pcb"u8);
    }

    public static BoardFile Read(byte[] data)
    {
        var root = Parse(Encoding.UTF8.GetString(data).TrimStart('\uFEFF'));
        var file = new BoardFile { HasPadSizes = true };

        // Older files name nets by number in places, so keep the table.
        var nets = new Dictionary<string, string>();
        foreach (var net in root.Lists.Where(n => n.Name == "net" && n.Words.Count >= 2)) nets[net.Word(0)] = net.Word(1);

        var testPads = new List<Pin>();
        foreach (var item in root.Lists)
        {
            if (item.Name is "footprint" or "module") Footprint(file, item, nets, testPads);
            else if (item.Name is "segment" or "arc" or "via") Copper(file, item, nets);
            else if (item.Name == "zone") Zone(file, item, nets);
            else Outline(file, item, p => (p.X * MilPerMm, -p.Y * MilPerMm));
        }
        if (file.Pins.Count == 0) throw new InvalidDataException("The KiCad board has no pads.");
        return file;
    }

    private static void Copper(BoardFile file, Node item, Dictionary<string, string> nets)
    {
        var node = item.Find("net");
        var net = node is null ? "" : node.Words.Count > 1 ? node.Word(1) : nets.GetValueOrDefault(node.Word(0), node.Word(0));
        if (net.Length == 0) net = "UNCONNECTED";
        (double X, double Y) At(string name) =>
            item.Find(name) is { } n ? (n.Number(0) * MilPerMm, -n.Number(1) * MilPerMm) : (0, 0);

        if (item.Name == "via")
        {
            file.Vias.Add(new(CadShapes.Point(At("at")), (item.Find("size")?.Number(0) ?? 0) * MilPerMm / 2, net));
            return;
        }
        var name = item.Find("layer")?.Word(0) ?? "";
        if (!name.EndsWith(".Cu", StringComparison.Ordinal)) return;
        var layer = file.LayerOf(name, name == "F.Cu" ? Side.Top : name == "B.Cu" ? Side.Bottom : Side.Both);
        var width = (item.Find("width")?.Number(0) ?? 0) * MilPerMm;
        var points = item.Name == "arc" && item.Find("mid") is not null
            ? ThroughThree(At("start"), At("mid"), At("end"))
            : [At("start"), At("end")];
        for (var i = 0; i + 1 < points.Count; i++)
            file.AddTrace(CadShapes.Point(points[i]), CadShapes.Point(points[i + 1]), width, layer, net);
    }

    private static void Zone(BoardFile file, Node zone, Dictionary<string, string> nets)
    {
        var number = zone.Find("net")?.Word(0) ?? "";
        var net = zone.Find("net_name")?.Word(0) ?? nets.GetValueOrDefault(number, number);
        if (net.Length == 0) net = "UNCONNECTED";
        foreach (var polygon in zone.Lists.Where(n => n.Name == "filled_polygon"))
        {
            // KiCad 5 names the layer once for the whole zone.
            var name = (polygon.Find("layer") ?? zone.Find("layer"))?.Word(0) ?? "";
            if (!name.EndsWith(".Cu", StringComparison.Ordinal)) continue;
            var points = polygon.Find("pts")?.Lists.Where(n => n.Name == "xy")
                .Select(n => CadShapes.Point((n.Number(0) * MilPerMm, -n.Number(1) * MilPerMm))).ToList() ?? [];
            if (points.Count < 3) continue;
            var layer = file.LayerOf(name, name == "F.Cu" ? Side.Top : name == "B.Cu" ? Side.Bottom : Side.Both);
            file.Areas.Add(new(points, layer, net));
        }
    }

    private static void Footprint(BoardFile file, Node footprint, Dictionary<string, string> nets, List<Pin> testPads)
    {
        var at = footprint.Find("at");
        double x = at?.Number(0) ?? 0, y = at?.Number(1) ?? 0;
        var turn = (at?.Number(2) ?? 0) * Math.PI / 180;
        double cos = Math.Cos(turn), sin = Math.Sin(turn);

        // KiCad's Y axis points down, so a counterclockwise turn on screen has this form.
        (double X, double Y) Place((double X, double Y) p) =>
            ((x + p.X * cos + p.Y * sin) * MilPerMm, -(y - p.X * sin + p.Y * cos) * MilPerMm);

        var side = footprint.Find("layer")?.Word(0) == "B.Cu" ? Side.Bottom : Side.Top;
        string Text(string property, string kind) =>
            footprint.Lists.FirstOrDefault(n => n.Name == "property" && n.Word(0) == property)?.Word(1)
            ?? footprint.Lists.FirstOrDefault(n => n.Name == "fp_text" && n.Word(0) == kind)?.Word(1) ?? "";

        var part = new Part
        {
            Name = Text("Reference", "reference"),
            ManufacturerCode = $"{Text("Value", "value")} {footprint.Word(0)}".Trim(),
            Side = side,
        };

        var pins = new List<(Pin Pin, bool Through)>();
        foreach (var item in footprint.Lists)
        {
            if (item.Name != "pad")
            {
                Outline(file, item, Place);
                continue;
            }
            var type = item.Word(1);
            var layers = item.Find("layers")?.Words ?? [];
            // Holes without copper, and openings for paste or mask only, are not pins.
            if (type == "np_thru_hole" || !layers.Any(l => l.EndsWith(".Cu", StringComparison.Ordinal))) continue;

            var pad = item.Find("at");
            var size = item.Find("size");
            var net = item.Find("net");
            var name = net is null ? "" : net.Words.Count > 1 ? net.Word(1) : nets.GetValueOrDefault(net.Word(0), net.Word(0));
            if (name.Length == 0 || name.StartsWith("unconnected-", StringComparison.Ordinal)) name = "UNCONNECTED";
            var through = type == "thru_hole";
            pins.Add((new Pin
            {
                Position = CadShapes.Point(Place((pad?.Number(0) ?? 0, pad?.Number(1) ?? 0))),
                Side = through ? Side.Both
                     : layers.Contains("B.Cu") ? Side.Bottom
                     : layers.Contains("F.Cu") ? Side.Top : side,
                Net = name,
                Number = item.Word(0),
                Name = item.Find("pinfunction")?.Word(0),
                Radius = Math.Min(size?.Number(0) ?? 0, size?.Number(1) ?? 0) * MilPerMm / 2,
            }, through));
        }

        if (pins.Count == 0) return; // logos and the like
        CadShapes.Finish(part, pins);
        file.Parts.Add(part);
        foreach (var (pin, _) in pins)
        {
            pin.Part = file.Parts.Count;
            file.Pins.Add(pin);
        }
    }

    /// <summary>Adds a drawing to the outline if it is on the layer for board edges.</summary>
    private static void Outline(BoardFile file, Node item, Func<(double X, double Y), (double X, double Y)> place)
    {
        if (item.Find("layer")?.Word(0) != "Edge.Cuts") return;
        (double X, double Y) Raw(string name) => item.Find(name) is { } n ? (n.Number(0), n.Number(1)) : (0, 0);

        switch (item.Name[(item.Name.IndexOf('_') + 1)..])
        {
            case "line":
                CadShapes.Line(file, place(Raw("start")), place(Raw("end")));
                break;
            case "rect":
            {
                var (a, c) = (Raw("start"), Raw("end"));
                (double, double)[] corners = [place(a), place((c.X, a.Y)), place(c), place((a.X, c.Y))];
                for (var i = 0; i < 4; i++) CadShapes.Line(file, corners[i], corners[(i + 1) % 4]);
                break;
            }
            case "circle":
            {
                var (centre, edge) = (place(Raw("center")), place(Raw("end")));
                var radius = Math.Sqrt(Math.Pow(edge.X - centre.X, 2) + Math.Pow(edge.Y - centre.Y, 2));
                CadShapes.Arc(file, centre, radius, 0, 2 * Math.PI);
                break;
            }
            case "arc" when item.Find("mid") is not null:
            {
                var arc = ThroughThree(place(Raw("start")), place(Raw("mid")), place(Raw("end")));
                for (var i = 0; i + 1 < arc.Count; i++) CadShapes.Line(file, arc[i], arc[i + 1]);
                break;
            }
            case "arc":
            {
                // KiCad 5: "start" is the centre and "end" where the arc begins; the angle is clockwise on screen.
                var (centre, from) = (place(Raw("start")), place(Raw("end")));
                var radius = Math.Sqrt(Math.Pow(from.X - centre.X, 2) + Math.Pow(from.Y - centre.Y, 2));
                var sweep = -(item.Find("angle")?.Number(0) ?? 0) * Math.PI / 180;
                CadShapes.Arc(file, centre, radius, Math.Atan2(from.Y - centre.Y, from.X - centre.X), sweep);
                break;
            }
            case "poly" or "curve":
            {
                var points = item.Find("pts")?.Lists.Where(n => n.Name == "xy")
                    .Select(n => place((n.Number(0), n.Number(1)))).ToList() ?? [];
                for (var i = 0; i + 1 < points.Count; i++) CadShapes.Line(file, points[i], points[i + 1]);
                if (item.Name.EndsWith("poly", StringComparison.Ordinal) && points.Count > 2)
                    CadShapes.Line(file, points[^1], points[0]);
                break;
            }
        }
    }

    private static List<(double X, double Y)> ThroughThree((double X, double Y) a, (double X, double Y) b,
        (double X, double Y) c)
    {
        var d = 2 * (a.X * (b.Y - c.Y) + b.X * (c.Y - a.Y) + c.X * (a.Y - b.Y));
        if (Math.Abs(d) < 1e-6) return [a, c];
        double aa = a.X * a.X + a.Y * a.Y, bb = b.X * b.X + b.Y * b.Y, cc = c.X * c.X + c.Y * c.Y;
        var centre = (X: (aa * (b.Y - c.Y) + bb * (c.Y - a.Y) + cc * (a.Y - b.Y)) / d,
                      Y: (aa * (c.X - b.X) + bb * (a.X - c.X) + cc * (b.X - a.X)) / d);
        double Angle((double X, double Y) p) => Math.Atan2(p.Y - centre.Y, p.X - centre.X);
        double Turn(double to) => ((to - Angle(a)) % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI);
        var sweep = Turn(Angle(c));
        if (Turn(Angle(b)) > sweep) sweep -= 2 * Math.PI; // the other way round, to pass the middle point
        var radius = Math.Sqrt(Math.Pow(a.X - centre.X, 2) + Math.Pow(a.Y - centre.Y, 2));
        return CadShapes.ArcPoints(centre, radius, Angle(a), sweep);
    }

    private static Node Parse(string text)
    {
        var open = new Stack<Node>();
        Node? root = null;
        var at = 0;
        var word = new StringBuilder();
        while (at < text.Length && root is null)
        {
            var c = text[at++];
            if (char.IsWhiteSpace(c)) continue;
            if (c == '(')
            {
                var node = new Node();
                if (open.TryPeek(out var parent)) parent.Lists.Add(node);
                open.Push(node);
                var from = at;
                while (at < text.Length && !char.IsWhiteSpace(text[at]) && text[at] is not ('(' or ')')) at++;
                node.Name = text[from..at];
                continue;
            }
            if (!open.TryPeek(out var current)) break;
            if (c == ')')
            {
                open.Pop();
                if (open.Count == 0) root = current;
                continue;
            }
            word.Clear();
            if (c == '"')
            {
                while (at < text.Length && text[at] != '"')
                {
                    if (text[at] == '\\' && at + 1 < text.Length) at++;
                    word.Append(text[at++]);
                }
                at++;
            }
            else
            {
                at--;
                while (at < text.Length && !char.IsWhiteSpace(text[at]) && text[at] is not ('(' or ')')) word.Append(text[at++]);
            }
            current.Words.Add(word.ToString());
        }
        return root ?? throw new InvalidDataException("The KiCad file ends too early.");
    }
}
