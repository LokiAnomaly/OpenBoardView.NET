using System.Text.Json;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>Kept in the user's application data folder, never next to the board files.</summary>
public sealed class Settings
{
    public string FzKey { get; set; } = "";
    public string CaeKey { get; set; } = "";
    public string XzzKey { get; set; } = "";
    public bool ShowNetWeb { get; set; }
    public bool ShowTraces { get; set; } = true;
    public bool ShowAreas { get; set; } = true;
    public bool ShowVias { get; set; } = true;
    public bool ShowPins { get; set; } = true;
    public bool ShowPinNames { get; set; } = true;
    public bool ShowPartNames { get; set; } = true;
    public bool HighlightPartNames { get; set; }
    public bool ShowNotes { get; set; } = true;
    public bool FillParts { get; set; } = true;
    public bool FillBoard { get; set; } = true;
    public bool ShowInfoPanel { get; set; } = true;
    public bool PanelReadings { get; set; } = true;
    public bool PanelMarks { get; set; } = true;
    public bool ListReadings { get; set; } = true;
    public bool ListMarks { get; set; } = true;
    public bool ReopenTabs { get; set; }
    public List<string> OpenTabs { get; set; } = [];
    public string? ActiveTab { get; set; }
    public double InfoPanelWidth { get; set; } = 300;
    public bool ZoomOnNet { get; set; } = true;
    public bool PartsOnNet { get; set; } = true;
    public bool SidebarCollapsed { get; set; }
    public bool ShowPosition { get; set; } = true;
    public bool ShowFps { get; set; }
    /// <summary>Size of the whole interface, in percent, on top of the system's scaling.</summary>
    public int Scale { get; set; } = 100;
    public int FontSize { get; set; } = 14;
    public Tuning Tuning { get; set; } = new();
    public bool PdfWholeWords { get; set; } = true;
    public bool PdfCaseSensitive { get; set; }
    /// <summary>Zero until the window has been closed once.</summary>
    public double WindowWidth { get; set; }
    public double WindowHeight { get; set; }
    public bool LightBoard { get; set; }
    public bool ShowImages { get; set; } = true;
    /// <summary>Board colours that differ from the theme, as RRGGBBAA.</summary>
    public Dictionary<string, string> Colors { get; set; } = [];
    /// <summary>The changed colours of the theme that is not in use.</summary>
    public Dictionary<string, string> OtherColors { get; set; } = [];
    /// <summary>Shortcuts that differ from the defaults, by action.</summary>
    public Dictionary<string, string> Keys { get; set; } = [];
    public string SumatraPath { get; set; } = "";
    /// <summary>Newest first.</summary>
    public List<string> RecentFiles { get; set; } = [];

    public void AddRecent(string path)
    {
        RecentFiles.Remove(path);
        RecentFiles.Insert(0, path);
        if (RecentFiles.Count > 10) RecentFiles.RemoveRange(10, RecentFiles.Count - 10);
    }

    public static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create),
        "OpenBoardView");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static Settings Load() =>
        SafeFile.Read(FilePath, Intact) is { } json ? JsonSerializer.Deserialize<Settings>(json)! : new Settings();

    private static bool Intact(string json)
    {
        try { return JsonSerializer.Deserialize<Settings>(json) is not null; }
        catch (JsonException) { return false; }
    }

    /// <summary>Adds to the recent files and saves.</summary>
    public void Remember(string path)
    {
        TakeRecent();
        AddRecent(path);
        Write();
    }

    public void Save()
    {
        TakeRecent();
        Write();
    }

    /// <summary>Another window may have opened boards since this one read the list.</summary>
    private void TakeRecent()
    {
        if (SafeFile.Read(FilePath, Intact) is { } json)
            RecentFiles = JsonSerializer.Deserialize<Settings>(json)!.RecentFiles;
    }

    private void Write()
    {
        Directory.CreateDirectory(Folder);
        SafeFile.Write(FilePath, JsonSerializer.Serialize(this), Intact);
    }
}
