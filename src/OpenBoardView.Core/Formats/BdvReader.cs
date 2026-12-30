namespace OpenBoardView.Core.Formats;

/// <summary>Port of FileFormats/BDVFile.cpp.</summary>
public static class BdvReader
{
    public static bool Matches(ReadOnlySpan<byte> data) =>
        data.IndexOf("dd:1.3?,r?-=bb"u8) >= 0 ||
        (data.IndexOf("<<format.asc>>"u8) >= 0 && data.IndexOf("<<pins.asc>>"u8) >= 0);

    /// <summary>Each byte is subtracted from a key that goes up by one on every line.</summary>
    public static byte[] Decode(byte[] data)
    {
        var result = (byte[])data.Clone();
        var key = 0xa0;
        for (var i = 0; i < result.Length; i++)
        {
            if (result[i] == '\r' && i + 1 < result.Length && result[i + 1] == '\n') key++;
            var x = result[i];
            if (x is not ((byte)'\r' or (byte)'\n' or 0)) x = (byte)(key - x);
            if (key > 285) key = 159;
            result[i] = x;
        }
        return result;
    }

    public static BoardFile Read(byte[] data)
    {
        var file = new BoardFile();
        var lines = RawLines.Split(Decode(data));
        var block = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = RawLines.Trim(lines[i]);
            if (line.Length == 0) continue;
            var header = line.AsSpan();
            if (header.SequenceEqual("<<format.asc>>"u8)) { block = 1; i += 8; continue; }
            if (header.SequenceEqual("<<pins.asc>>"u8)) { block = 2; i += 8; continue; }
            if (header.SequenceEqual("<<nails.asc>>"u8)) { block = 3; i += 7; continue; }
            if (block == 1) AscBlocks.Point(file, line);
            else if (block == 2) AscBlocks.PartOrPin(file, line, spacedNames: false);
            else if (block == 3) AscBlocks.Nail(file, line);
        }
        if (block == 0) throw new InvalidDataException("No BDV sections found.");
        return file;
    }
}
