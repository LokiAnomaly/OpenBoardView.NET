namespace OpenBoardView.Core.Formats;

/// <summary>Tebo-ICT View boards. The binary layout is read by <see cref="TvwParser"/>.</summary>
public static class TvwReader
{
    private const int TopLayer = 1, BottomLayer = 2;

    // The length and the enciphered text "Tebo-ictview files.", which every file starts with.
    public static bool Matches(ReadOnlySpan<byte> data) => data.StartsWith("\u0013O95w-28ps49m 02v9o."u8);

    public static BoardFile Read(byte[] data)
    {
        if (!Matches(data)) throw new InvalidDataException("This is not a TVW file.");
        var tvw = new TvwParser(data).Parse();
        var file = new BoardFile { HasPadSizes = true };
        var used = new HashSet<(TvwLayer, int)>();
        var missing = 0;

        foreach (var source in tvw.Parts)
        {
            var part = new Part
            {
                Name = source.Name,
                ManufacturerCode = string.Join(' ',
                    new[] { source.Value, source.Description, source.Serial }.Where(s => s.Length > 0)),
                P1 = Mil(source.Min),
                P2 = Mil(source.Max),
                Side = source.Layer < tvw.Layers.Count ? SideOf(tvw.Layers[(int)source.Layer]) : Side.Both,
            };
            file.Parts.Add(part);

            var throughHole = source.Pins.Count > 0;
            foreach (var pin in source.Pins)
            {
                // The handle is eight times the pad's place in the layer the pin is on.
                var layer = pin.Layer < tvw.Layers.Count ? tvw.Layers[(int)pin.Layer] : null;
                var index = (int)(pin.Handle / 8);
                if (layer is null || index >= layer.Pads.Count) { missing++; continue; }
                var pad = layer.Pads[index];
                used.Add((layer, index));
                throughHole &= pad.Hole;
                file.Pins.Add(new Pin
                {
                    Position = Mil(pad.At),
                    Part = file.Parts.Count,
                    Side = SideOf(layer),
                    Net = NetOf(tvw, pad),
                    Number = pin.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Name = pin.Name.Length > 0 ? pin.Name : null,
                    Radius = RadiusOf(layer, pad),
                });
            }
            if (throughHole)
            {
                part.ThroughHole = true;
                part.Side = Side.Both;
            }
        }

        AddTestPads(file, tvw, used);
        if (file.Pins.Count == 0) throw new InvalidDataException("The file has no pins.");
        if (missing > 0) file.Warnings.Add($"{missing} pins have no pad and were left out.");
        return file;
    }

    /// <summary>Bare copper with a net that belongs to no part: what a probe can touch.</summary>
    private static void AddTestPads(BoardFile file, TvwData tvw, HashSet<(TvwLayer, int)> used)
    {
        foreach (var layer in tvw.Layers)
        {
            if (layer.Type is not (TopLayer or BottomLayer)) continue;
            var side = SideOf(layer);
            var part = 0;
            for (var i = 0; i < layer.Pads.Count; i++)
            {
                var pad = layer.Pads[i];
                var net = NetOf(tvw, pad);
                if (!pad.Exposed || !pad.Copper || net.Length == 0 || used.Contains((layer, i))) continue;
                if (part == 0)
                {
                    file.Parts.Add(new Part { Name = BoardFile.TestPadPart, Side = side });
                    part = file.Parts.Count;
                }
                var nail = new Nail { Probe = file.Nails.Count + 1, Position = Mil(pad.At), Side = side, Net = net };
                file.Nails.Add(nail);
                file.Pins.Add(new Pin
                {
                    Position = nail.Position,
                    Part = part,
                    Side = side,
                    Net = net,
                    Probe = nail.Probe,
                    Radius = RadiusOf(layer, pad),
                });
            }
        }
    }

    private static Side SideOf(TvwLayer layer) =>
        layer.Type == TopLayer ? Side.Top : layer.Type == BottomLayer ? Side.Bottom : Side.Both;

    private static string NetOf(TvwData tvw, TvwPad pad) =>
        pad.Net >= 0 && pad.Net < tvw.Nets.Count ? tvw.Nets[pad.Net] : "";

    /// <summary>Half the shorter side of the pad's shape, in mil.</summary>
    private static double RadiusOf(TvwLayer layer, TvwPad pad)
    {
        var size = layer.ShapeSizes[pad.Shape];
        return Math.Min(Math.Abs((double)size.X), Math.Abs((double)size.Y)) / 200;
    }

    private static BoardPoint Mil(TvwPoint p) => new((int)Math.Round(p.X / 100.0), (int)Math.Round(p.Y / 100.0));
}
