namespace OpenBoardView.Core.Formats;

/// <summary>Port of FileFormats/BRD2File.cpp.</summary>
public static class Brd2Reader
{
    public static bool Matches(ReadOnlySpan<byte> data) =>
        data.IndexOf("BRDOUT:"u8) >= 0 && data.IndexOf("NETS:"u8) >= 0;

    public static BoardFile Read(byte[] data)
    {
        var file = new BoardFile();
        var nets = new Dictionary<int, string>();
        int block = 0, outlineCount = 0, netCount = 0, partCount = 0, pinCount = 0, nailCount = 0, maxY = 0;

        foreach (var line in LineReader.Lines(data))
        {
            var text = line.AsSpan();
            if (text.StartsWith("BRDOUT:"u8))
            {
                var h = new LineReader(text[7..]);
                block = 1; outlineCount = h.Int(); h.Int(); maxY = h.Int();
                continue;
            }
            if (text.StartsWith("NETS:"u8)) { block = 2; netCount = new LineReader(text[5..]).Int(); continue; }
            if (text.StartsWith("PARTS:"u8)) { block = 3; partCount = new LineReader(text[6..]).Int(); continue; }
            if (text.StartsWith("PINS:"u8)) { block = 4; pinCount = new LineReader(text[5..]).Int(); continue; }
            if (text.StartsWith("NAILS:"u8)) { block = 5; nailCount = new LineReader(text[6..]).Int(); continue; }

            var r = new LineReader(line);
            switch (block)
            {
                case 1:
                    file.Outline.Add(new BoardPoint(r.Int(), r.Int()));
                    break;
                case 2:
                {
                    var id = r.Int();
                    nets[id] = r.Word();
                    break;
                }
                case 3:
                    file.Parts.Add(new Part
                    {
                        Name = r.Word(),
                        P1 = new BoardPoint(r.Int(), r.Int()),
                        P2 = new BoardPoint(r.Int(), r.Int()),
                        PinIndex = r.Int(),
                        Side = SideOf(r.Int()),
                    });
                    break;
                case 4:
                {
                    var position = new BoardPoint(r.Int(), r.Int());
                    var net = r.Int();
                    file.Pins.Add(new Pin
                    {
                        Position = position,
                        Side = SideOf(r.Int()),
                        Net = nets.GetValueOrDefault(net, ""),
                        Probe = 1,
                    });
                    break;
                }
                case 5:
                {
                    var probe = r.Int();
                    var position = new BoardPoint(r.Int(), r.Int());
                    var net = nets.GetValueOrDefault(r.Int(), "UNCONNECTED");
                    var top = r.Int() == 1;
                    if (!top) position = position with { Y = maxY - position.Y };
                    file.Nails.Add(new Nail { Probe = probe, Position = position, Net = net, Side = top ? Side.Top : Side.Bottom });
                    break;
                }
            }
        }

        if (block == 0) throw new InvalidDataException("No BRD2 sections found.");
        if (file.Outline.Count != outlineCount || nets.Count != netCount || file.Parts.Count != partCount ||
            file.Pins.Count != pinCount || file.Nails.Count != nailCount)
            file.Warnings.Add("A section has a different number of entries than its header says.");

        AssignPins(file, maxY);
        AddTestPads(file);
        return file;
    }

    private static Side SideOf(int value) => value == 1 ? Side.Top : value == 2 ? Side.Bottom : Side.Both;

    private static void AssignPins(BoardFile file, int maxY)
    {
        var current = 0;
        for (var i = 0; i < file.Parts.Count; i++)
        {
            var part = file.Parts[i];
            var throughHole = true;
            if (part.Side == Side.Bottom)
            {
                part.P1 = part.P1 with { Y = maxY - part.P1.Y };
                part.P2 = part.P2 with { Y = maxY - part.P2.Y };
            }
            var end = i == file.Parts.Count - 1 ? file.Pins.Count : Math.Min(file.Parts[i + 1].PinIndex, file.Pins.Count);
            for (; current < end; current++)
            {
                var pin = file.Pins[current];
                pin.Part = i + 1;
                if (pin.Side != Side.Top) pin.Position = pin.Position with { Y = maxY - pin.Position.Y };
                if (pin.Side != Side.Both && pin.Side == part.Side) throughHole = false;
            }
            // All pins are through hole, so the part is one too.
            part.ThroughHole = throughHole;
            if (throughHole) part.Side = Side.Both;
        }
        if (current != file.Pins.Count) throw new InvalidDataException("Some pins belong to no part.");
    }

    private static void AddTestPads(BoardFile file)
    {
        file.Parts.Add(new Part { Name = BoardFile.TestPadPart, Side = Side.Bottom });
        file.Parts.Add(new Part { Name = BoardFile.TestPadPart, Side = Side.Top });
        foreach (var nail in file.Nails)
            file.Pins.Add(new Pin
            {
                Position = nail.Position,
                Side = nail.Side,
                Part = nail.Side == Side.Bottom ? file.Parts.Count - 1 : file.Parts.Count,
                Probe = nail.Probe,
                Net = nail.Net,
            });
    }
}
