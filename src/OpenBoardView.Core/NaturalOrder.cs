namespace OpenBoardView.Core;

/// <summary>Compares names so that runs of digits count as numbers: C2, C10, C100.</summary>
public sealed class NaturalOrder : IComparer<string>
{
    public static readonly NaturalOrder Instance = new();

    public int Compare(string? a, string? b)
    {
        a ??= "";
        b ??= "";
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsAsciiDigit(a[i])) i++;
                while (j < b.Length && char.IsAsciiDigit(b[j])) j++;
                var x = a.AsSpan(si, i - si).TrimStart('0');
                var y = b.AsSpan(sj, j - sj).TrimStart('0');
                var byValue = x.Length != y.Length ? x.Length - y.Length : x.SequenceCompareTo(y);
                if (byValue != 0) return byValue;
                continue;
            }
            var byLetter = char.ToUpperInvariant(a[i]) - char.ToUpperInvariant(b[j]);
            if (byLetter != 0) return byLetter;
            i++;
            j++;
        }
        var byRest = (a.Length - i) - (b.Length - j);
        return byRest != 0 ? byRest : string.CompareOrdinal(a, b);
    }
}
