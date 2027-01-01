namespace OpenBoardView.Core;

/// <summary>Coordinates are in mil (thou), as in the board files.</summary>
public readonly record struct BoardPoint(int X, int Y);

public enum Side { Both, Bottom, Top }

public sealed class Part
{
    public required string Name { get; init; }
    public string? ManufacturerCode { get; set; }
    public Side Side { get; set; }
    public bool ThroughHole { get; set; }
    /// <summary>Meaning depends on the format: the last pin (BRD) or the first pin (BRD2).</summary>
    public int PinIndex { get; set; }
    public BoardPoint P1 { get; set; }
    public BoardPoint P2 { get; set; }
}

public sealed class Pin
{
    public BoardPoint Position { get; set; }
    public int Probe { get; set; }
    /// <summary>1-based index into <see cref="BoardFile.Parts"/>.</summary>
    public int Part { get; set; }
    public Side Side { get; set; }
    public string Net { get; set; } = "";
    /// <summary>Pin number and name, where the format has them.</summary>
    public string? Number { get; set; }
    public string? Name { get; set; }
    /// <summary>In mil.</summary>
    public double Radius { get; set; } = 7;
}

public sealed class Nail
{
    public int Probe { get; set; }
    public BoardPoint Position { get; set; }
    public Side Side { get; set; }
    public string Net { get; set; } = "";
}

/// <summary>The contents of a board file, as read.</summary>
public sealed class BoardFile
{
    /// <summary>Name of the dummy parts that hold test pads.</summary>
    public const string TestPadPart = "...";

    public List<BoardPoint> Outline { get; } = [];

    /// <summary>Set when the pin radii are the real pad sizes and should be drawn as they are.</summary>
    public bool HasPadSizes { get; set; }
    /// <summary>The outline as separate lines, for formats that do not give it as one polygon.</summary>
    public List<(BoardPoint From, BoardPoint To)> Segments { get; } = [];
    public List<Part> Parts { get; } = [];
    public List<Pin> Pins { get; } = [];
    public List<Nail> Nails { get; } = [];
    /// <summary>Copper, for the formats that have it.</summary>
    public List<CopperLayer> Layers { get; } = [];
    /// <summary>Set when every copper layer should be on as the board opens, not only the side being viewed.</summary>
    public bool ShowAllLayers { get; set; }
    public List<Trace> Traces { get; } = [];
    public List<Via> Vias { get; } = [];
    public List<CopperArea> Areas { get; } = [];

    /// <summary>The place of a copper layer, which is added if it is new.</summary>
    internal int LayerOf(string name, Side side)
    {
        var at = Layers.FindIndex(l => l.Name == name);
        if (at >= 0) return at;
        Layers.Add(new(name, side));
        return Layers.Count - 1;
    }

    internal void AddTrace(BoardPoint from, BoardPoint to, double width, int layer, string net)
    {
        if (from != to) Traces.Add(new(from, to, width, layer, net));
    }

    /// <summary>Problems that did not stop the file from loading.</summary>
    public List<string> Warnings { get; } = [];

    /// <summary>A rectangle for formats that have no outline.</summary>
    internal static void OutlineAroundPins(BoardFile file, int margin)
    {
        if (file.Pins.Count == 0) throw new InvalidDataException("The file has no pins.");
        var b = Core.Bounds.Of(file.Pins.Select(p => p.Position).ToList());
        int l = (int)b.Left - margin, r = (int)b.Right + margin, d = (int)b.Bottom - margin, u = (int)b.Top + margin;
        file.Outline.AddRange([new(l, d), new(r, d), new(r, u), new(l, u), new(l, d)]);
    }
}
