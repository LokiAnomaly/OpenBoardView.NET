namespace OpenBoardView.Core.Formats;

/// <summary>Tebo-ICT View boards. The binary layout is read by <see cref="TvwParser"/>.</summary>
public static class TvwReader
{
    private const int TopLayer = 1, BottomLayer = 2, SignalLayer = 3, PlaneLayer = 4, DrillLayer = 11;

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
        AddCopper(file, tvw, used);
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

    private static void AddCopper(BoardFile file, TvwData tvw, HashSet<(TvwLayer, int)> used)
    {
        string Net(int net) => net >= 0 && net < tvw.Nets.Count ? tvw.Nets[net] : "";
        foreach (var source in tvw.Layers)
        {
            foreach (var hole in source.Type == DrillLayer ? source.Holes : [])
                if (hole.Tool >= 0 && hole.Tool < source.Tools.Count)
                    file.Vias.Add(new(Mil(hole.At), source.Tools[hole.Tool] / 200.0, Net(hole.Net)));

            if (source.Type is not (TopLayer or BottomLayer or SignalLayer or PlaneLayer) ||
                source.Lines.Count + source.Arcs.Count == 0) continue;
            var layer = file.LayerOf(source.Name.Length > 0 ? source.Name : $"Layer {file.Layers.Count + 1}",
                SideOf(source));
            double Width(int shape) => shape >= 0 && shape < source.ShapeSizes.Count
                ? Math.Min(Math.Abs((double)source.ShapeSizes[shape].X), Math.Abs((double)source.ShapeSizes[shape].Y)) / 100
                : 5;
            foreach (var line in source.Lines)
                file.AddTrace(Mil(line.From), Mil(line.To), Width(line.Shape), layer, Net(line.Net));
            foreach (var arc in source.Arcs)
            {
                if (arc.Radius <= 0 || !float.IsFinite(arc.Start) || !float.IsFinite(arc.Sweep)) continue;
                var points = CadShapes.ArcPoints((arc.Centre.X / 100.0, arc.Centre.Y / 100.0), arc.Radius / 100.0,
                    arc.Start * Math.PI / 180, Math.Clamp(arc.Sweep, -360, 360) * Math.PI / 180);
                for (var i = 0; i + 1 < points.Count; i++)
                    file.AddTrace(CadShapes.Point(points[i]), CadShapes.Point(points[i + 1]), Width(arc.Shape), layer,
                        Net(arc.Net));
            }
        }
        if (file.Vias.Count == 0) AddViaPads(file, tvw, used);
    }

    /// <summary>
    /// Some files have no drill data: their vias are the drilled pads of the outer layers that no part uses.
    /// </summary>
    private static void AddViaPads(BoardFile file, TvwData tvw, HashSet<(TvwLayer, int)> used)
    {
        var seen = new HashSet<BoardPoint>();
        foreach (var layer in tvw.Layers)
        {
            if (layer.Type is not (TopLayer or BottomLayer)) continue;
            for (var i = 0; i < layer.Pads.Count; i++)
            {
                var pad = layer.Pads[i];
                if (pad.Hole && !used.Contains((layer, i)) && seen.Add(Mil(pad.At)))
                    file.Vias.Add(new(Mil(pad.At), RadiusOf(layer, pad), NetOf(tvw, pad)));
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
