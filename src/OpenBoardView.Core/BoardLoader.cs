using OpenBoardView.Core.Formats;

namespace OpenBoardView.Core;

public static class BoardLoader
{
    public static BoardFile Load(string path, uint[]? fzKey = null, uint[]? caeKey = null, ulong xzzKey = 0)
    {
        bool Is(string extension) => Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase);

        if (Is(".asc") || Is(".bom")) return AscReader.Read(path);
        var data = File.ReadAllBytes(path);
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
