namespace OpenBoardView.Core;

public enum ViewOption
{
    Pins, PinNames, PartNames, NetWeb, PartFill, BoardFill, Traces, Vias, Areas, ZoomOnNet, PartsOnNet, AlwaysDarkBoard,
}

/// <summary>
/// What the viewer shows, kept as lines of name=0 or 1. Not JSON, whose reflection a trimmed Android build lacks.
/// </summary>
public sealed class ViewOptions
{
    private readonly bool[] _on = Enum.GetValues<ViewOption>()
        .Select(o => o is not (ViewOption.NetWeb or ViewOption.AlwaysDarkBoard)).ToArray();

    public bool this[ViewOption option] { get => _on[(int)option]; set => _on[(int)option] = value; }

    /// <summary>Anything missing or unreadable keeps its default.</summary>
    public static ViewOptions Parse(string text)
    {
        var options = new ViewOptions();
        foreach (var line in text.Split('\n'))
        {
            var pair = line.Trim().Split('=');
            if (pair is [var name, "0" or "1"] && Enum.TryParse(name, out ViewOption option) && Enum.IsDefined(option))
                options[option] = pair[1] == "1";
        }
        return options;
    }

    public override string ToString() =>
        string.Concat(Enum.GetValues<ViewOption>().Select(o => $"{o}={(this[o] ? 1 : 0)}\n"));
}
