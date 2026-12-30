using System.Globalization;

namespace OpenBoardView.Core;

/// <summary>The board's colours as RRGGBBAA, under the names the original uses in obv.conf.</summary>
public static class BoardColors
{
    // name, dark, light
    private static readonly (string Name, uint Dark, uint Light)[] Table =
    [
        ("backgroundColor", 0x000000ff, 0xffffffff),
        ("boardFillColor", 0x2a2a2aff, 0xddddddff),
        ("boardOutlineColor", 0xcc2222ff, 0x444444ff),
        ("partHullColor", 0x80808080, 0x80808080),
        ("partOutlineColor", 0x999999ff, 0x444444ff),
        ("partFillColor", 0x111111ff, 0xffffff77),
        ("partTextColor", 0xc0c0c0ff, 0x444444ff),
        ("partHighlightedColor", 0xffffffff, 0xff0000ff),
        ("partHighlightedFillColor", 0x333333ff, 0xf0f0f0ff),
        ("partHighlightedTextColor", 0x000000ff, 0xff3030ff),
        ("partHighlightedTextBackgroundColor", 0xcccc22ff, 0xffff00ff),
        ("pinDefaultColor", 0x4040ffff, 0x22aa33ff),
        ("pinGroundColor", 0x0300c3ff, 0x2222aaff),
        ("pinNotConnectedColor", 0xaaaaaaff, 0xaaaaaaff),
        ("pinTestPadColor", 0x888888ff, 0x888888ff),
        ("pinTestPadFillColor", 0x6c5b1fff, 0xd6c68dff),
        ("pinA1PadColor", 0xdd0000ff, 0xdd0000ff),
        ("pinDefaultTextColor", 0xccccccff, 0x666688ff),
        ("pinTextBackgroundColor", 0xffffff80, 0xffffff80),
        ("pinSelectedFillColor", 0x8888ffff, 0x8888ffff),
        ("pinSelectedTextColor", 0xffffffff, 0xffffffff),
        ("pinSameNetTextColor", 0x111111ff, 0x111111ff),
        ("pinHaloColor", 0xffffff88, 0x22ff2288),
        ("annotationPopupBackgroundColor", 0x888888ff, 0xeeeeeeff),
        ("annotationPopupTextColor", 0xffffffff, 0x000000ff),
        ("pinSelectedColor", 0x00ff00ff, 0x008800ff),
        ("pinSameNetFillColor", 0x9999ffff, 0x9999ffff),
        ("pinNetWebColor", 0xff888888, 0xff0000aa),
        ("pinNetWebOSColor", 0x8888ff88, 0x0000ff33),
        ("annotationBoxColor", 0xcccc22ff, 0xff0000aa),
        ("annotationStalkColor", 0xffffffff, 0x000000ff),
    ];

    public static IEnumerable<string> Names => Table.Select(c => c.Name);

    /// <summary>The colours the board view draws with, for the editor.</summary>
    public static IEnumerable<string> Editable => Names.Where(n => n != "pinSelectedColor");

    /// <summary>A name from obv.conf as words: pinSameNetFillColor is "Pin same net fill".</summary>
    public static string Label(string name)
    {
        var words = System.Text.RegularExpressions.Regex.Replace(name[..^"Color".Length], "(?<=[a-z0-9])(?=[A-Z])", " ")
            .ToLowerInvariant();
        return char.ToUpperInvariant(words[0]) + words[1..];
    }

    public static string Format(uint rgba) => $"0x{rgba:x8}";

    /// <summary>A theme's colours, with the given ones replaced.</summary>
    public static IReadOnlyDictionary<string, uint> For(bool light, IReadOnlyDictionary<string, string>? changes = null) =>
        Table.ToDictionary(c => c.Name, c =>
            changes is not null && changes.TryGetValue(c.Name, out var text) && TryParse(text, out var value)
                ? value : light ? c.Light : c.Dark);

    public static bool TryParse(string text, out uint rgba)
    {
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) text = text[2..];
        return uint.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgba);
    }
}
