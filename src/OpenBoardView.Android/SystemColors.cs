using Avalonia.Media;

namespace OpenBoardView.Mobile;

/// <summary>
/// The colours Android itself made from the theme settings, from version 14. Taking them as they are keeps the chosen
/// style, such as Vibrant, which making our own from one accent colour would lose.
/// </summary>
internal static class SystemColors
{
    private static readonly string[] Roles =
    [
        "Primary", "OnPrimary", "PrimaryContainer", "OnPrimaryContainer",
        "Secondary", "OnSecondary", "SecondaryContainer", "OnSecondaryContainer",
        "Tertiary", "OnTertiary", "TertiaryContainer", "OnTertiaryContainer",
        "Error", "OnError", "ErrorContainer", "OnErrorContainer",
        "Background", "OnBackground", "Surface", "OnSurface", "SurfaceVariant", "OnSurfaceVariant",
        "Outline", "OutlineVariant", "SurfaceDim", "SurfaceBright",
        "SurfaceContainerLowest", "SurfaceContainerLow", "SurfaceContainer", "SurfaceContainerHigh",
        "SurfaceContainerHighest",
    ];

    /// <summary>The roles this Android has, by their Material names. Empty before version 14.</summary>
    public static Dictionary<string, Color> Read(bool dark)
    {
        var colors = new Dictionary<string, Color>();
        var context = global::Android.App.Application.Context;
        if (!OperatingSystem.IsAndroidVersionAtLeast(34) || context.Resources is not { } resources) return colors;
        foreach (var role in Roles)
        {
            // OnPrimaryContainer is system_on_primary_container_dark. Looked up by name, as not every version has all.
            var words = string.Concat(role.Select((c, i) => char.IsUpper(c) && i > 0 ? $"_{c}" : $"{c}"));
            var id = resources.GetIdentifier($"system_{words.ToLowerInvariant()}_{(dark ? "dark" : "light")}",
                "color", "android");
            if (id == 0) continue;
            var color = resources.GetColor(id, context.Theme);
            colors[role] = Color.FromArgb(color.A, color.R, color.G, color.B);
        }
        return colors;
    }
}
