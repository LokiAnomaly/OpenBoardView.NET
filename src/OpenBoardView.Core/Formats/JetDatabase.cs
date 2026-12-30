using System.Buffers.Binary;
using System.Text;

namespace OpenBoardView.Core.Formats;

// Ported from the Jet reader in src/openboardview/FileFormats/BVFile.cpp of
// https://github.com/IamMrCupp/OpenBoardView (branch feat/bv-import), MIT License as OpenBoardView itself.

/// <summary>
/// Just enough of a Microsoft Access (Jet 4) database to walk the rows of a table. The file is a row of
/// 4096-byte pages. Data pages are found by looking at every page, as board files are small.
/// </summary>
internal sealed class JetDatabase(byte[] data)
{
    private const int PageSize = 4096;
    private const byte DataPage = 1, DefinitionPage = 2;
    private const byte ByteType = 2, Int16Type = 3, Int32Type = 4, FloatType = 6, DoubleType = 7, TextType = 10;

    public sealed record Column(string Name, byte Type, int Number, int VariableIndex, bool Fixed, int Offset, int Size);

    private readonly int _pages = data.Length / PageSize;

    public sealed class Table(List<Column> columns, List<ReadOnlyMemory<byte>?[]> rows)
    {
        public List<ReadOnlyMemory<byte>?[]> Rows => rows;

