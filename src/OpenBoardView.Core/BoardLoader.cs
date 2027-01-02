using System.IO.Compression;
using OpenBoardView.Core.Formats;

namespace OpenBoardView.Core;

public static class BoardLoader
{
    public static BoardFile Load(string path, uint[]? fzKey = null, uint[]? caeKey = null, ulong xzzKey = 0)
    {
        bool Is(string extension) => Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase);

        if (Is(".asc") || Is(".bom")) return AscReader.Read(path);
        if (Is(".zip")) return ReadZip(path, fzKey, caeKey, xzzKey);
        return Parse(path, File.ReadAllBytes(path), fzKey, caeKey, xzzKey);
    }

    private static readonly string[] InZip =
        [".brd", ".brd2", ".cad", ".fz", ".cae", ".bdv", ".bvr", ".bvr3", ".cst", ".pcb", ".pcbdoc", ".tvw", ".kicad_pcb", ".bv",
         ".ipc", ".356", ".d356", ".ipc356"];

    /// <summary>Opens the first board in a zip that can be read, without unpacking it to disk.</summary>
    private static BoardFile ReadZip(string path, uint[]? fzKey, uint[]? caeKey, ulong xzzKey)
    {
        const long limit = 256 * 1024 * 1024;
        using var zip = ZipFile.OpenRead(path);
        var boards = zip.Entries
            .Where(e => InZip.Contains(Path.GetExtension(e.Name), StringComparer.OrdinalIgnoreCase))
            .OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase).ToList();
        Exception? first = null;
        foreach (var entry in boards)
        {
            try
            {
                if (entry.Length > limit) throw new InvalidDataException($"{entry.Name} is too large.");
                using var stream = entry.Open();
                using var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                var file = Parse(entry.Name, bytes.ToArray(), fzKey, caeKey, xzzKey);
                if (boards.Count > 1)
                    file.Warnings.Add($"The zip holds {boards.Count} board files; showing {entry.FullName}.");
                return file;
            }
            catch (Exception e) { first ??= e; }
        }
        throw new InvalidDataException(first?.Message ?? "No supported board file in the zip.");
    }

    private static BoardFile Parse(string name, byte[] data, uint[]? fzKey, uint[]? caeKey, ulong xzzKey)
    {
        bool Is(string extension) => Path.GetExtension(name).Equals(extension, StringComparison.OrdinalIgnoreCase);
        // These can only be told apart by their extension.
        if (Is(".fz")) return FzReader.Read(data, fzKey);
        if (Is(".cae")) return FzReader.Read(data, caeKey, cae: true);
        if (Is(".cst")) return CstReader.Read(data);
        return Read(data, xzzKey);
    }

    public static BoardFile Read(byte[] data, ulong xzzKey = 0)
    {
        // Binary, and first so that text inside it is not taken for another format.
        if (TvwReader.Matches(data)) return TvwReader.Read(data);
        if (BvReader.Matches(data)) return BvReader.Read(data);
        if (KiCadReader.Matches(data)) return KiCadReader.Read(data);
        // By its fixed columns, before the formats that look for words its net names could hold.
        if (IpcReader.Matches(data)) return IpcReader.Read(data);
        // Before the other .brd formats, which look for words anywhere in the file.
        if (EagleReader.Matches(data)) return EagleReader.Read(data);
        if (GenCadReader.Matches(data)) return GenCadReader.Read(data);
        if (CompoundFile.Matches(data)) return AdBinaryReader.Read(data);
        if (AdReader.Matches(data)) return AdReader.Read(data);
        if (PanelCadReader.Matches(data)) return PanelCadReader.Read(data);
        if (BrdReader.Matches(data)) return BrdReader.Read(data);
        if (Brd2Reader.Matches(data)) return Brd2Reader.Read(data);
        if (BdvReader.Matches(data)) return BdvReader.Read(data);
        if (BvrReader.Matches(data)) return BvrReader.Read(data);
        if (Bvr3Reader.Matches(data)) return Bvr3Reader.Read(data);
        // Allegro's own files carry this near the start.
        if (data.Length >= 0xfb && (data.AsSpan(0xf8, 3).SequenceEqual("all"u8) || data.AsSpan(0xf8, 3).SequenceEqual("vie"u8)))
            throw new InvalidDataException("Allegro files are not supported. Use the free Allegro Physical Viewer for them.");
        if (XzzReader.Matches(data)) return XzzReader.Read(data, xzzKey);
        throw new InvalidDataException("Unrecognized or unsupported file format.");
    }
}
