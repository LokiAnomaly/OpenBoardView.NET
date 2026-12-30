namespace OpenBoardView.Core.Formats;

/// <summary>Port of FileFormats/CADFile.cpp, the other kind of .cad file (not GenCAD).</summary>
public static class PanelCadReader
{
    public static bool Matches(ReadOnlySpan<byte> data) =>
        data.IndexOf("###Panel Added"u8) >= 0 && data.IndexOf("C_PIN"u8) >= 0;

    public static BoardFile Read(byte[] data)
    {
        var file = new BoardFile();
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var viaNet = "";
        // As in the original: a name containing "/" loses its first character.
        static string Net(string name) => name.Contains('/') ? name[1..] : name;

        foreach (var line in LineReader.Lines(data))
        {
            var text = line.AsSpan();
            var r = new LineReader(line);
            if (text.StartsWith("COMP"u8))
            {
                r.Word();
                var name = r.Word();
                for (var i = 0; i < 5; i++) r.Word();
                file.Parts.Add(new Part { Name = name, Side = r.Word() == "1" ? Side.Top : Side.Bottom });
                ids[name] = file.Parts.Count;
            }
            else if (text.StartsWith("C_PIN"u8))
            {
                r.Word();
                var reference = r.Word().Split('-')[0];
                if (!ids.TryGetValue(reference, out var part))
                    throw new InvalidDataException($"A pin refers to the unknown part \"{reference}\".");
                var position = RawLines.Thousandths(r.Real(), r.Real());
                r.Real();
                r.Real();
                r.Real();
                r.Word();
                file.Pins.Add(new Pin
                {
                    Part = part, Position = position, Net = Net(r.Word()),
                    Side = file.Parts[part - 1].Side, Radius = 0.5,
                });
            }
            else if (text.StartsWith("NET "u8))
            {
                r.Word();
                viaNet = Net(r.Word());
            }
            else if (text.StartsWith("N_VIA"u8))
            {
                r.Word();
                var position = RawLines.Thousandths(r.Real(), r.Real());
                r.Word();
                file.Nails.Add(new Nail { Net = viaNet, Position = position, Side = r.Real() == 1 ? Side.Top : Side.Bottom });
            }
        }
        BoardFile.OutlineAroundPins(file, 20);
        return file;
    }
}
