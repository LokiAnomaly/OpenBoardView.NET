using System.Globalization;
using System.Text;

namespace OpenBoardView.Core.Formats;

/// <summary>
/// Lines of a text board file, split like the original's stringfile: empty lines count, because
/// some formats skip a fixed number of them.
/// </summary>
internal static class RawLines
{
    public static List<byte[]> Split(byte[] data)
    {
        var end = Array.IndexOf(data, (byte)0);
        if (end < 0) end = data.Length;
        var lines = new List<byte[]>();
        var start = 0;
        for (var i = 0; i < end; i++)
        {
            if (data[i] is not ((byte)'\r' or (byte)'\n')) continue;
            lines.Add(data[start..i]);
            if (i + 1 < end && data[i + 1] is (byte)'\r' or (byte)'\n') i++;
            start = i + 1;
        }
        if (start < end) lines.Add(data[start..end]);
        return lines;
    }

    /// <summary>Without leading white space.</summary>
    public static byte[] Trim(byte[] line)
    {
        var from = 0;
        while (from < line.Length && LineReader.IsSpace(line[from])) from++;
        return line[from..];
    }

    /// <summary>Thousandths of the file's unit, truncated as the original does.</summary>
    public static BoardPoint Thousandths(double x, double y) => new((int)(x * 1000), (int)(y * 1000));
}
