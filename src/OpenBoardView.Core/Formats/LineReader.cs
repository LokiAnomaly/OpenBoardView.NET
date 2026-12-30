using System.Text;

namespace OpenBoardView.Core.Formats;

/// <summary>Reads the fields of one line the way the C++ readers do (strtol and whitespace-delimited words).</summary>
internal ref struct LineReader(ReadOnlySpan<byte> line)
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly ReadOnlySpan<byte> _line = line;
    private int _at;

    public static bool IsSpace(byte b) => b is (byte)' ' or >= 9 and <= 13;

    /// <summary>Splits into lines without leading white space, leaving out empty ones.</summary>
    public static IEnumerable<byte[]> Lines(byte[] data)
    {
        var end = Array.IndexOf(data, (byte)0);
        if (end < 0) end = data.Length;
        var start = 0;
        for (var i = 0; i <= end; i++)
        {
            if (i < end && data[i] is not ((byte)'\r' or (byte)'\n')) continue;
            var from = start;
            while (from < i && IsSpace(data[from])) from++;
            if (from < i) yield return data[from..i];
            start = i + 1;
        }
    }

    private void SkipSpace()
    {
        while (_at < _line.Length && IsSpace(_line[_at])) _at++;
    }

    /// <summary>The next integer, or 0 without moving if there is none.</summary>
    public int Int()
    {
        var i = _at;
        while (i < _line.Length && IsSpace(_line[i])) i++;
        var negative = i < _line.Length && _line[i] == '-';
        if (i < _line.Length && _line[i] is (byte)'-' or (byte)'+') i++;
        var first = i;
        long value = 0;
        for (; i < _line.Length && _line[i] is >= (byte)'0' and <= (byte)'9'; i++)
            value = Math.Min(value * 10 + _line[i] - '0', int.MaxValue);
        if (i == first) return 0;
        _at = i;
        return (int)(negative ? -value : value);
    }

    /// <summary>The next number with decimals, or 0 without moving if there is none.</summary>
    public double Real()
    {
        var i = _at;
        while (i < _line.Length && IsSpace(_line[i])) i++;
        var first = i;
        while (i < _line.Length && _line[i] is >= (byte)'0' and <= (byte)'9' or (byte)'.' or (byte)'-' or (byte)'+' or (byte)'e' or (byte)'E') i++;
        if (!double.TryParse(_line[first..i], System.Globalization.CultureInfo.InvariantCulture, out var value)) return 0;
        _at = i;
        return value;
    }

    public bool AtEnd => _at >= _line.Length;

    public int Position => _at;

    public void Skip(byte character)
    {
        if (_at < _line.Length && _line[_at] == character) _at++;
    }

    /// <summary>A name that may contain single spaces and ends at two.</summary>
    public string WordUntilTwoSpaces()
    {
        SkipSpace();
        var start = _at;
        while (_at + 1 < _line.Length && !(IsSpace(_line[_at]) && IsSpace(_line[_at + 1]))) _at++;
        if (_at + 1 >= _line.Length) _at = _line.Length;
        return Decode(_line[start.._at]);
    }

    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        try { return StrictUtf8.GetString(bytes); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(bytes); }
    }

    /// <summary>The next word. Text that is not UTF-8 is read as Latin-1.</summary>
    public string Word()
    {
        SkipSpace();
        var start = _at;
        while (_at < _line.Length && !IsSpace(_line[_at])) _at++;
        return Decode(_line[start.._at]);
    }
}
