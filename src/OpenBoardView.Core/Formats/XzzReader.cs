using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;

namespace OpenBoardView.Core.Formats;

/// <summary>XZZPCB files (XZZPCBFile.cpp). The parts in them are DES encrypted with a key the user supplies.</summary>
public static class XzzReader
{
    private const uint Scale = 10000;
    private const int OutlineLayer = 28;

    private static ReadOnlySpan<byte> Magic => "XZZPCB"u8;

    public static bool Matches(byte[] data)
    {
        if (data.Length < 6) return false;
        if (data.AsSpan(0, 6).SequenceEqual(Magic)) return true;
        if (data.Length <= 0x10 || data[0x10] == 0) return false;
        for (var i = 0; i < 6; i++)
            if ((data[i] ^ data[0x10]) != Magic[i]) return false;
        return true;
    }

    /// <summary>A key written as 0x… or in decimal; 0 if it is neither.</summary>
    public static ulong ParseKey(string? text)
    {
        text = text?.Trim() ?? "";
        return text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? ulong.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex) ? hex : 0
            : ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
    }

    /// <summary>The same check as the original: odd parity in every byte but the highest.</summary>
    public static bool IsValidKey(ulong key)
    {
        for (var i = 0; i < 8; i++)
        {
            var ones = BitOperations.PopCount((uint)(key >> (i * 8)) & 0xff);
            var expected = i < 7 ? 0 : 1;
            if (ones % 2 != expected) return false;
        }
        return true;
    }

    public static BoardFile Read(byte[] source, ulong key)
    {
        if (!IsValidKey(key))
            throw new InvalidDataException("This XZZPCB file is encrypted. Enter a valid XZZPCB key under Settings.");
        try
        {
            return Parse((byte[])source.Clone(), key);
        }
        catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException("The file is damaged or the XZZPCB key is wrong.", e);
        }
    }

    private static uint U32(ReadOnlySpan<byte> data, long at) =>
        BinaryPrimitives.ReadUInt32LittleEndian(data[checked((int)at)..]);

    private static ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> data, long at, long length) =>
        data.Slice(checked((int)at), checked((int)length));

    private static BoardFile Parse(byte[] data, ulong key)
    {
        if (data[0x10] != 0)
        {
            var mask = data[0x10];
            var end = data.AsSpan().IndexOf("v6v6555v6v6"u8);
            if (end < 0) end = data.Length;
            for (var i = 0; i < end; i++) data[i] ^= mask;
        }

        var main = U32(data, 0x20) + 0x20L;
        var netData = U32(data, 0x28) + 0x20L;

        var nets = new Dictionary<uint, string>();
        var netBlock = Slice(data, netData + 4, U32(data, netData));
        for (long at = 0; at < netBlock.Length;)
        {
            var size = U32(netBlock, at);
            nets[U32(netBlock, at + 4)] = LineReader.Decode(Slice(netBlock, at + 8, size - 8L));
            at += size;
        }

        var file = new BoardFile();
        using var des = DES.Create();
        var keyBytes = new byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(keyBytes, key);
        des.Key = keyBytes;

        var stop = main + 4 + U32(data, main);
        for (var at = main + 4; at < stop;)
        {
            var type = data[checked((int)at)];
            var size = U32(data, at + 1);
            var block = Slice(data, at + 5, size);
            at += 5 + size;
            switch (type)
            {
                case 0x01: Arc(file, block); break;
                case 0x05: Line(file, block); break;
                case 0x07:
                {
                    var plain = new byte[block.Length];
                    var whole = block.Length / 8 * 8;
                    des.DecryptEcb(block[..whole], plain, PaddingMode.None);
                    Part(file, plain, nets);
                    break;
                }
                case 0x09: TestPad(file, block, nets); break;
            }
        }

        // The outline starts at the origin.
        if (file.Segments.Count > 0)
        {
            var left = file.Segments.Min(s => Math.Min(s.From.X, s.To.X));
            var bottom = file.Segments.Min(s => Math.Min(s.From.Y, s.To.Y));
            BoardPoint Move(BoardPoint p) => new(p.X - left, p.Y - bottom);
            for (var i = 0; i < file.Segments.Count; i++)
                file.Segments[i] = (Move(file.Segments[i].From), Move(file.Segments[i].To));
            foreach (var pin in file.Pins) pin.Position = Move(pin.Position);
        }
        return file;
    }

    private static void Line(BoardFile file, ReadOnlySpan<byte> block)
    {
        if (U32(block, 0) != OutlineLayer) return;
        BoardPoint At(ReadOnlySpan<byte> b, int offset) =>
            new((int)(U32(b, offset) / Scale), (int)(U32(b, offset + 4) / Scale));
        file.Segments.Add((At(block, 4), At(block, 12)));
    }

    private static void Arc(BoardFile file, ReadOnlySpan<byte> block)
    {
        const int points = 10;
        if (U32(block, 0) != OutlineLayer) return;
        double x = U32(block, 4) / Scale, y = U32(block, 8) / Scale, radius = U32(block, 12) / Scale;
        int from = (int)(U32(block, 16) / Scale), to = (int)(U32(block, 20) / Scale);
        if (from > to) (from, to) = (to, from);
        if (to - from > 180) from += 360;
        double start = from * (Math.PI / 180), step = (to * (Math.PI / 180) - start) / (points - 1);
        BoardPoint On(double angle) => new((int)(x + radius * Math.Cos(angle)), (int)(y + radius * Math.Sin(angle)));
        var previous = On(start);
        for (var i = 1; i < points; i++)
        {
            var next = On(start + i * step);
            file.Segments.Add((previous, next));
            previous = next;
        }
    }

    private static void Part(BoardFile file, ReadOnlySpan<byte> data, Dictionary<uint, string> nets)
    {
        var size = U32(data, 0);
        long at = 22;
        at += 4 + U32(data, at); // group name
        if (data[checked((int)at)] != 0x06) throw new InvalidDataException("The file is damaged or the XZZPCB key is wrong.");
        at += 31;
        var length = U32(data, at);
        var part = new Part { Name = LineReader.Decode(Slice(data, at + 4, length)), Side = Side.Top };
        at += 4 + length;

        var pins = new List<Pin>();
        while (at < size + 4L)
        {
            var type = data[checked((int)at++)];
            if (type is 0x01 or 0x05 or 0x06) at += U32(data, at) + 4L;
            else if (type == 0x09)
            {
                var end = at + U32(data, at) + 4;
                var nameLength = U32(data, at + 24);
                var name = LineReader.Decode(Slice(data, at + 28, nameLength));
                var net = nets.GetValueOrDefault(U32(data, at + 28 + nameLength + 32), "");
                pins.Add(new Pin
                {
                    Position = new((int)(U32(data, at + 8) / Scale), (int)(U32(data, at + 12) / Scale)),
                    Part = file.Parts.Count + 1,
                    Side = Side.Top,
                    Net = net == "NC" ? "UNCONNECTED" : net,
                    Number = name,
                    Name = name,
                    Radius = 0.5,
                });
                at = end;
            }
        }
        file.Pins.AddRange(pins);
        part.PinIndex = file.Pins.Count;
        file.Parts.Add(part);
    }

    /// <summary>Each test pad becomes a dummy part of its own.</summary>
    private static void TestPad(BoardFile file, ReadOnlySpan<byte> block, Dictionary<uint, string> nets)
    {
        var name = LineReader.Decode(Slice(block, 24, U32(block, 20)));
        var net = nets.GetValueOrDefault(U32(block, block.Length - 4), "");
        file.Pins.Add(new Pin
        {
            Position = new((int)(U32(block, 4) / Scale), (int)(U32(block, 8) / Scale)),
            Part = file.Parts.Count + 1,
            Side = Side.Top,
            Net = net is "UNCONNECTED" or "NC" ? "" : net,
            Number = name,
            Radius = 0.5,
        });
        file.Parts.Add(new Part { Name = BoardFile.TestPadPart + name, Side = Side.Top, PinIndex = file.Pins.Count });
    }
}
