using System.Buffers.Binary;

namespace OpenBoardView.Core.Formats;

/// <summary>Port of FileFormats/CSTFile.cpp, a binary format.</summary>
public static class CstReader
{
    public static BoardFile Read(byte[] data)
    {
        var at = 0;
        ReadOnlySpan<byte> Take(int count)
        {
            if (count < 0 || at < 0 || at + count > data.Length) throw new InvalidDataException("The CST file ends too early.");
            at += count;
            return data.AsSpan(at - count, count);
        }
        int Short() => BinaryPrimitives.ReadInt16LittleEndian(Take(2));
        int Byte() => (sbyte)Take(1)[0];
        string Text(int length) => LineReader.Decode(Take(length));

        var file = new BoardFile();
        var parts = Short();
        Take(4);
        Text(Short()); // section name
        for (var i = 0; i < parts; i++)
        {
            var name = Text(Byte());
            Take(4);
            var layer = Byte();
            file.Parts.Add(new Part { Name = name, Side = layer == 0x0c ? Side.Top : layer == 0x01 ? Side.Bottom : Side.Both });
            Take(6);
        }

        at -= 2;
        var netCount = Short();
        var nets = new List<string>();
        for (var i = 0; i < netCount; i++) nets.Add(Text(Byte()));

        // Pins without a part belong to this one.
        file.Parts.Add(new Part { Name = BoardFile.TestPadPart, Side = Side.Both, ThroughHole = true });

        var marker = data.AsSpan(at).IndexOf("CPad"u8);
        if (marker < 0) throw new InvalidDataException("The CST file has no pin section.");
        at += marker - 8;
        var pins = Short();
        Take(10);
        for (var i = 0; i < pins; i++)
        {
            var part = Short();
            var probe = Short();
            var net = Short();
            var position = new BoardPoint(Short(), Short());
            var owner = part >= 0 ? part + 1 : file.Parts.Count;
            if (owner > file.Parts.Count || net < 0 || net >= nets.Count)
                throw new InvalidDataException("A CST pin refers to a part or net that does not exist.");
            file.Pins.Add(new Pin
            {
                Part = owner, Probe = probe, Net = nets[net], Position = position,
                Side = file.Parts[owner - 1].Side, Radius = 0.5,
            });
            Take(6);
        }
        BoardFile.OutlineAroundPins(file, 20);
        return file;
    }
}
