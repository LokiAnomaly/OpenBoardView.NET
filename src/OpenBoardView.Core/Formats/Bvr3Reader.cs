namespace OpenBoardView.Core.Formats;

/// <summary>Port of FileFormats/BVR3File.cpp (BVRAW_FORMAT_3).</summary>
public static class Bvr3Reader
{
    public static bool Matches(ReadOnlySpan<byte> data) => data.IndexOf("BVRAW_FORMAT_3"u8) >= 0;

    private static Pin NewPin() => new() { Net = "UNCONNECTED", Radius = 0.5 };

    public static BoardFile Read(byte[] data)
    {
        var file = new BoardFile();
        var pin = NewPin();
        string name = "";
        var side = Side.Both;
        var throughHole = false;
        BoardPoint origin = default;
        var segments = new List<(BoardPoint From, BoardPoint To)>();

        foreach (var line in LineReader.Lines(data))
        {
            var space = Array.IndexOf(line, (byte)' ');
            var keyword = LineReader.Decode(space < 0 ? line : line.AsSpan(0, space));
            var r = new LineReader(line.AsSpan(space < 0 ? line.Length : space + 1));
            Side? Sided(string text) => text switch { "T" => Side.Top, "B" => Side.Bottom, "O" => Side.Both, _ => null };
            static BoardPoint Point(ref LineReader r) => new((int)r.Real(), (int)r.Real());

            switch (keyword)
            {
                case "PART_NAME": name = r.Word(); break;
                case "PART_SIDE": side = Sided(r.Word()) ?? side; break;
                case "PART_ORIGIN": origin = Point(ref r); break;
                case "PART_MOUNT": throughHole = r.Word() != "SMD"; break;
                case "PIN_NUMBER": pin.Number = r.Word(); break;
                case "PIN_NAME": pin.Name = r.Word(); break;
                case "PIN_SIDE": pin.Side = Sided(r.Word()) ?? pin.Side; break;
                case "PIN_ORIGIN":
                {
                    var at = Point(ref r);
                    pin.Position = new BoardPoint(at.X + origin.X, at.Y + origin.Y);
                    break;
                }
                case "PIN_RADIUS": pin.Radius = r.Real(); break;
                case "PIN_NET": pin.Net = r.Word(); break;
                case "PIN_END":
                    pin.Part = file.Parts.Count + 1;
                    file.Pins.Add(pin);
                    pin = NewPin();
                    break;
                case "PART_END":
                    file.Parts.Add(new Part { Name = name, Side = side, ThroughHole = throughHole, PinIndex = file.Pins.Count });
                    (name, side, throughHole, origin) = ("", Side.Both, false, default);
                    break;
                case "OUTLINE_POINTS":
                    while (!r.AtEnd)
                    {
                        var before = r.Position;
                        var at = Point(ref r);
                        if (r.Position == before) break;
                        file.Outline.Add(at);
                    }
                    break;
                case "OUTLINE_SEGMENTED":
                    while (!r.AtEnd)
                    {
                        var before = r.Position;
                        var segment = (Point(ref r), Point(ref r));
                        if (r.Position == before) break;
                        segments.Add(segment);
                    }
                    Chain(file.Outline, segments);
                    break;
            }
        }
        if (file.Parts.Count == 0 && file.Outline.Count == 0) throw new InvalidDataException("No BVR3 data found.");
        return file;
    }

    /// <summary>Joins loose outline segments into one polygon, taking the nearest where none connects.</summary>
    private static void Chain(List<BoardPoint> outline, List<(BoardPoint From, BoardPoint To)> segments)
    {
        static int Distance(BoardPoint a, BoardPoint b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
        if (segments.Count == 0) return;
        var (start, end) = segments[0];
        segments.RemoveAt(0);
        outline.Add(start);
        outline.Add(end);
        while (start != end && segments.Count > 0)
        {
            var exact = segments.FindIndex(s => s.From == end || s.To == end);
            if (exact >= 0)
            {
                end = segments[exact].From == end ? segments[exact].To : segments[exact].From;
                outline.Add(end);
                segments.RemoveAt(exact);
                continue;
            }
            var nearest = 0;
            for (var i = 1; i < segments.Count; i++)
                if (Math.Min(Distance(end, segments[i].From), Distance(end, segments[i].To)) <
                    Math.Min(Distance(end, segments[nearest].From), Distance(end, segments[nearest].To)))
                    nearest = i;
            var (from, to) = segments[nearest];
            int closing = Distance(end, start), first = Distance(end, from), second = Distance(end, to);
            if (closing <= first && closing <= second)
            {
                outline.Add(start);
                break;
            }
            if (first > second) (from, to) = (to, from);
            outline.Add(from);
            outline.Add(to);
            end = to;
            segments.RemoveAt(nearest);
        }
    }
}
