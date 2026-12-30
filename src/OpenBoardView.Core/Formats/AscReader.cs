namespace OpenBoardView.Core.Formats;

/// <summary>
/// Port of FileFormats/ASCFile.cpp: a board split over format.asc, pins.asc and nails.asc in one
/// folder. Opening any file there loads all three.
/// </summary>
public static class AscReader
{
    public static BoardFile Read(string path)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var file = new BoardFile();
        ReadFile(folder, "format.asc", 7, line => AscBlocks.Point(file, line));
        ReadFile(folder, "pins.asc", 7, line => AscBlocks.PartOrPin(file, line, spacedNames: true));
        ReadFile(folder, "nails.asc", 6, line => AscBlocks.Nail(file, line));
        return file;
    }

    /// <param name="skip">Header lines after the first one that has text.</param>
    private static void ReadFile(string folder, string name, int skip, Action<byte[]> read)
    {
        var path = Directory.EnumerateFiles(folder)
            .FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"{name} is missing from the folder.");
        var lines = RawLines.Split(File.ReadAllBytes(path));
        var header = true;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = RawLines.Trim(lines[i]);
            if (line.Length == 0) continue;
            if (header) { header = false; i += skip; continue; }
            read(line);
        }
    }
}
