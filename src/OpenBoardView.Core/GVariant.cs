using System.Text;

namespace OpenBoardView.Core;

/// <summary>The bit of GLib's text format needed to talk to Evince through the gdbus tool.</summary>
public static class GVariant
{
    public static string Quote(string value) => "'" + value.Replace("\\", "\\\\").Replace("'", "\\'") + "'";

    /// <summary>The first string in a line such as "...SelectionChanged ('R12',)".</summary>
    public static string? FirstString(string line)
    {
        var start = line.IndexOfAny(['\'', '"']);
        if (start < 0) return null;
        var quote = line[start];
        var text = new StringBuilder();
        for (var i = start + 1; i < line.Length; i++)
        {
            if (line[i] == quote) return text.ToString();
            if (line[i] == '\\' && i + 1 < line.Length)
                text.Append(line[++i] switch { 'n' => '\n', 't' => '\t', 'r' => '\r', var c => c });
            else text.Append(line[i]);
        }
        return null;
    }
}
