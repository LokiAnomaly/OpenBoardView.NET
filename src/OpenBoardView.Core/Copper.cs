namespace OpenBoardView.Core;

/// <param name="Side">Top or Bottom for the outer layers; Both for an inner one.</param>
public sealed record CopperLayer(string Name, Side Side);

/// <summary>A filled plane or pour. Holes are cut into the one outline.</summary>
public sealed record CopperArea(IReadOnlyList<BoardPoint> Points, int Layer, string Net);

/// <summary>A straight piece of copper; arcs are cut into these. In mil.</summary>
/// <param name="Layer">Index into <see cref="BoardFile.Layers"/>.</param>
public readonly record struct Trace(BoardPoint From, BoardPoint To, double Width, int Layer, string Net);

public readonly record struct Via(BoardPoint At, double Radius, string Net);
