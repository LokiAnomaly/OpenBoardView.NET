namespace OpenBoardView.Core.Formats;

/// <summary>Port of FileFormats/BVRFile.cpp (BVRAW_FORMAT_1).</summary>
public static class BvrReader
{
    public static bool Matches(ReadOnlySpan<byte> data) => data.IndexOf("BVRAW_FORMAT_1"u8) >= 0;

    public static BoardFile Read(byte[] data)
    {
        var file = new BoardFile();
        var lines = RawLines.Split(data);
        var block = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = RawLines.Trim(lines[i]);
            if (line.Length == 0) continue;
            var header = line.AsSpan();
            var next = header.SequenceEqual("<<Layout>>"u8) ? 1 : header.SequenceEqual("<<Pin>>"u8) ? 2
                : header.SequenceEqual("<<Nail>>"u8) ? 3 : 0;
            if (next != 0) { block = next; i++; continue; }

            var r = new LineReader(line);
            if (block == 1)
            {
                var x = r.Real();
                r.Skip((byte)',');
                file.Outline.Add(RawLines.Thousandths(x, r.Real()));
            }
            else if (block == 2)
            {
                var name = r.Word();
                var side = r.Word() == "(T)" ? Side.Top : Side.Bottom;
                if (file.Parts.Count == 0 || file.Parts[^1].Name != name)
                    file.Parts.Add(new Part { Name = name, Side = side });
                r.Int(); // id
                var pinName = r.Word();
                var position = RawLines.Thousandths(r.Real(), r.Real());
                r.Int(); // layer
                file.Pins.Add(new Pin
                {
                    Part = file.Parts.Count, Name = pinName, Position = position, Net = r.Word(),
                    Side = side, Radius = 0.5,
                });
                file.Parts[^1].PinIndex = file.Pins.Count;
            }
            else if (block == 3)
            {
                var tab = Array.IndexOf(line, (byte)'\t');
                var n = new LineReader(line.AsSpan(tab < 0 ? line.Length : tab + 1));
                var position = RawLines.Thousandths(n.Real(), n.Real());
                n.Int(); // type
                n.Word(); // grid
                var side = n.Word() == "(T)" ? Side.Top : Side.Bottom;
                n.Word(); // net id
                file.Nails.Add(new Nail { Position = position, Side = side, Net = n.Word() });
            }
        }
        if (block == 0) throw new InvalidDataException("No BVR sections found.");
        return file;
    }
}
