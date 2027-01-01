using System.Buffers.Binary;

namespace OpenBoardView.Core.Formats;

// The layout of the Tebo-ICT View binary format, ported from src/TeboBoard.cpp of
// https://github.com/nitrocaster/eagleview, Copyright (c) 2019-2020 Pavel Kovalenko, MIT License (see NOTICE.md).
// Coordinates are kept as stored: hundredths of a mil.

internal readonly record struct TvwPoint(int X, int Y);

internal sealed record TvwPad(int Net, int Shape, TvwPoint At, bool Exposed, bool Copper, bool Hole);

internal readonly record struct TvwLine(int Net, int Shape, TvwPoint From, TvwPoint To);

internal readonly record struct TvwArc(int Net, int Shape, TvwPoint Centre, int Radius, float Start, float Sweep);

internal sealed record TvwHole(int Net, int Tool, TvwPoint At);

internal sealed class TvwLayer
{
    public string Name = "";
    public int Type;
    public List<TvwLine> Lines = [];
    public List<TvwArc> Arcs = [];
    /// <summary>For a drill layer: the size of each tool, and the holes.</summary>
    public List<uint> Tools = [];
    public List<TvwHole> Holes = [];
    public List<TvwPoint> ShapeSizes = [];
    public List<TvwPad> Pads = [];
}

internal sealed record TvwPin(uint Handle, uint Id, string Name, uint Layer);

internal sealed record TvwPart(
    string Name, TvwPoint Min, TvwPoint Max, string Value, string Description, string Serial, uint Layer,
    List<TvwPin> Pins);

internal sealed class TvwData
{
    public List<TvwLayer> Layers = [];
    public List<string> Nets = [];
    public List<TvwPart> Parts = [];
}

