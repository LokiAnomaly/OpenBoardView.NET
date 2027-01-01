using System.Globalization;

namespace OpenBoardView.Core;

/// <summary>How the board view behaves and looks, beyond the colours. The original keeps these in obv.conf.</summary>
public sealed class Tuning
{
    /// <summary>Percent per wheel notch or zoom key.</summary>
    public double ZoomStep { get; set; } = 20;
    /// <summary>Ctrl makes zooming this many times finer.</summary>
    public int ZoomModifier { get; set; } = 5;
    /// <summary>Pixels per pan key.</summary>
    public int PanStep { get; set; } = 60;
    public int PanModifier { get; set; } = 5;
    /// <summary>Change sides top to bottom, as the original does, rather than left to right.</summary>
    public bool ChangeSideUpsideDown { get; set; }
    /// <summary>Keep what is under the pointer in place when flipping. Shift does the opposite.</summary>
    public bool FlipAroundPointer { get; set; }
    /// <summary>How much room is left around something that is brought into view; 1 fills the window.</summary>
    public double PartZoomOut { get; set; } = 1.65;
    public bool CenterSearchResults { get; set; } = true;
    /// <summary>Parts need this many pins for pin 1 to be marked.</summary>
    public int Pin1Threshold { get; set; } = 3;
    public bool SquarePins { get; set; }
    /// <summary>Pins with a smaller radius on screen are left out unless selected.</summary>
    public double MinimumPinSize { get; set; }
    public double HaloThickness { get; set; } = 3;
    public double NetWebThickness { get; set; } = 1;
    public int NoteFlagSize { get; set; } = 12;
    public int NoteFlagOffset { get; set; } = 8;
    /// <summary>Distance between the fill lines of a board whose outline is made of separate lines.</summary>
    public int FillSpacing { get; set; } = 3;
    /// <summary>No smoothing and no fills.</summary>
    public bool SlowCpu { get; set; }
    public string FontName { get; set; } = "";

    /// <summary>Puts values that were typed or read from a file into a usable range.</summary>
    public void Clamp()
    {
        static double Within(double value, double low, double high) =>
            double.IsFinite(value) ? Math.Clamp(value, low, high) : low;
        ZoomStep = Within(ZoomStep, 1, 200);
        ZoomModifier = Math.Clamp(ZoomModifier, 1, 50);
        PanStep = Math.Clamp(PanStep, 1, 1000);
        PanModifier = Math.Clamp(PanModifier, 1, 50);
        PartZoomOut = Within(PartZoomOut, 1.1, 20);
        Pin1Threshold = Math.Clamp(Pin1Threshold, 1, 1000);
        MinimumPinSize = Within(MinimumPinSize, 0, 50);
        HaloThickness = Within(HaloThickness, 0.5, 20);
        NetWebThickness = Within(NetWebThickness, 0.5, 20);
        NoteFlagSize = Math.Clamp(NoteFlagSize, 4, 100);
        NoteFlagOffset = Math.Clamp(NoteFlagOffset, 0, 100);
        FillSpacing = Math.Clamp(FillSpacing, 1, 50);
        FontName ??= "";
    }

    /// <summary>Takes over the values an obv.conf has.</summary>
    /// <returns>How many there were.</returns>
    public int Import(IReadOnlyDictionary<string, string> values)
    {
        var taken = 0;
        void Number(string name, Action<double> set)
        {
            if (!values.TryGetValue(name, out var text) ||
                !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) return;
            set(value);
            taken++;
        }
        void Whole(string name, Action<int> set) => Number(name, v => set((int)Math.Clamp(v, -100000, 100000)));
        void Flag(string name, Action<bool> set)
        {
            if (!values.TryGetValue(name, out var text) || text is not ("true" or "false")) return;
            set(text == "true");
            taken++;
        }

        // The original's step is a power of two per notch.
        Number("zoomFactor", v => ZoomStep = Math.Round((Math.Pow(2, v) - 1) * 100));
        Whole("zoomModifier", v => ZoomModifier = v);
        Whole("panFactor", v => PanStep = v);
        Whole("panModifier", v => PanModifier = v);
        Whole("flipMode", v => FlipAroundPointer = v == 1);
        Number("partZoomScaleOutFactor", v => PartZoomOut = v);
        Flag("centerZoomSearchResults", v => CenterSearchResults = v);
        Whole("pinA1threshold", v => Pin1Threshold = v);
        Flag("pinShapeSquare", v => SquarePins = v);
        Number("pinSizeThresholdLow", v => MinimumPinSize = v);
        Number("pinHaloThickness", v => HaloThickness = v);
        Number("netWebThickness", v => NetWebThickness = v);
        Whole("annotationBoxSize", v => NoteFlagSize = v);
        Whole("annotationBoxOffset", v => NoteFlagOffset = v);
        Whole("boardFillSpacing", v => FillSpacing = v);
        Flag("slowCPU", v => SlowCpu = v);
        if (values.TryGetValue("fontName", out var font) && font.Length > 0)
        {
            FontName = font;
            taken++;
        }
        Clamp();
        return taken;
    }
}
