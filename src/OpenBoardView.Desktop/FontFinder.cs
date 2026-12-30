using Avalonia.Media;

namespace OpenBoardView.Desktop;

internal static class FontFinder
{
    /// <returns>The installed font of that name, or null to keep the usual one.</returns>
    public static FontFamily? Find(string name) => name.Length == 0
        ? null
        : FontManager.Current.SystemFonts.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}