        /// <summary>The place of a column, or -1.</summary>
        public int Find(string name) => columns.FindIndex(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        public string Text(ReadOnlyMemory<byte>?[] row, int column) =>
            column >= 0 && row[column] is { } field
                ? columns[column].Type == TextType ? Decode(field.Span)
                    : Number(row, column).ToString(System.Globalization.CultureInfo.InvariantCulture)
                : "";

        public double Number(ReadOnlyMemory<byte>?[] row, int column, double missing = 0)
        {
            if (column < 0 || row[column] is not { } field) return missing;
            var f = field.Span;
            var value = columns[column].Type switch
            {
                ByteType when f.Length >= 1 => f[0],
                Int16Type when f.Length >= 2 => BinaryPrimitives.ReadInt16LittleEndian(f),
                Int32Type when f.Length >= 4 => BinaryPrimitives.ReadInt32LittleEndian(f),
                FloatType when f.Length >= 4 => BinaryPrimitives.ReadSingleLittleEndian(f),
                DoubleType when f.Length >= 8 => BinaryPrimitives.ReadDoubleLittleEndian(f),
                TextType => double.TryParse(Decode(f), System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : missing,
                _ => missing,
            };
            return double.IsFinite(value) ? value : missing;
        }
    }

    /// <summary>The table of that name, or null. Page 2 defines the catalog of all tables.</summary>
    public Table? Open(string name)
    {
        var catalog = Read(2);
        if (catalog is null) return null;
        int id = catalog.Find("Id"), title = catalog.Find("Name"), type = catalog.Find("Type");
        foreach (var row in catalog.Rows)
            if (catalog.Number(row, type, -1) == 1 && catalog.Text(row, title).Equals(name, StringComparison.OrdinalIgnoreCase))
                return Read((int)catalog.Number(row, id) & 0x00FFFFFF);
        return null;
    }

    private ReadOnlySpan<byte> Page(int number) => data.AsSpan(number * PageSize, PageSize);
    private static int U16(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt16LittleEndian(b[at..]);
    private static uint U32(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt32LittleEndian(b[at..]);

    private Table? Read(int definition)
    {
        var columns = Columns(definition);
        if (columns is null) return null;
        var variable = columns.Any(c => !c.Fixed);
        var rows = new List<ReadOnlyMemory<byte>?[]>();
        for (var number = 1; number < _pages; number++)
        {
            var page = Page(number);
            if (page[0] != DataPage || U32(page, 4) != definition) continue;
            var count = U16(page, 12);
            if (14 + count * 2 > PageSize) continue;
            for (var r = 0; r < count; r++)
            {
                var entry = U16(page, 14 + r * 2);
                if ((entry & 0x8000) != 0) continue; // deleted
                var (start, length) = Extent(number, r);
                // A row that no longer fitted here leaves the number of its row and page behind.
                if ((entry & 0x4000) != 0)
                {
                    if (length < 4) continue;
                    var pointer = U32(data, start);
                    var (target, targetRow) = ((int)(pointer >> 8), (int)(pointer & 0xFF));
                    if (target <= 0 || target >= _pages || 14 + targetRow * 2 + 2 > PageSize ||
                        targetRow >= U16(Page(target), 12)) continue;
                    (start, length) = Extent(target, targetRow);
                }
                if (length > 0 && Row(data.AsMemory(start, length), columns, variable) is { } row) rows.Add(row);
            }
        }
        return new Table(columns, rows);
    }

    /// <summary>Where a row is in the file. Rows are packed from the end of their page.</summary>
    private (int Start, int Length) Extent(int number, int row)
    {
        var page = Page(number);
        var start = U16(page, 14 + row * 2) & 0x1FFF;
        var end = row == 0 ? PageSize : U16(page, 14 + (row - 1) * 2) & 0x1FFF;
        return start < end && end <= PageSize ? (number * PageSize + start, end - start) : (0, 0);
    }

    private List<Column>? Columns(int number)
    {
        // A definition may go on over further pages.
        var definition = new List<byte>();
        for (var hops = 0; number != 0; hops++)
        {
            if (number < 0 || number >= _pages || hops > _pages || Page(number)[0] != DefinitionPage) return null;
            definition.AddRange(Page(number)[(definition.Count == 0 ? 0 : 8)..]);
            number = (int)U32(Page(number), 4);
        }
        var d = definition.ToArray();
        if (d.Length < 63) return null;
        var count = U16(d, 45);
        var indexes = U32(d, 51);
        if (indexes > d.Length / 12) return null;
        var at = 63 + (int)indexes * 12;
        var names = at + count * 25;
        if (names > d.Length) return null;

        var columns = new List<Column>(count);
        for (var i = 0; i < count; i++, at += 25)
        {
            if (names + 2 > d.Length) return null;
            var length = U16(d, names);
            names += 2;
            if (names + length > d.Length) return null;
            columns.Add(new Column(Decode(d.AsSpan(names, length)), d[at], U16(d, at + 5), U16(d, at + 7),
                (d[at + 15] & 1) != 0, U16(d, at + 21), U16(d, at + 23)));
            names += length;
        }
        // Rows are read in the order of the column numbers.
        return columns.OrderBy(c => c.Number).ToList();
    }

    /// <summary>Column count, fixed columns, variable columns, their offsets backwards, then the null mask.</summary>
    private static ReadOnlyMemory<byte>?[]? Row(ReadOnlyMemory<byte> memory, List<Column> columns, bool variable)
    {
        var r = memory.Span;
        if (r.Length < 2) return null;
        var total = U16(r, 0);
        var mask = (total + 7) / 8;
        if (r.Length < 2 + mask) return null;

        int variables = 0, offsets = 0;
        if (variable)
        {
            if (r.Length < 2 + mask + 2) return null;
            variables = U16(r, r.Length - mask - 2);
            if (variables > total || r.Length < 2 + mask + 2 + (variables + 1) * 2) return null;
            offsets = r.Length - mask - 4;
        }

        var row = new ReadOnlyMemory<byte>?[columns.Count];
        var fixedSeen = 0;
        for (var i = 0; i < columns.Count; i++)
        {
            var c = columns[i];
            var present = c.Number / 8 < mask && (r[r.Length - mask + c.Number / 8] & (1 << (c.Number % 8))) != 0;
            if (c.Fixed)
            {
                if (fixedSeen++ >= total - variables) continue; // a column added after this row was written
                if (present && 2 + c.Offset + c.Size <= r.Length) row[i] = memory.Slice(2 + c.Offset, c.Size);
            }
            else if (present && c.VariableIndex < variables)
            {
                int start = U16(r, offsets - c.VariableIndex * 2), end = U16(r, offsets - (c.VariableIndex + 1) * 2);
                if (start <= end && end <= r.Length) row[i] = memory[start..end];
            }
        }
        return row;
    }

    /// <summary>
    /// Text is UCS-2. A leading FF FE means it is compressed: one byte per character, and a zero byte
    /// switches to plain UCS-2 and back.
    /// </summary>
    private static string Decode(ReadOnlySpan<byte> b)
    {
        string text;
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE)
        {
            var result = new StringBuilder();
            var compressed = true;
            for (var i = 2; i < b.Length;)
            {
                if (b[i] == 0) { compressed = !compressed; i++; }
                else if (compressed) result.Append((char)b[i++]);
                else if (i + 1 < b.Length) { result.Append((char)U16(b, i)); i += 2; }
                else break;
            }
            text = result.ToString();
        }
        else text = Encoding.Unicode.GetString(b[..(b.Length & ~1)]);
        var end = text.IndexOf('\0');
        return end < 0 ? text : text[..end];
    }
}
