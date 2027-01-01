using System.Globalization;

namespace OpenBoardView.Core.Formats;

/// <summary>Altium PCB saved as text (ADFile.cpp).</summary>
public static class AdReader
{
    private enum Block { None, Net, Component, Pad, Track, Arc }

    private sealed record Component(int Id, string Name, string Layer);

    private sealed record Pad(int Net, int Part, string Number, int X, int Y, double Radius, bool ThroughHole);

    public static bool Matches(byte[] data) =>
        data.AsSpan().IndexOf("|KIND=Protel_Advanced_PCB"u8) >= 0 && data.AsSpan().IndexOf("Binary"u8) < 0;

    public static BoardFile Read(byte[] data)
    {
        var file = new BoardFile();
        var nets = new Dictionary<int, string>();
        var components = new List<Component>();
        var pads = new List<Pad>();
        var netCount = 0;
        var copper = new List<string>();
        var block = Block.None;

        foreach (var bytes in LineReader.Lines(data))
        {
            var line = LineReader.Decode(bytes);
            // Copper is read at the end, when all net names are known. The outline is handled below.
            if (line.Contains("RECORD=Track") || line.Contains("RECORD=Arc") || line.Contains("RECORD=Via"))
                copper.Add(line);
            if (line.Contains("RECORD=Track")) block = Block.Track;
            if (line.Contains("RECORD=Net")) block = Block.Net;
            if (line.Contains("RECORD=Component")) block = Block.Component;
            if (line.Contains("RECORD=Pad")) block = Block.Pad;
            if (line.Contains("RECORD=Arc")) block = Block.Arc;

            switch (block)
            {
                case Block.Arc:
                    if (Text(line, "|LAYER=") == "KEEPOUT") AddArc(file, line);
                    break;

                case Block.Track:
                {
                    var layer = Text(line, "|LAYER=") ?? "";
                    var at = 0;
                    if (Number(line, "X1=", ref at, out var x1) && Number(line, "Y1=", ref at, out var y1) &&
                        Number(line, "X2=", ref at, out var x2) && Number(line, "Y2=", ref at, out var y2))
                    {
                        if (layer == "KEEPOUT")
                            file.Segments.Add((new((int)x1, (int)y1), new((int)x2, (int)y2)));
                        // As in the original, a track on another layer leaves the block open.
                        else if (!layer.Contains("OVERLAY") && !layer.StartsWith("MECHANICAL", StringComparison.Ordinal))
                            break;
                    }
                    block = Block.None;
                    break;
                }

                case Block.Net:
                    nets[Integer(line, "|ID=") + 1] = Text(line, "|NAME=") ?? "";
                    netCount++;
                    block = Block.None;
                    break;

                case Block.Component:
                    if (line.Contains("|ID="))
                    {
                        var id = Integer(line, "|ID=") + 1;
                        var name = Text(line, "|SOURCEDESIGNATOR=") ?? $"UNKNOWN-{id}";
                        components.Add(new(id, name.Length == 0 ? "UNKNOWN" : name, Text(line, "|LAYER=") ?? ""));
                    }
                    block = Block.None;
                    break;

                case Block.Pad:
                {
                    block = Block.None;
                    int x = 0, y = 0;
                    if (!line.Contains("|COMPONENT=") || !Number(line, "|X=", ref x, out var px) ||
                        !Number(line, "|Y=", ref y, out var py)) break;
                    int wide = 0, high = 0;
                    Number(line, "|XSIZE=", ref wide, out var width);
                    Number(line, "|YSIZE=", ref high, out var height);
                    pads.Add(new(line.Contains("|NET=") ? Integer(line, "|NET=") + 1 : 0,
                        Integer(line, "|COMPONENT=") + 1, Text(line, "|NAME=") ?? "", (int)px, (int)py,
                        width > 0 && height > 0 ? Math.Min(width, height) / 2 : 0,
                        Text(line, "|LAYER=") == "MULTILAYER"));
                    break;
                }
            }
        }

        // Altium has no net for unconnected pads, so one is added.
        nets[netCount + 1] = "UNCONNECTED";

        AddCopper(file, copper, nets);

        var byPart = pads.ToLookup(p => p.Part);
        var pins = new List<Pin>();
        foreach (var component in components)
        {
            var side = component.Layer switch { "TOP" => Side.Top, "BOTTOM" => Side.Bottom, _ => Side.Both };
            var part = new Part { Name = component.Name, Side = side };
            file.Parts.Add(part);
            foreach (var pad in byPart[component.Id])
            {
                part.ThroughHole |= pad.ThroughHole;
                pins.Add(new Pin
                {
                    Position = new(pad.X, pad.Y),
                    Part = file.Parts.Count,
                    Side = side,
                    Net = nets.GetValueOrDefault(pad.Net == 0 ? netCount + 1 : pad.Net, ""),
                    Number = pad.Number,
                    Radius = pad.Radius > 0 ? pad.Radius : 7,
                });
            }
            part.PinIndex = pins.Count;
        }
        file.Pins.AddRange(pins.OrderBy(p => Leading(p.Number!)));
        return file;
    }