internal ref struct TvwParser(ReadOnlySpan<byte> data)
{
    private readonly ReadOnlySpan<byte> _data = data;
    private int _at;

    private ReadOnlySpan<byte> Take(int count)
    {
        if (count < 0 || count > _data.Length - _at) throw Bad("it ends too early");
        var result = _data.Slice(_at, count);
        _at += count;
        return result;
    }

    private readonly InvalidDataException Bad(string why) => new($"Cannot read this TVW file: {why} (at byte {_at}).");

    private void Expect(uint value)
    {
        var found = U32();
        if (found != value) throw Bad($"found {found} where {value} was expected");
    }

    private void Skip(int count) => Take(count);
    private byte U8() => Take(1)[0];
    private bool Bool() => U8() switch { 0 => false, 1 => true, var v => throw Bad($"{v} is not a yes or no") };
    private int S32() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
    private uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
    private TvwPoint Point() => new(S32(), S32());
    private float F32() => BinaryPrimitives.ReadSingleLittleEndian(Take(4));
    private string Text() => LineReader.Decode(Take(U8()));

    /// <summary>A number of records, which cannot be more than what is left of the file could hold.</summary>
    private int Count(int smallestRecord)
    {
        var count = U32();
        if (count > (uint)((_data.Length - _at) / smallestRecord)) throw Bad($"{count} records cannot fit");
        return (int)count;
    }

    public TvwData Parse()
    {
        var result = new TvwData();

        Text(); // type
        Expect(1);
        Text(); // customer
        Text(); // an empty string in most files, so a single zero byte
        Text(); // date
        Skip(3 + 3 * 4);
        var layers = Count(12);
        for (var i = 0; i < layers; i++) result.Layers.Add(Layer());

        for (var i = 0; i < 4; i++) Expect(0);
        var nets = Count(1);
        Expect((uint)nets);
        for (var i = 0; i < nets; i++) result.Nets.Add(Text());

        Probes();
        Fixtures();
        SkipUnknownBlock();

        var parts = Count(40);
        Skip(4);
        for (var i = 0; i < parts; i++) result.Parts.Add(Part());
        // Part drawings (decals) follow. A boardview does not need them.
        return result;
    }

    /// <summary>
    /// A block of unknown meaning before the parts. It is 48 or 50 bytes, then the number 10000 and 14 bytes.
    /// </summary>
    private void SkipUnknownBlock()
    {
        foreach (var head in (ReadOnlySpan<int>)[48, 50])
        {
            if (_at + head + 4 > _data.Length ||
                BinaryPrimitives.ReadUInt32LittleEndian(_data[(_at + head)..]) != 10000) continue;
            Skip(head + 4 + 14);
            return;
        }
        throw Bad("the block before the parts has an unknown layout");
    }

    private TvwLayer Layer()
    {
        uint kind = 0;
        for (var i = 0; i < 4 && kind == 0; i++) kind = U32();
        if (kind is not (1 or 3)) throw Bad($"unknown kind of layer {kind}");

        Expect(2);
        Expect(1);
        var name = Text();
        Text(); // first name
        Text(); // source file
        var layer = new TvwLayer { Name = name, Type = S32() };
        Skip(8); // colours
        if (kind == 1) Drills(layer);
        else Logic(layer);
        return layer;
    }

    private void Drills(TvwLayer layer)
    {
        Expect(0);
        Expect(0);
        var tools = Count(1);
        if (tools == 0) return; // an empty layer
        for (var i = 1; i < tools; i++)
        {
            Skip(1 + 1);
            layer.Tools.Add(U32());
            Skip(5 * 4 + 3);
        }
        if (U8() != 0) throw Bad("unexpected data before the drill holes");
        var holes = Count(13);
        Skip(4);
        for (var i = 0; i < 4; i++) Expect(0);
        for (var i = 0; i < holes; i++)
        {
            var code = U8();
            if (code == 0x08) layer.Holes.Add(new(S32(), (int)U32() - 1, Point()));
            else if (code is 0x0A or 0x0B) Skip(28); // slot
            else throw Bad($"unknown drill code {code}");
        }
    }

    private void Logic(TvwLayer layer)
    {
        var shapes = U32();
        if (shapes != 0)
        {
            if (shapes < 10 || shapes - 10 > (uint)(_data.Length - _at) / 16) throw Bad("bad shape count");
            for (var i = 10; i < shapes; i++) layer.ShapeSizes.Add(Shape());
        }

        if (layer.ShapeSizes.Count > 0)
        {
            var order = U32();
            if (order is not (1 or 2)) throw Bad($"unknown data order {order}");
            Expect(0);
            Expect(1);
            Pads(layer);
            Lines(layer);
            Arcs(layer);
            Surfaces();
            if (order == 2)
            {
                Skip(16);
                Lines(layer);
                Arcs(layer);
                Expect(0);
            }
        }

        var texts = Count(31);
        Skip(4);
        for (var i = 0; i < texts; i++)
        {
            Text();
            Skip(8 + 6 * 4 + 3 + 4);
        }
        if (texts > 0) Expect(0);
        Expect(7);
        TestPoints();
    }

    /// <summary>Returns the size of the shape.</summary>
    private TvwPoint Shape()
    {
        Expect(1);
        var size = Point();
        var type = U32();
        switch (type)
        {
            case 0: // round
            case 1: // rectangle
                Skip(8);
                break;
            case 3: // rounded rectangle
                Skip(8);
                break;
            case 5: // polygon
                Skip(4);
                Text();
                Skip(16);
                var items = Count(4);
                for (var i = 0; i < items; i++)
                {
                    var item = U32();
                    if (item == 2)
                    {
                        Skip(12);
                        Skip(Count(8) * 8);
                    }
                    else if (item == 5) Skip(3 * 4 + 2 * 8 + 4);
                    else throw Bad($"unknown shape item {item}");
                }
                break;
            default:
                throw Bad($"unknown shape {type}");
        }
        return size;
    }

    private void Pads(TvwLayer layer)
    {
        var count = Count(19);
        if (count == 0) return;
        Expect(2);
        layer.Pads.Capacity = count;
        for (var i = 0; i < count; i++)
        {
            var net = S32();
            var shape = U32() - 10;
            if (shape >= (uint)layer.ShapeSizes.Count) throw Bad("a pad has no shape");
            var at = Point();
            var exposed = Bool();
            var copper = Bool();
            var testPoint = U8();
            var hole = false;
            if (copper)
            {
                var extra = Bool();
                if (testPoint == 1) Skip(12);
                if (exposed || extra) Skip(16);
                hole = Bool();
                Skip(1);
                if (hole) Skip(7 + 8 + 1);
            }
            else if (exposed || testPoint == 1) throw Bad("unexpected pad without copper");
            layer.Pads.Add(new TvwPad(net, (int)shape, at, exposed, copper, hole));
        }
    }

    private void Lines(TvwLayer layer)
    {
        var count = Count(24);
        if (count == 0) return;
        Expect(0);
        for (var i = 0; i < count; i++)
            layer.Lines.Add(new(S32(), (int)U32() - 10, Point(), Point()));
    }

    private void Arcs(TvwLayer layer)
    {
        var count = Count(28);
        if (count == 0) return;
        Expect(0);
        for (var i = 0; i < count; i++)
            layer.Arcs.Add(new(S32(), (int)U32() - 10, Point(), S32(), F32(), F32()));
    }

    private void Surfaces()
    {
        var count = Count(16);
        if (count == 0) return;
        Expect(2);
        for (var i = 0; i < count; i++)
        {
            Skip(4); // net
            Skip(Count(8) * 8);
            Skip(4); // line width
            var voids = Count(8);
            if (voids == 0) continue;
            for (var v = 0; v < voids; v++)
            {
                Skip(4);
                Skip(Count(8) * 8);
            }
            Skip(4);
        }
    }

    private void TestPoints()
    {
        Skip(Count(39) * 39);
        Expect(0);
        Expect(4);
        for (var list = 0; list < 2; list++)
        {
            var count = Count(47);
            Skip(4);
            Skip(count * 47);
        }
        var nodes = Count(9);
        var flag = U32();
        Skip(nodes * 9);
        if (flag == 1)
            for (var i = 0; i < 3; i++) Expect(0);
    }

    private void Probes()
    {
        Expect(0);
        Expect(0);
        Expect(4);
        Text();
        Skip(4);
        var packs = Count(4);
        for (var pack = 0; pack < packs; pack++)
        {
            var probes = Count(40);
            for (var i = 0; i < probes; i++)
            {
                Skip(5);
                Text();
                Skip(15 * 4);
                if (Bool())
                {
                    FixtureData();
                    Skip(16);
                    var outlines = Count(12);
                    for (var o = 0; o < outlines; o++)
                    {
                        Skip(4);
                        PointList();
                        PointList();
                    }
                }
                Skip(4 + 3 + 1 + 3 * 4);
                PointList();
                PointList();
            }
        }
    }

    /// <summary>A number of points and the points. There are mostly two, but not always.</summary>
    private void PointList() => Skip(Count(8) * 8);

    private void FixtureData()
    {
        Skip(7 * 4 + 3);
        var items = Count(1);
        for (var i = 0; i < items; i++)
            if (Bool()) Skip(7 * 4);
        var boxes = Count(17);
        Skip(4 + 16);
        Skip(boxes * 17);
    }

    private void Fixtures()
    {
        var names = Count(1);
        for (var i = 0; i < names; i++) Text();
        Expect(7874);
        for (var i = 0; i < 8; i++) Text(); // grids
        for (var side = 0; side < 2; side++)
        {
            Expect(3);
            Text();
            Expect(0);
            var variants = Count(4);
            for (var i = 0; i < variants; i++)
            {
                Text();
                Text();
                if (!Bool()) continue; // a variant without data
                Skip(1);
                FixtureData();
            }
            Skip(8);
        }
    }

    private TvwPart Part()
    {
        var name = Text();
        TvwPoint min = Point(), max = Point();
        Skip(8 + 4 + 4 + 4); // position, angle, decal and type of part
        Expect(0);
        Skip(4); // height
        var hasSerial = Bool();
        var value = Text();
        Text(); // tolerances
        Text();
        var description = Text();
        var serial = "";
        if (hasSerial)
        {
            serial = Text();
            Expect(0);
        }
        var pins = new List<TvwPin>();
        var pinCount = Count(13);
        var layer = PinGroup(pins, pinCount);
        // A second group follows for a part with pins on two layers, such as an edge connector.
        var second = Count(13);
        if (second > 0) PinGroup(pins, second);
        return new TvwPart(name, min, max, value, description, serial, layer, pins);
    }

    /// <summary>The pins a part has on one layer. Returns that layer.</summary>
    private uint PinGroup(List<TvwPin> pins, int count)
    {
        var layer = U32();
        Expect(0);
        for (var i = 0; i < count; i++)
        {
            if (i > 0) Expect(0);
            var handle = U32();
            Expect(0);
            var id = U32();
            pins.Add(new TvwPin(handle, id, Text(), layer));
        }
        return layer;
    }
}
