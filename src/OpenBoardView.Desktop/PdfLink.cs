using System.Diagnostics;

namespace OpenBoardView.Desktop;

/// <summary>Looks a name up in the board's PDF, with SumatraPDF on Windows or Evince on Linux.</summary>
public static class PdfLink
{
    /// <returns>What happened, for the user.</returns>
    public static async Task<string> Search(string pdfPath, string? term, string sumatraPath,
        bool wholeWords, bool caseSensitive, EvinceLink evince)
    {
        // The path can come from a file next to the board, so nothing but a PDF is ever opened.
        if (!Path.GetExtension(pdfPath).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            return "The file set as this board's PDF is not a .pdf file.";
        if (!File.Exists(pdfPath))
            return $"No PDF found at {pdfPath}. Choose one under Images & PDF.";
        pdfPath = Path.GetFullPath(pdfPath);
        var searching = !string.IsNullOrEmpty(term);
        try
        {
            if (OperatingSystem.IsWindows())
            {
                // A SumatraPDF that is already open takes the options; one that is starting only takes the name.
                if (searching && SumatraDde.Search(pdfPath, term!, wholeWords, caseSensitive))
                    return $"Searching the PDF for {term}.";
                if (FindSumatra(sumatraPath) is { } sumatra)
                {
                    var start = new ProcessStartInfo(sumatra);
                    start.ArgumentList.Add("-reuse-instance");
                    if (searching)
                    {
                        start.ArgumentList.Add("-search");
                        // Spaces around the name are how SumatraPDF is told to match whole words.
                        start.ArgumentList.Add(wholeWords ? $" {term} " : term!);
                    }
                    start.ArgumentList.Add(pdfPath);
                    Process.Start(start)?.Dispose();
                    return !searching ? "Opened the PDF."
                        : caseSensitive ? $"Searching the PDF for {term}. Search again to match the case."
                        : $"Searching the PDF for {term}.";
                }
            }
            else if (OperatingSystem.IsLinux() && searching &&
                     await evince.Search(pdfPath, term!, wholeWords, caseSensitive))
            {
                return $"Searching the PDF for {term}.";
            }
            Process.Start(new ProcessStartInfo(pdfPath) { UseShellExecute = true })?.Dispose();
            return OperatingSystem.IsWindows()
                ? "Opened the PDF. Searching it from here needs SumatraPDF."
                : "Opened the PDF. Searching it from here needs Evince.";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return $"Could not open the PDF: {e.Message}";
        }
    }

    private static string? FindSumatra(string chosen)
    {
        const string name = "SumatraPDF.exe";
        string In(Environment.SpecialFolder folder) =>
            Path.Combine(Environment.GetFolderPath(folder), "SumatraPDF", name);
        var places = new List<string>();
        if (Path.GetExtension(chosen).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            places.Add(Path.GetFullPath(chosen, AppContext.BaseDirectory));
        places.Add(Path.Combine(AppContext.BaseDirectory, name));
        places.Add(In(Environment.SpecialFolder.LocalApplicationData));
        places.Add(In(Environment.SpecialFolder.ProgramFiles));
        places.Add(In(Environment.SpecialFolder.ProgramFilesX86));
        return places.FirstOrDefault(File.Exists);
    }
}
