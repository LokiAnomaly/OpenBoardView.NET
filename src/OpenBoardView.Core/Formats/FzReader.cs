using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace OpenBoardView.Core.Formats;

/// <summary>
/// Port of FileFormats/FZFile.cpp. FZ files are usually encrypted with RC6 and the key is not part
/// of this program: the user enters it, as with the original.
/// </summary>
public static class FzReader
{
    public const int KeyWords = 44;
    private const string FzParity = "01101010001001101101000111000100010001001101";
    private const string CaeParity = "10100101111110000111010110001000101011011100";

    /// <summary>Reads a key written as 44 numbers such as "0x12345678, 0x9abcdef0, …".</summary>
    public static uint[]? ParseKey(string? text)
    {
        var words = (text ?? "").Split([',', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length != KeyWords) return null;
        var key = new uint[KeyWords];
        for (var i = 0; i < KeyWords; i++)
        {
            var word = words[i].StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? words[i][2..] : words[i];
            if (!uint.TryParse(word, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out key[i])) return null;
        }
        return key;
    }

    /// <param name="cae">ASRock .cae files are built the same way but take a different key.</param>
    public static bool IsValidKey(uint[]? key, bool cae = false) =>
        key is { Length: KeyWords } &&
        !key.Where((word, i) => (~BitOperations.PopCount(word) & 1) != (cae ? CaeParity : FzParity)[i] - '0').Any();

    public static BoardFile Read(byte[] data, uint[]? key = null, bool cae = false)
    {
        if (data.Length <= 6) throw new InvalidDataException("The file is too short.");
        var buffer = (byte[])data.Clone();
        // A few files are only compressed, not encrypted.
        if (!(buffer[4] == 0x78 && buffer[5] is 0x9c or 0xda))
        {
            var kind = cae ? "CAE" : "FZ";
            if (!IsValidKey(key, cae))
                throw new InvalidDataException($"This {kind} file is encrypted. Enter a valid {kind} key under Settings.");
            Decrypt(buffer, key!);
        }

        var length = BitConverter.ToUInt32(buffer, buffer.Length - 4);
        if (length == 0 || length > buffer.Length)
            throw new InvalidDataException("The file could not be decoded. Check the FZ key.");
        var split = buffer.Length - (int)length + 4;
        var content = Inflate(buffer, 4, split);
        var description = Inflate(buffer, split, (int)length);
        return Parse(content, description);
    }

    /// <summary>RC6 in a feedback mode: one byte per block, keyed by the last 16 encrypted bytes.</summary>
    private static void Decrypt(byte[] data, uint[] key)
    {
        const int rounds = 20;
        uint a = 0, b = 0, c = 0, d = 0;
        Span<byte> last = stackalloc byte[16];
        for (var pos = 0; pos < data.Length; pos++)
        {
            b += key[0];
            d += key[1];
            for (var i = 1; i <= rounds; i++)
            {
                var t = BitOperations.RotateLeft(b * (2 * b + 1), 5);
                var u = BitOperations.RotateLeft(d * (2 * d + 1), 5);
                a = BitOperations.RotateLeft(a ^ t, (int)u) + key[2 * i];
                c = BitOperations.RotateLeft(c ^ u, (int)t) + key[2 * i + 1];
                (a, b, c, d) = (b, c, d, a);
            }
            a += key[2 * rounds + 2];

            var encrypted = data[pos];
            data[pos] = (byte)(encrypted ^ a);
            last[1..].CopyTo(last);
            last[15] = encrypted;
            a = BitConverter.ToUInt32(last);
            b = BitConverter.ToUInt32(last[4..]);
            c = BitConverter.ToUInt32(last[8..]);
            d = BitConverter.ToUInt32(last[12..]);
        }
    }

    private static byte[] Inflate(byte[] data, int offset, int count)
    {
        count = Math.Min(count, data.Length - offset);
        if (offset < 0 || count <= 0) throw new InvalidDataException("The file could not be decoded. Check the FZ key.");
        using var zlib = new ZLibStream(new MemoryStream(data, offset, count), CompressionMode.Decompress);
        var output = new MemoryStream();
        zlib.CopyTo(output);
        return output.ToArray();
    }

    private static BoardFile Parse(byte[] content, byte[] description)
    {
        var file = new BoardFile { HasPadSizes = true };
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var multiplier = 1f;
        var block = 0;

        foreach (var line in LineReader.Lines(content))
        {
            if (line.AsSpan().SequenceEqual("UNIT:millimeters"u8)) multiplier = 25.4f;
            // Some files use a comma as the decimal separator.
            var fields = Text(line).Replace(',', '.').Split('!').Select(f => f.TrimStart()).ToArray();
            string Field(int i) => i < fields.Length ? fields[i] : "";
            double Real(int i) => double.TryParse(Field(i), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

            if (line[0] == 'A')
            {
                block = Field(1) switch
                {
                    var h when h.StartsWith("REFDES", StringComparison.Ordinal) => 1,
                    var h when h.StartsWith("NET_NAME", StringComparison.Ordinal) => 2,
                    var h when h.StartsWith("TESTVIA", StringComparison.Ordinal) => 3,
                    var h when h.StartsWith("GRAPHIC_DATA_NAME", StringComparison.Ordinal) => 4,
                    var h when h.StartsWith("CLASS", StringComparison.Ordinal) => 5,
                    var h when h.StartsWith("LOGOInfo", StringComparison.Ordinal) => 6,
                    var h when h.StartsWith("UnDrawSym", StringComparison.Ordinal) => 7,
                    _ => -1,
                };
                continue;
            }
            if (line[0] != 'S') continue;

            switch (block)
            {
                case 1: // S!REFDES!COMP_INSERTION_CODE!SYM_NAME!SYM_MIRROR!SYM_ROTATE!
                    file.Parts.Add(new Part { Name = Field(1), Side = Field(4) == "YES" ? Side.Bottom : Side.Top });
                    ids[Field(1)] = file.Parts.Count;
                    break;
                case 2: // S!NET_NAME!REFDES!PIN_NUMBER!PIN_NAME!PIN_X!PIN_Y!TEST_POINT!RADIUS!
                {
                    if (!ids.TryGetValue(Field(2), out var part))
                        throw new InvalidDataException($"A pin refers to the unknown part \"{Field(2)}\".");
                    var number = Field(3);
                    file.Pins.Add(new Pin
                    {
                        Net = Field(1),
                        Part = part,
                        Number = number,
                        // Some files number every pin 0 and put the real position in the name.
                        Name = number.Length == 0 || number == "0" ? Field(4) : null,
                        Position = new BoardPoint((int)(Real(5) * multiplier), (int)(Real(6) * multiplier)),
                        Probe = (int)Real(7),
                        Radius = Real(8) * multiplier,
                        Side = file.Parts[part - 1].Side,
                    });
                    break;
                }
                case 3: // S!Y!NET_NAME!REFDES!PIN_NUMBER!PIN_NAME!VIA_X!VIA_Y!TEST_POINT!RADIUS!
                    file.Nails.Add(new Nail
                    {
                        Net = Field(2),
                        Position = new BoardPoint((int)(Real(6) * multiplier), (int)(Real(7) * multiplier)),
                        Side = Field(8) == "T" ? Side.Top : Side.Bottom,
                    });
                    break;
            }
        }
        if (block == 0 || file.Pins.Count == 0)
            throw new InvalidDataException("No board data found. Check the FZ key.");

        for (var i = 0; i < file.Pins.Count; i++) file.Parts[file.Pins[i].Part - 1].PinIndex = i;
        AddManufacturerCodes(file, ids, description);

        BoardFile.OutlineAroundPins(file, 20);
        return file;
    }

    /// <summary>Tab separated: part number, description, quantity, locations. Two header lines.</summary>
    private static void AddManufacturerCodes(BoardFile file, Dictionary<string, int> ids, byte[] description)
    {
        foreach (var line in LineReader.Lines(description).Skip(2))
        {
            if (line[0] == 's') continue;
            var fields = Text(line).Split('\t');
            if (fields.Length < 4) continue;
            foreach (var location in fields[3].Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (ids.TryGetValue(location, out var id))
                    file.Parts[id - 1].ManufacturerCode = fields[1].TrimStart();
        }
    }

    private static string Text(byte[] line)
    {
        try { return new UTF8Encoding(false, true).GetString(line); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(line); }
    }
}
