namespace OpenBoardView.Core;

/// <summary>
/// Keyboard shortcuts. A binding is written like "R, Period" or "Ctrl+O"; key names follow the original's.
/// </summary>
public sealed class KeyMap
{
    public static readonly IReadOnlyList<(string Action, string Label, string Keys)> Defaults =
    [
        ("Open", "Open a file", "Ctrl+O"),
        ("Quit", "Quit", "Ctrl+Q"),
        ("Search", "Search", "Ctrl+F, Slash"),
        ("Clear", "Clear the selection", "Escape"),
        ("Back", "Previous selection", "Alt+LeftArrow"),
        ("Forward", "Next selection", "Alt+RightArrow"),
        ("PanUp", "Pan up", "W, Keypad8"),
        ("PanDown", "Pan down", "S, Keypad2"),
        ("PanLeft", "Pan left", "A, Keypad4"),
        ("PanRight", "Pan right", "D, Keypad6"),
        ("ZoomIn", "Zoom in", "KeypadAdd, Equal"),
        ("ZoomOut", "Zoom out", "Minus, KeypadSubtract"),
        ("Center", "Fit the board", "X, F, Keypad5"),
        ("RotateCW", "Rotate clockwise", "R, Period, KeypadDecimal"),
        ("RotateCCW", "Rotate anticlockwise", "Comma, Keypad0"),
        ("Mirror", "Mirror", "M"),
        ("Measure", "Measure a distance", "N"),
        ("SaveImage", "Save the view as an image", "Ctrl+S"),
        ("NextTab", "Next board tab", "Ctrl+PageDown"),
        ("CloseTab", "Close the board tab", "Ctrl+F4"),
        ("Flip", "Change the board side", "Space"),
        ("PartList", "Part list", "K"),
        ("NetList", "Net list", "L"),
        ("TogglePins", "Show or hide pins", "P"),
        ("InfoPanel", "Show or hide the info panel", "I"),
        ("PdfSearch", "Find the selection in the PDF", "Ctrl+P"),
    ];

    private readonly Dictionary<string, string> _actions = new(StringComparer.OrdinalIgnoreCase);

    public KeyMap(IReadOnlyDictionary<string, string>? changes = null)
    {
        // The user's choices go last, so that they win over a default on the same key.
        foreach (var changed in new[] { false, true })
            foreach (var (action, _, keys) in Defaults)
            {
                var own = changes is not null && changes.ContainsKey(action);
                if (own != changed) continue;
                foreach (var chord in (own ? changes![action] : keys).Split(',', StringSplitOptions.RemoveEmptyEntries))
                    if (Normalize(chord) is { } normal) _actions[normal] = action;
            }
    }

    public string? ActionFor(string key, bool control, bool shift = false, bool alt = false) =>
        _actions.GetValueOrDefault(Chord(key, control, shift, alt));

    private static string Chord(string key, bool control, bool shift, bool alt) =>
        (control ? "Ctrl+" : "") + (alt ? "Alt+" : "") + (shift ? "Shift+" : "") + key;

    private static string? Normalize(string chord)
    {
        var parts = chord.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        bool Has(string modifier) => parts[..^1].Contains(modifier, StringComparer.OrdinalIgnoreCase);
        return Chord(parts[^1], Has("Ctrl"), Has("Shift"), Has("Alt"));
    }

    /// <summary>Turns an obv.conf value such as "ModCtrl~O|Slash" into "Ctrl+O, Slash".</summary>
    public static string FromObv(string value) => string.Join(", ", value
        .Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Select(binding => string.Join("+", binding.Split('~', StringSplitOptions.TrimEntries).Select(name => name switch
        {
            "ModCtrl" or "LeftCtrl" or "RightCtrl" => "Ctrl",
            "ModShift" or "LeftShift" or "RightShift" => "Shift",
            "ModAlt" or "LeftAlt" or "RightAlt" => "Alt",
            "Equals" => "Equal",
            _ => name,
        }))));
}
