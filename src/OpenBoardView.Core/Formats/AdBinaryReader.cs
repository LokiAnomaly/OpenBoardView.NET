using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace OpenBoardView.Core.Formats;

/// <summary>Binary Altium PcbDoc. The record layouts follow KiCad's Altium importer.</summary>
public static class AdBinaryReader
{
    private const int None = 0xFFFF;

    public static BoardFile Read(byte[] data)
    {
        var streams = CompoundFile.Read(data);
        byte[] Stream(string name) => streams.GetValueOrDefault(name + "/Data") ?? [];
        if (!streams.ContainsKey("Pads6/Data")) throw new InvalidDataException("Not an Altium PCB document.");

        var file = new BoardFile { HasPadSizes = true };
        var nets = Properties(Stream("Nets6")).Select(p => p.GetValueOrDefault("NAME", "")).ToList();
        string Net(int i) => i < nets.Count ? nets[i] : "UNCONNECTED";

        var components = Properties(Stream("Components6")).ToList();
        var pads = components.Select(_ => new List<(Pin Pin, bool Through)>()).ToList();
        foreach (var record in Records(Stream("Pads6"), 2, 6))
        {
            var (name, b) = (record[0], record[4]);
            if (b.Length < 49 || U16(b, 7) >= pads.Count) continue;
            var through = b[0] == 74;
            pads[U16(b, 7)].Add((new Pin
            {
                Position = At(b, 13),
                Number = name.Length > 1 ? Encoding.Latin1.GetString(name, 1, name.Length - 1) : "",
                Net = Net(U16(b, 3)),
                Side = through ? Side.Both : b[0] == 32 ? Side.Bottom : Side.Top,
                Radius = Math.Min(Mil(b, 21), Mil(b, 25)) / 2,
            }, through));
        }
        for (var i = 0; i < components.Count; i++)
        {
            if (pads[i].Count == 0) continue;
            var c = components[i];
            var name = c.GetValueOrDefault("SOURCEDESIGNATOR", "");
            var part = new Part
            {
                Name = name.Length > 0 ? name : $"UNKNOWN-{i + 1}",
                ManufacturerCode = c.GetValueOrDefault("PATTERN"),
                Side = c.GetValueOrDefault("LAYER") == "BOTTOM" ? Side.Bottom : Side.Top,
            };
            CadShapes.Finish(part, pads[i]);
            file.Parts.Add(part);
            foreach (var (pin, _) in pads[i])
            {
                pin.Part = file.Parts.Count;
                file.Pins.Add(pin);
            }
        }
        if (file.Pins.Count == 0) throw new InvalidDataException("The PCB document has no pads on components.");

        // 1 is the top layer, 32 the bottom one and those between are inside.
        int Layer(byte n) => file.LayerOf(n == 1 ? "TOP" : n == 32 ? "BOTTOM" : $"MID{n - 1}",
            n == 1 ? Side.Top : n == 32 ? Side.Bottom : Side.Both);

        foreach (var r in Records(Stream("Tracks6"), 4, 1))
        {
            var b = r[0];
            if (b.Length >= 33 && b[0] is >= 1 and <= 32)
                file.AddTrace(At(b, 13), At(b, 21), Mil(b, 29), Layer(b[0]), Net(U16(b, 3)));
        }
        foreach (var r in Records(Stream("Arcs6"), 1, 1))
        {
            var b = r[0];
            if (b.Length < 45 || b[0] is < 1 or > 32) continue;
            var points = Arc((Mil(b, 13), Mil(b, 17)), Mil(b, 21), Double(b, 25), Double(b, 33));
            for (var i = 0; i + 1 < points.Count; i++)
                file.AddTrace(points[i], points[i + 1], Mil(b, 41), Layer(b[0]), Net(U16(b, 3)));
        }
        foreach (var r in Records(Stream("Vias6"), 3, 1))
            if (r[0].Length >= 25) file.Vias.Add(new(At(r[0], 13), Mil(r[0], 21) / 2, Net(U16(r[0], 3))));

        // Poured copper and solid regions.
        foreach (var r in Records(Stream("Regions6"), 11, 1))
        {
            var b = r[0];
            if (b.Length < 22 || b[0] is < 1 or > 32) continue;
            int holes = U16(b, 14), length = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(18));
            if (length < 0 || length > b.Length - 26) continue;
            var properties = Parse(b.AsSpan(22, length));
            if (properties.GetValueOrDefault("KIND", "0") != "0") continue; // cutouts
            var at = 22 + length;
            List<BoardPoint> Loop()
            {
                var loop = new List<BoardPoint>();
                if (at + 4 > b.Length) return loop;
                var count = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at));
                at += 4;
                for (var i = 0; i < count && at + 16 <= b.Length; i++, at += 16)
                    loop.Add(new((int)(Double(b, at) / 10000), (int)(Double(b, at + 8) / 10000)));
                return loop;
            }
            var points = Loop();
            if (points.Count < 3) continue;
            var start = points[0];
            for (var h = 0; h < holes; h++)
            {
                var hole = Loop();
                if (hole.Count > 2) points.AddRange([.. hole, hole[0], start]); // cut in along a line of no width
            }
            file.Areas.Add(new(points, Layer(b[0]), Net(U16(b, 3))));
        }

        Outline(file, Properties(Stream("Board6")).FirstOrDefault(p => p.ContainsKey("VX0")));
        return file;
    }

    private static void Outline(BoardFile file, Dictionary<string, string>? board)
    {
        if (board is null) return;
        double Value(string key)
        {
            var text = board.GetValueOrDefault(key, "").Replace("mil", "");
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        }
        var points = new List<BoardPoint>();
        for (var i = 0; board.ContainsKey($"VX{i}"); i++)
        {
            var from = new BoardPoint((int)Value($"VX{i}"), (int)Value($"VY{i}"));
            points.Add(from);
            if (board.GetValueOrDefault($"KIND{i}") != "1") continue;
            var arc = Arc((Value($"CX{i}"), Value($"CY{i}")), Value($"R{i}"), Value($"SA{i}"), Value($"EA{i}"));
            // The arc is stored counterclockwise, whichever way the outline goes round.
            double Far(BoardPoint p) => Math.Pow(p.X - from.X, 2) + Math.Pow(p.Y - from.Y, 2);
            if (Far(arc[0]) > Far(arc[^1])) arc.Reverse();
            points.AddRange(arc);
        }
        for (var i = 0; i < points.Count; i++)
            if (points[i] != points[(i + 1) % points.Count]) file.Segments.Add((points[i], points[(i + 1) % points.Count]));
    }

    private static List<BoardPoint> Arc((double X, double Y) centre, double radius, double from, double to)
    {
        var sweep = (to - from) % 360;
        if (sweep <= 0) sweep += 360;
        return CadShapes.ArcPoints(centre, radius, from * Math.PI / 180, sweep * Math.PI / 180)
            .Select(CadShapes.Point).ToList();
    }

    private static int U16(byte[] b, int at) => BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at));
    private static double Mil(byte[] b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at)) / 10000.0;
    private static double Double(byte[] b, int at) => BinaryPrimitives.ReadDoubleLittleEndian(b.AsSpan(at));
    private static BoardPoint At(byte[] b, int at) => new((int)Math.Round(Mil(b, at)), (int)Math.Round(Mil(b, at + 4)));

    /// <summary>Records of one kind: a type byte, then parts that each start with their length.</summary>
    private static IEnumerable<byte[][]> Records(byte[] data, byte type, int parts)
    {
        var at = 0;
        while (at < data.Length && data[at++] == type)
        {
            var record = new byte[parts][];
            for (var i = 0; i < parts; i++)
            {
                if (at + 4 > data.Length) yield break;
                var length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at));
                at += 4;
                if (length < 0 || length > data.Length - at) yield break;
                record[i] = data[at..(at += length)];
            }
            yield return record;
        }
    }

    /// <summary>Records of "|NAME=value" text, each after its length.</summary>
    private static IEnumerable<Dictionary<string, string>> Properties(byte[] data)
    {
        for (var at = 0; at + 4 <= data.Length;)
        {
            var length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at)) & 0xFFFFFF;
            at += 4;
            if (length > data.Length - at) yield break;
            yield return Parse(data.AsSpan(at, length));
            at += length;
        }
    }

    private static Dictionary<string, string> Parse(ReadOnlySpan<byte> bytes)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in Encoding.Latin1.GetString(bytes).TrimEnd('\0').Split('|'))
            if (pair.IndexOf('=') is var equals and > 0) result[pair[..equals]] = pair[(equals + 1)..];
        return result;
    }
}