    private static void AddCopper(BoardFile file, List<string> records, Dictionary<int, string> nets)
    {
        foreach (var line in records)
        {
            var net = line.Contains("|NET=") ? nets.GetValueOrDefault(Integer(line, "|NET=") + 1, "") : "UNCONNECTED";
            double Value(string key)
            {
                var at = 0;
                return Number(line, key, ref at, out var value) ? value : 0;
            }
            BoardPoint At(double x, double y) => new((int)Math.Round(x), (int)Math.Round(y));

            if (line.Contains("RECORD=Via"))
            {
                file.Vias.Add(new(At(Value("|X="), Value("|Y=")), Value("|DIAMETER=") / 2, net));
                continue;
            }
            var name = Text(line, "|LAYER=") ?? "";
            var side = name == "TOP" ? Side.Top : name == "BOTTOM" ? Side.Bottom : Side.Both;
            if (side == Side.Both && !name.StartsWith("MID", StringComparison.Ordinal)) continue;
            var layer = file.LayerOf(name, side);
            var width = Value("|WIDTH=");
            if (line.Contains("RECORD=Track"))
                file.AddTrace(At(Value("X1="), Value("Y1=")), At(Value("X2="), Value("Y2=")), width, layer, net);
            else
            {
                var start = Value("|STARTANGLE=") * Math.PI / 180;
                var sweep = Value("|ENDANGLE=") * Math.PI / 180 - start;
                if (sweep <= 0) sweep += 2 * Math.PI;
                var points = CadShapes.ArcPoints((Value("LOCATION.X="), Value("LOCATION.Y=")), Value("|RADIUS="), start,
                    Math.Min(sweep, 2 * Math.PI));
                for (var i = 0; i + 1 < points.Count; i++)
                    file.AddTrace(CadShapes.Point(points[i]), CadShapes.Point(points[i + 1]), width, layer, net);
            }
        }
    }

    /// <summary>The number a pin name starts with, or 0, like strtod.</summary>
    private static double Leading(string text)
    {
        var at = 0;
        return Number(text, "", ref at, out var value) ? value : 0;
    }

    /// <summary>The word after the first <paramref name="key"/>.</summary>
    private static string? Text(string line, string key)
    {
        var start = line.IndexOf(key, StringComparison.Ordinal);
        if (start < 0) return null;
        start += key.Length;
        while (start < line.Length && char.IsWhiteSpace(line[start])) start++;
        var end = start;
        while (end < line.Length && !char.IsWhiteSpace(line[end]) && line[end] != '|') end++;
        return line[start..end];
    }

    /// <summary>The number after <paramref name="key"/>, looking from <paramref name="at"/> on. Units are ignored.</summary>
    private static bool Number(string line, string key, ref int at, out double value)
    {
        value = 0;
        var start = line.IndexOf(key, at, StringComparison.Ordinal);
        if (start < 0) return false;
        start += key.Length;
        while (start < line.Length && char.IsWhiteSpace(line[start])) start++;
        var end = start;
        if (end < line.Length && line[end] is '-' or '+') end++;
        while (end < line.Length && (char.IsAsciiDigit(line[end]) || line[end] == '.')) end++;
        if (end + 1 < line.Length && line[end] is 'e' or 'E' &&
            (char.IsAsciiDigit(line[end + 1]) || line[end + 1] is '-' or '+'))
        {
            end += 2;
            while (end < line.Length && char.IsAsciiDigit(line[end])) end++;
        }
        double.TryParse(line.AsSpan(start, end - start), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        at = end;
        return true;
    }

    private static int Integer(string line, string key)
    {
        var at = 0;
        return Number(line, key, ref at, out var value) ? (int)value : 0;
    }

    private static void AddArc(BoardFile file, string line)
    {
        const double slice = 0.1;
        var at = 0;
        if (!Number(line, "LOCATION.X=", ref at, out var cx) || !Number(line, "LOCATION.Y=", ref at, out var cy) ||
            !Number(line, "RADIUS=", ref at, out var radius) || !Number(line, "STARTANGLE=", ref at, out var from) ||
            !Number(line, "ENDANGLE=", ref at, out var to)) return;
        from *= Math.PI / 180;
        to *= Math.PI / 180;
        var centre = new BoardPoint((int)cx, (int)cy);
        BoardPoint On(double angle) =>
            new((int)(centre.X + radius * Math.Cos(angle)), (int)(centre.Y + radius * Math.Sin(angle)));

        var previous = On(from);
        for (var angle = from + slice; angle < to; angle += slice)
        {
            var next = On(angle);
            file.Segments.Add((previous, next));
            previous = next;
        }
        file.Segments.Add((previous, On(to)));
    }
}
