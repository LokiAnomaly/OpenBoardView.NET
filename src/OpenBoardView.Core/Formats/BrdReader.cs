namespace OpenBoardView.Core.Formats;

/// <summary>Port of FileFormats/BRDFile.cpp.</summary>
public static class BrdReader
{
    private static ReadOnlySpan<byte> Signature => [0x23, 0xe2, 0x63, 0x28];

    public static bool Matches(ReadOnlySpan<byte> data) =>
        data.StartsWith(Signature) ||
        (data.IndexOf("str_length:"u8) >= 0 && data.IndexOf("var_data:"u8) >= 0);

    public static BoardFile Read(byte[] data)
    {
        if (data.AsSpan().StartsWith(Signature)) data = Decode(data);
        var file = new BoardFile();
        var block = 0;
        int partCount = 0, pinCount = 0;

        foreach (var line in LineReader.Lines(data))
        {
            var header = line.AsSpan();
            if (header.SequenceEqual("str_length:"u8)) { block = 1; continue; }
            if (header.SequenceEqual("var_data:"u8)) { block = 2; continue; }
            if (header.SequenceEqual("Format:"u8) || header.SequenceEqual("format:"u8)) { block = 3; continue; }
            if (header.SequenceEqual("Parts:"u8) || header.SequenceEqual("Pins1:"u8)) { block = 4; continue; }
            if (header.SequenceEqual("Pins:"u8) || header.SequenceEqual("Pins2:"u8)) { block = 5; continue; }
            if (header.SequenceEqual("Nails:"u8)) { block = 6; continue; }

            var r = new LineReader(line);
            switch (block)
            {
                case 2:
                    r.Int(); // number of outline points
                    partCount = r.Int();
                    pinCount = r.Int();
                    break;
                case 3:
                    file.Outline.Add(new BoardPoint(r.Int(), r.Int()));
                    break;
                case 4:
                {
                    var name = r.Word();
                    var type = r.Int(); // type and layer
                    file.Parts.Add(new Part
                    {
                        Name = name,
                        ThroughHole = (type & 0xc) == 0,
                        Side = type == 1 || type is >= 4 and < 8 ? Side.Top
                             : type == 2 || type >= 8 ? Side.Bottom : Side.Both,
                        PinIndex = r.Int(),
                    });
                    break;
                }
                case 5:
                    file.Pins.Add(new Pin
                    {
                        Position = new BoardPoint(r.Int(), r.Int()),
                        Probe = r.Int(),
                        Part = r.Int(),
                        Net = r.Word(),
                    });
                    break;
                case 6:
                    file.Nails.Add(new Nail
                    {
                        Probe = r.Int(),
                        Position = new BoardPoint(r.Int(), r.Int()),
                        Side = r.Int() == 1 ? Side.Top : Side.Bottom,
                        Net = r.Word(),
                    });
                    break;
            }
        }

        if (block == 0) throw new InvalidDataException("No BRD sections found.");
        if (file.Parts.Count != partCount || file.Pins.Count != pinCount)
            file.Warnings.Add("The part or pin count differs from the file header.");

        // Lenovo variant: a pin without a net takes it from the nail with the same probe number.
        var nets = new Dictionary<int, string>();
        foreach (var nail in file.Nails) nets[nail.Probe] = nail.Net;
        foreach (var pin in file.Pins)
        {
            if (pin.Net.Length == 0) pin.Net = nets.GetValueOrDefault(pin.Probe, "");
            if (pin.Part < 1 || pin.Part > file.Parts.Count)
                throw new InvalidDataException($"A pin refers to part {pin.Part}, which does not exist.");
            pin.Side = file.Parts[pin.Part - 1].Side;
        }
        return file;
    }

    /// <summary>Encoded files have every byte except line breaks rotated left by two and inverted.</summary>
    public static byte[] Decode(byte[] data)
    {
        var result = new byte[data.Length];
        for (var i = 0; i < data.Length; i++)
        {
            var b = data[i];
            result[i] = b is (byte)'\r' or (byte)'\n' or 0 ? b : (byte)~((b << 2) | (b >> 6));
        }
        return result;
    }
}
