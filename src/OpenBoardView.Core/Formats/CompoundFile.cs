using System.Buffers.Binary;
using System.Text;

namespace OpenBoardView.Core.Formats;

/// <summary>Reads the streams of a Microsoft compound file, the container of binary Altium documents.</summary>
public static class CompoundFile
{
    public static bool Matches(ReadOnlySpan<byte> data) =>
        data.Length >= 512 && data.StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]);

    private sealed record Entry(string Name, int Type, int Left, int Right, int Child, int Start, int Size);

    /// <returns>The streams by path, such as "Pads6/Data".</returns>
    public static Dictionary<string, byte[]> Read(byte[] data)
    {
        int U32(byte[] from, int at) => BinaryPrimitives.ReadInt32LittleEndian(from.AsSpan(at));
        int size = 1 << data[30], mini = 1 << data[32];
        if (size is not (512 or 4096) || mini != 64) throw new InvalidDataException("Unusual compound file.");
        byte[] Sector(int n) => data.AsSpan(checked((n + 1) * size), size).ToArray();

        // Where the allocation table lies: 109 places in the header, then a chain of further sectors.
        var places = Enumerable.Range(0, 109).Select(i => U32(data, 76 + 4 * i)).ToList();
        for (int next = U32(data, 68), left = U32(data, 72); next >= 0 && left > 0; left--)
        {
            var sector = Sector(next);
            places.AddRange(Enumerable.Range(0, size / 4 - 1).Select(i => U32(sector, 4 * i)));
            next = U32(sector, size - 4);
        }
        int[] Numbers(IEnumerable<byte> bytes)
        {
            var all = bytes.ToArray();
            return Enumerable.Range(0, all.Length / 4).Select(i => U32(all, 4 * i)).ToArray();
        }
        var table = Numbers(places.Where(p => p >= 0).SelectMany(Sector));

        byte[] Chain(int start, int length, int[] links, int unit, Func<int, byte[]> read)
        {
            var result = new MemoryStream();
            for (int n = start, steps = 0; n >= 0 && n < links.Length && result.Length < length; n = links[n])
            {
                if (steps++ > links.Length) throw new InvalidDataException("The compound file loops.");
                result.Write(read(n), 0, unit);
            }
            var bytes = result.ToArray();
            return bytes.Length > length ? bytes[..length] : bytes;
        }

        var directory = Chain(U32(data, 48), int.MaxValue, table, size, Sector);
        var entries = Enumerable.Range(0, directory.Length / 128).Select(i =>
        {
            var at = i * 128;
            var letters = Math.Clamp(BinaryPrimitives.ReadUInt16LittleEndian(directory.AsSpan(at + 64)) - 2, 0, 62);
            return new Entry(Encoding.Unicode.GetString(directory, at, letters), directory[at + 66],
                U32(directory, at + 68), U32(directory, at + 72), U32(directory, at + 76),
                U32(directory, at + 116), U32(directory, at + 120));
        }).ToList();

        var small = Chain(entries[0].Start, entries[0].Size, table, size, Sector);
        var smallTable = Numbers(Chain(U32(data, 60), int.MaxValue, table, size, Sector));

        var streams = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<int>();
        var waiting = new Stack<(int Index, string Folder)>([(entries[0].Child, "")]);
        while (waiting.TryPop(out var item))
        {
            var (index, folder) = item;
            if (index < 0 || index >= entries.Count || !seen.Add(index)) continue;
            var e = entries[index];
            waiting.Push((e.Left, folder));
            waiting.Push((e.Right, folder));
            if (e.Type == 1) waiting.Push((e.Child, folder + e.Name + "/"));
            if (e.Type != 2) continue;
            streams[folder + e.Name] = e.Size < 4096
                ? Chain(e.Start, e.Size, smallTable, mini, n => small.AsSpan(n * mini, mini).ToArray())
                : Chain(e.Start, e.Size, table, size, Sector);
        }
        return streams;
    }
}
