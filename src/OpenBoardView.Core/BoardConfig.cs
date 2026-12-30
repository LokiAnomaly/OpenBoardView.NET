using System.Globalization;

namespace OpenBoardView.Core;

/// <summary>A picture of one side of the board, placed in board coordinates.</summary>
public sealed class BackgroundImage
{
    /// <summary>Full path, or empty for none.</summary>
    public string File { get; set; } = "";
    public int OffsetX { get; set; }
    public int OffsetY { get; set; }
    public double ScalingX { get; set; } = 1;
    public double ScalingY { get; set; } = 1;
    public bool MirrorX { get; set; }
    public bool MirrorY { get; set; }
    /// <summary>0 is solid, 1 is invisible.</summary>
    public double Transparency { get; set; }

    /// <summary>Where a pixel of a picture of this size lands on the board (Y up).</summary>
    public (double X, double Y) ToBoard(double u, double v, double width, double height) =>
        (OffsetX + (MirrorX ? width - u : u) * ScalingX, OffsetY + (MirrorY ? v : height - v) * ScalingY);
}

/// <summary>The .conf file next to a board: background pictures and the matching PDF.</summary>
public sealed class BoardConfig
{
    private readonly string _path;
    private readonly string _folder;

    public BackgroundImage Top { get; } = new();
    public BackgroundImage Bottom { get; } = new();

    /// <summary>The PDF named in the file, or else one named like the board. It need not exist.</summary>
    public string PdfPath { get; set; }

    private BoardConfig(string boardPath)
    {
        _path = Path.ChangeExtension(Path.GetFullPath(boardPath), ".conf");
        _folder = Path.GetDirectoryName(_path)!;
        PdfPath = Path.ChangeExtension(_path, ".pdf");
    }

    public static BoardConfig Load(string boardPath)
    {
        var config = new BoardConfig(boardPath);
        if (!System.IO.File.Exists(config._path)) return config;
        var values = ObvConfig.Read(config._path);
        config.ReadImage(values, "Top", config.Top);
        config.ReadImage(values, "Bottom", config.Bottom);
        if (values.GetValueOrDefault("PDFFilePath") is { Length: > 0 } pdf) config.PdfPath = config.Full(pdf);
        return config;
    }

    private string Full(string path) => Path.GetFullPath(path.Replace('\\', Path.DirectorySeparatorChar), _folder);

    private void ReadImage(Dictionary<string, string> values, string side, BackgroundImage image)
    {
        string Value(string name) => values.GetValueOrDefault($"{side}Image{name}", "");
        double Number(string name, double otherwise) =>
            double.TryParse(Value(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n)
                ? n : otherwise;
        if (Value("File") is { Length: > 0 } file) image.File = Full(file);
        image.OffsetX = (int)Number("OffsetX", 0);
        image.OffsetY = (int)Number("OffsetY", 0);
        image.ScalingX = Number("ScalingX", 1);
        image.ScalingY = Number("ScalingY", 1);
        image.MirrorX = Value("MirrorX") == "true";
        image.MirrorY = Value("MirrorY") == "true";
        image.Transparency = Math.Clamp(Number("Transparency", 0), 0, 1);
    }

    public void Save()
    {
        var values = new Dictionary<string, string>();
        string Relative(string path) =>
            path.Length == 0 ? "" : Path.GetRelativePath(_folder, path).Replace('\\', '/');
        foreach (var (side, image) in new[] { ("Top", Top), ("Bottom", Bottom) })
        {
            string Number(double n) => n.ToString(CultureInfo.InvariantCulture);
            values[$"{side}ImageFile"] = Relative(image.File);
            values[$"{side}ImageOffsetX"] = Number(image.OffsetX);
            values[$"{side}ImageOffsetY"] = Number(image.OffsetY);
            values[$"{side}ImageScalingX"] = Number(image.ScalingX);
            values[$"{side}ImageScalingY"] = Number(image.ScalingY);
            values[$"{side}ImageMirrorX"] = image.MirrorX ? "true" : "false";
            values[$"{side}ImageMirrorY"] = image.MirrorY ? "true" : "false";
            values[$"{side}ImageTransparency"] = Number(image.Transparency);
        }
        values["PDFFilePath"] = Relative(PdfPath);
        ObvConfig.Write(_path, values);
    }
}
