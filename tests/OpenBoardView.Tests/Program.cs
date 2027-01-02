using System.Text;
using OpenBoardView.Core;
using OpenBoardView.Core.Formats;

// "--dump <file> [fz key]" prints what was read, for comparison with the C++ readers.
if (args is ["--dump", var dumpPath, ..])
{
    var f = BoardLoader.Load(dumpPath, FzReader.ParseKey(args.ElementAtOrDefault(2)),
        xzzKey: XzzReader.ParseKey(args.ElementAtOrDefault(2)));
    var o = new StringBuilder();
    var full = !dumpPath.EndsWith(".brd") && !dumpPath.EndsWith(".brd2");
    foreach (var p in f.Outline) o.Append($"O {p.X} {p.Y}\n");
    foreach (var (a, b) in f.Segments) o.Append($"S {a.X} {a.Y} {b.X} {b.Y}\n");
    foreach (var p in f.Parts)
        o.Append($"P {p.Name} {(int)p.Side} {(p.ThroughHole ? 1 : 0)}{(full ? "" : $" {p.PinIndex}")} {p.P1.X} {p.P1.Y} {p.P2.X} {p.P2.Y}\n");
    foreach (var p in f.Pins)
        o.Append($"I {p.Position.X} {p.Position.Y} {p.Probe} {p.Part} {(int)p.Side} {p.Net}" +
                 (full ? $" {p.Number ?? "-"} {p.Name ?? "-"} {p.Radius.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)}" : "") + "\n");
    foreach (var n in f.Nails) o.Append($"N {n.Probe} {n.Position.X} {n.Position.Y} {(int)n.Side} {n.Net}\n");
    Console.OutputEncoding = new UTF8Encoding(false);
    Console.Write(o);
    return 0;
}

var samples = Path.Combine(AppContext.BaseDirectory, "../../../../../samples");
var failed = 0;
void Check(string name, bool ok)
{
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}");
    if (!ok) failed++;
}

var brd = BoardLoader.Load(Path.Combine(samples, "demo.brd"));
Check("BRD counts", brd.Parts.Count == 3 && brd.Pins.Count == 5 && brd.Nails.Count == 2);
Check("BRD net taken from nail", brd.Pins[2].Net == "LENOVO_NET");
Check("BRD UTF-8 net name", brd.Nails[1].Net == "MüNET");
var encoded = BoardLoader.Load(Path.Combine(samples, "demo-encoded.brd"));
Check("encoded BRD matches plain", encoded.Pins.Select(p => (p.Position, p.Net)).SequenceEqual(brd.Pins.Select(p => (p.Position, p.Net))));

var file = BoardLoader.Load(Path.Combine(samples, "demo.brd2"));
var board = new Board(file);
Check("BRD2 loads without warnings", file.Warnings.Count == 0);
Check("BRD2 pins belong to parts", board.Components.Sum(c => c.Pins.Count) == file.Pins.Count);
Check("search ignores case", board.FindComponent("u1") is { Pins.Count: 64 });
Check("nets are grouped", board.Nets["gnd"].Any());

var view = new ViewTransform();
view.Resize(800, 600);
view.Fit(board.Bounds);
var roundTrips = true;
for (var turn = 0; turn < 8; turn++)
{
    var (sx, sy) = view.ToScreen(123, 456);
    var (x, y) = view.ToBoard(sx, sy);
    roundTrips &= Math.Abs(x - 123) < 1e-6 && Math.Abs(y - 456) < 1e-6;
    var under = view.ToBoard(100, 50);
    view.Zoom(1.5, 100, 50);
    var after = view.ToBoard(100, 50);
    roundTrips &= Math.Abs(under.X - after.X) < 1e-6 && Math.Abs(under.Y - after.Y) < 1e-6;
    var before = view.ToScreen(123, 456);
    view.Pan(10, -20);
    var moved = view.ToScreen(123, 456);
    roundTrips &= Math.Abs(moved.X - before.X - 10) < 1e-6 && Math.Abs(moved.Y - before.Y + 20) < 1e-6;
    view.Rotate();
    if (turn == 3) view.Flip();
}
Check("view transform: all rotations and both sides", roundTrips);

var cad = BoardLoader.Load(Path.Combine(samples, "demo.cad"));
Check("GenCAD drops the duplicate component", cad.Parts.Count == 7 && cad.Segments.Count > 8);
Check("GenCAD outline comes from the segments", new Board(cad).Bounds is { Width: 1000, Height: 900 });
Check("GenCAD part info has the device and shape", cad.Parts.Any(p => p.ManufacturerCode?.StartsWith("10k_1% SHAPE ") == true));

var fzKey = FzReader.ParseKey(File.ReadAllText(Path.Combine(samples, "demo.fz.key")));
var fz = BoardLoader.Load(Path.Combine(samples, "demo.fz"), fzKey);
Check("encrypted FZ loads with its key", fz.Parts.Count == 2 && fz.Pins.Count == 3 && fz.Parts[1].ManufacturerCode == "CAP 1uF");

string Error(uint[]? key)
{
    try { BoardLoader.Load(Path.Combine(samples, "demo.fz"), key); return ""; }
    catch (InvalidDataException e) { return e.Message; }
}
Check("FZ without a key says so", Error(null).Contains("encrypted"));
var wrong = fzKey!.ToArray();
wrong[5] ^= 3; // same parity, different key
Check("FZ with a wrong key is rejected", FzReader.IsValidKey(wrong) && Error(wrong).Length > 0);

PartShape Shape(string name, params (int X, int Y)[] at)
{
    var points = at.Select(p => new BoardPoint(p.X, p.Y)).ToList();
    return PartShape.For(name, points, Bounds.Of(points));
}
var resistor = Shape("R1", (0, 0), (30, 0));
Check("0402 passive gets its pin size", resistor.PinRadius == 10 && resistor.Outline.Count == 4);
var capacitor = Shape("C1", (0, 0), (100, 100));
Check("large capacitor is angled and marked", capacitor.Circle is not null && capacitor.Outline.Any(p => p.X % 1 != 0));
var tilted = Shape("U1", (0, 0), (100, 100), (50, 150), (-50, 50), (25, 75));
double Side(int i) => Math.Sqrt(Math.Pow(tilted.Outline[i + 1].X - tilted.Outline[i].X, 2) + Math.Pow(tilted.Outline[i + 1].Y - tilted.Outline[i].Y, 2));
Check("tilted IC gets the smallest rectangle",
    tilted.Hull.Count == 0 && Math.Abs(Side(0) * Side(1) - (100 * Math.Sqrt(2) + 14 + 6) * (50 * Math.Sqrt(2) + 14 + 6)) < 1e-6);
var scattered = Shape("CN2", (0, 0), (1000, 30), (970, 1000), (-30, 960), (500, 500));
Check("scattered pins give an upright box", scattered.Outline.Select(p => p.X).Distinct().Count() == 2);
Check("parts with coinciding pins do not fail", Shape("U2", (5, 5), (5, 5), (5, 5), (5, 5)).Outline.Count == 4);
Check("natural order", new[] { "R10", "r2", "C1", "R2A" }.Order(NaturalOrder.Instance).SequenceEqual(["C1", "r2", "R2A", "R10"]));
Check("part list is filtered and sorted", board.PartList("c1").Select(c => c.Name).SequenceEqual(["C1", "C10", "C11", "C12"]));
Check("net list is filtered", board.NetList("i2c").Select(n => n.Key).SequenceEqual(["I2C_SCL", "I2C_SDA"]));

foreach (var (sample, parts, pins) in new[]
         {
             ("demo.bdv", 2, 3), ("demo-long.bdv", 1, 199), ("demo.bvr", 2, 3), ("demo.bvr3", 2, 3),
             ("demo-panel.cad", 2, 3), ("demo.cst", 4, 4), ("asc/pins.asc", 2, 3),
         })
{
    var loaded = BoardLoader.Load(Path.Combine(samples, sample));
    Check($"{sample} loads", loaded.Parts.Count == parts && loaded.Pins.Count == pins && new Board(loaded).Bounds.Width > 0);
}
Check("CAE takes its own key, not an FZ key", !FzReader.IsValidKey(fzKey, cae: true));

var folder = Directory.CreateTempSubdirectory().FullName;
var notes = new AnnotationStore(Path.Combine(folder, "my.board.brd"));
Check("annotation database is named like the original's", notes.DatabasePath.EndsWith("my.board_brd.sqlite3"));
Check("reading does not create a database", notes.Load().Count == 0 && !File.Exists(notes.DatabasePath));
notes.Add(1, -50, 70, "GND", "U1", "A1", "kurz gegen Masse – \"C5\"");
notes.Add(0, 1, 2, "", "", "", "second");
var saved = notes.Load();
Check("annotations are saved", saved.Count == 2 && saved[0] is { Side: 1, X: -50, Y: 70, Part: "U1" } && saved[0].Note.EndsWith("\"C5\""));
notes.Update(saved[0].Id, "changed");
notes.Remove(saved[1].Id);
Check("annotations can be changed and removed", notes.Load() is [{ Note: "changed" }]);
Directory.Delete(folder, true);

var mirrored = new ViewTransform();
mirrored.Resize(800, 600);
mirrored.Mirror();
mirrored.Rotate(-1);
var (mx, my) = mirrored.ToScreen(12, 34);
var back = mirrored.ToBoard(mx, my);
Check("mirrored and turned view maps back", mirrored.Rotation == 3 && Math.Abs(back.X - 12) < 1e-9 && Math.Abs(back.Y - 34) < 1e-9);

var rejected = false;
try { BoardLoader.Read("hello"u8.ToArray()); } catch (InvalidDataException) { rejected = true; }
var altium = BoardLoader.Load(Path.Combine(samples, "demo-altium.pcbdoc"));
Check("Altium text loads", altium.Parts.Count == 2 && altium.Pins.Count == 4 && altium.Segments.Count > 3);
Check("Altium pad without a net is unconnected",
    altium.Pins.Any(p => p.Net == "UNCONNECTED") && !new Board(altium).Nets.Contains("UNCONNECTED"));
var xzzKey = XzzReader.ParseKey(File.ReadAllText(Path.Combine(samples, "demo.pcb.key")));
foreach (var name in new[] { "demo.pcb", "demo-masked.pcb" })
{
    var xzz = BoardLoader.Load(Path.Combine(samples, name), xzzKey: xzzKey);
    Check($"{name} loads", xzz.Parts.Count == 3 && xzz.Pins.Count == 6 && xzz.Pins[0].Net == "GND");
}
Check("XZZPCB without a key says so", Rejects(() => BoardLoader.Load(Path.Combine(samples, "demo.pcb")), "XZZPCB key"));
Check("XZZPCB with another key is rejected",
    Rejects(() => BoardLoader.Load(Path.Combine(samples, "demo.pcb"), xzzKey: xzzKey ^ 0x0600000000000000), "wrong"));
var allegro = new byte[0x100];
"all"u8.CopyTo(allegro.AsSpan(0xf8));
Check("Allegro is named", Rejects(() => BoardLoader.Read(allegro), "Allegro"));

var darkColours = BoardColors.For(false);
var changedColours = BoardColors.For(true, new Dictionary<string, string> { ["pinDefaultColor"] = "0x11223344", ["boardFillColor"] = "oops" });
Check("theme colours", darkColours["backgroundColor"] == 0x000000ff && changedColours["pinDefaultColor"] == 0x11223344 &&
                       changedColours["boardFillColor"] == 0xddddddff);

var keys = new KeyMap();
Check("default keys", keys.ActionFor("O", true) == "Open" && keys.ActionFor("Space", false) == "Flip" && keys.ActionFor("O", false) is null);
var ownKeys = new KeyMap(new Dictionary<string, string> { ["Mirror"] = KeyMap.FromObv("R|ModCtrl~M") });
Check("changed keys win", ownKeys.ActionFor("R", false) == "Mirror" && ownKeys.ActionFor("M", true) == "Mirror" &&
                          ownKeys.ActionFor("M", false) is null && ownKeys.ActionFor("Period", false) == "RotateCW");

var boardFolder = Directory.CreateTempSubdirectory().FullName;
try
{
    var boardPath = Path.Combine(boardFolder, "board.brd");
    var conf = Path.Combine(boardFolder, "board.conf");
    File.WriteAllLines(conf, ["# kept", "Other = 1", "TopImageFile = top.png", "TopImageScalingX = 2.5", "PDFFilePath = docs/a.pdf"]);
    var config = BoardConfig.Load(boardPath);
    Check("board .conf is read", config.Top.File == Path.Combine(boardFolder, "top.png") && config.Top.ScalingX == 2.5 &&
                                 config.PdfPath == Path.Combine(boardFolder, "docs", "a.pdf") && config.Bottom.File == "");
    config.Top.OffsetX = -40;
    config.Save();
    var again = BoardConfig.Load(boardPath);
    Check("board .conf is saved and other lines kept", again.Top.OffsetX == -40 && again.Top.ScalingX == 2.5 &&
        File.ReadAllLines(conf).Take(2).SequenceEqual(["# kept", "Other = 1"]));
    Check("PDF defaults to the board's name", BoardConfig.Load(Path.Combine(boardFolder, "x.cad")).PdfPath == Path.Combine(boardFolder, "x.pdf"));
}
finally
{
    Directory.Delete(boardFolder, true);
}
var picture = new BackgroundImage { OffsetX = 10, OffsetY = 20, ScalingX = 2 };
Check("picture is placed upright", picture.ToBoard(0, 0, 100, 50) == (10, 70) && picture.ToBoard(100, 50, 100, 50) == (210, 20));

{
    var gencad = Path.GetTempFileName();
    File.WriteAllText(gencad, "GENCAD 1.4\n$HEADER\n$ENDHEADER\n$SHAPES\nSHAPE s\nPIN 1 p 0 0\nPIN 2 p 10 0\n$ENDSHAPES\n" +
        "$COMPONENTS\nCOMPONENT R1\nPLACE 0 0\nSHAPE s\n$ENDCOMPONENTS\n$SIGNALS\nSIGNAL GND\nNODE R1 1\n$ENDSIGNALS\n");
    var loose = BoardLoader.Load(gencad);
    Check("GenCAD pin without a signal is not a net",
        loose.Pins.Any(p => p.Net == "UNCONNECTED") && new Board(loose).NetList().Select(n => n.Key).SequenceEqual(["GND"]));
    File.Delete(gencad);
}

Check("network paths in a .conf are refused",
    BoardConfig.IsForeignNetworkPath(@"\\evil\share\a.png", @"C:\boards") &&
    BoardConfig.IsForeignNetworkPath("//evil/share/a.png", @"\\nas\boards") &&
    BoardConfig.IsForeignNetworkPath(@"\\nas\other\a.png", @"\\nas\boards") &&
    BoardConfig.IsForeignNetworkPath(@"\\?\UNC\evil\share\a.png", @"C:\boards") &&
    BoardConfig.IsForeignNetworkPath(@"\??\UNC\evil\share\a.png", @"C:\boards"));
Check("local paths and the board's own share are allowed",
    !BoardConfig.IsForeignNetworkPath(@"images\a.png", @"C:\boards") &&
    !BoardConfig.IsForeignNetworkPath(@"D:\a.png", @"C:\boards") &&
    !BoardConfig.IsForeignNetworkPath(@"\\NAS\Boards\pics\a.png", @"\\nas\boards\x"));
{
    var dir = Directory.CreateTempSubdirectory().FullName;
    var conf = Path.Combine(dir, "b.conf");
    File.WriteAllLines(conf, [@"TopImageFile = \\evil\s\a.png", @"PDFFilePath = \\evil\s\a.pdf"]);
    var config = BoardConfig.Load(Path.Combine(dir, "b.brd"));
    Check("refused paths are not used", config.Top.File == "" && config.RefusedPaths.Count == 2 &&
        config.PdfPath == Path.Combine(dir, "b.pdf"));
    config.Save();
    Check("refused paths survive saving", BoardConfig.Load(Path.Combine(dir, "b.brd")).RefusedPaths.Count == 2);
    config.Top.File = "";
    config.PdfPath = Path.Combine(dir, "c.pdf");
    config.Save();
    Check("a new choice replaces a refused path", BoardConfig.Load(Path.Combine(dir, "b.brd")).RefusedPaths.Count == 0);

    var settingsFile = Path.Combine(dir, "settings.json");
    bool Usable(string text) => text.StartsWith('{') && text.EndsWith('}');
    SafeFile.Write(settingsFile, "{1}", Usable);
    SafeFile.Write(settingsFile, "{2}", Usable);
    File.WriteAllText(settingsFile, "{bro");
    Check("a damaged file is read from its backup", SafeFile.Read(settingsFile, Usable) == "{1}");
    SafeFile.Write(settingsFile, "{3}", Usable);
    Check("a damaged file does not replace the backup", File.ReadAllText(SafeFile.Backup(settingsFile)) == "{1}" &&
        SafeFile.Read(settingsFile, Usable) == "{3}" && Directory.GetFiles(dir, "*.tmp").Length == 0);
    Directory.Delete(dir, true);
}

{
    // Another program holding the name, which then lets go of it.
    var name = "obv-busy-" + Environment.ProcessId;
    var blocker = new System.IO.Pipes.NamedPipeServerStream(name, System.IO.Pipes.PipeDirection.In, 1,
        System.IO.Pipes.PipeTransmissionMode.Byte,
        System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.CurrentUserOnly);
    var reports = 0;
    var reported = new TaskCompletionSource();
    var received = new TaskCompletionSource<string>();
    using var stop = new CancellationTokenSource();
    var listening = SearchPipe.Listen(name, t => received.TrySetResult(t), stop.Token,
        _ => { Interlocked.Increment(ref reports); reported.TrySetResult(); });
    Check("a pipe that keeps failing is reported", reported.Task.Wait(10_000));
    Thread.Sleep(2000);
    Check("it is reported only once and listening goes on", reports == 1 && !listening.IsCompleted);
    blocker.Dispose();
    // The listener may be waiting before its next try, so ask more than once.
    for (var i = 0; i < 20 && !received.Task.IsCompleted; i++)
    {
        SearchPipe.Send(name, "C5");
        received.Task.Wait(1000);
    }
    Check("reverse search comes back when the name is free", received.Task.IsCompleted && received.Task.Result == "C5");
    stop.Cancel();
    Check("the recovered listener stops", listening.Wait(5000));
}

{
    var sensed = new BoardFile();
    sensed.Parts.Add(new Part { Name = "R10" });
    sensed.Parts.Add(new Part { Name = "R2" });
    sensed.Parts.Add(new Part { Name = BoardFile.TestPadPart, Side = OpenBoardView.Core.Side.Top });
    foreach (var part in new[] { 3, 1, 2 })
        sensed.Pins.Add(new Pin { Part = part, Net = "SENSE", Number = part == 3 ? null : "1", Side = OpenBoardView.Core.Side.Top });
    Check("a net lists part pins in order, then test pads",
        new Board(sensed).NetPins("sense").Select(p => p.Label).SequenceEqual(["R2.1", "R10.1", "Test pad (top)"]));
}

{
    // Pins 150 mil apart around one large pad in the middle.
    List<BoardPoint> around = [new(0, 0), new(150, 0), new(150, 150), new(0, 150), new(75, 75)];
    var shape = PartShape.For("U50", around, Bounds.Of(around), [4, 4, 4, 4, 53]);
    Check("a large centre pad does not widen the part", shape.Outline.Max(p => p.X) - shape.Outline.Min(p => p.X) == 170);
    var wide = PartShape.For("MH1", around, Bounds.Of(around), [4, 40, 4, 4, 4]);
    Check("a large pad at the edge still fits inside", wide.Outline.Max(p => p.X) == 190 && wide.Outline.Min(p => p.X) == -10);
}

{
    List<BoardPoint> ends = [new(0, 0), new(400, 0)];
    var real = PartShape.For("L1", ends, Bounds.Of(ends), [69, 69]);
    var guessed = PartShape.For("L1", ends, Bounds.Of(ends));
    Check("an inductor with real pads is as wide as they are",
        real.Outline.Max(p => p.Y) - real.Outline.Min(p => p.Y) == 138 &&
        guessed.Outline.Max(p => p.Y) - guessed.Outline.Min(p => p.Y) == 400);
}

{
    BoardFile Text(string content)
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, content);
        try { return BoardLoader.Load(path); }
        finally { File.Delete(path); }
    }

    var gencad = Text("GENCAD 1.4\n$HEADER\n$ENDHEADER\n$SHAPES\nSHAPE s\nPIN 1 p 0 0\n$ENDSHAPES\n" +
        "$COMPONENTS\nCOMPONENT R1\nPLACE 0 0\nSHAPE s\n$ENDCOMPONENTS\n$SIGNALS\nSIGNAL GND\nNODE R1 1\n$ENDSIGNALS\n" +
        "$TRACKS\nTRACK w 12\n$ENDTRACKS\n$ROUTES\nROUTE GND\nTRACK w\nLAYER TOP\nLINE 0 0 100 0\n" +
        "LAYER INNER1\nARC 100 0 0 100 0 0\nLAYER SOLDERMASK\nLINE 0 0 5 5\n$ENDROUTES\n");
    Check("GenCAD traces", gencad.Layers.SequenceEqual([new("TOP", OpenBoardView.Core.Side.Top),
            new("INNER1", OpenBoardView.Core.Side.Both)]) &&
        gencad.Traces[0] == new Trace(new(0, 0), new(100, 0), 12, 0, "GND") && gencad.Traces.Count > 10 &&
        gencad.Traces[^1].To == new BoardPoint(0, 100));

    var copper = new Board(gencad);
    Check("copper is found under a point", copper.CopperNetAt(50, 5, 2, _ => true, true) == "GND" &&
        copper.CopperNetAt(50, 20, 2, _ => true, true) is null && copper.CopperNetAt(50, 5, 2, _ => false, true) is null);

    var kicad = Text("(kicad_pcb (net 1 \"GND\") (footprint \"x\" (layer \"F.Cu\") (at 0 0) " +
        "(pad \"1\" smd rect (at 0 0) (size 1 1) (layers \"F.Cu\") (net 1 \"GND\"))) " +
        "(segment (start 0 0) (end 2.54 0) (width 0.254) (layer \"F.Cu\") (net 1)) " +
        "(arc (start 0 0) (mid 1 1) (end 2 0) (width 0.254) (layer \"In1.Cu\") (net 1)) " +
        "(via (at 2.54 0) (size 0.508) (layers \"F.Cu\" \"B.Cu\") (net 1)))");
    Check("KiCad traces and vias", kicad.Traces[0] is { From: { X: 0, Y: 0 }, To: { X: 100, Y: 0 }, Net: "GND" } &&
        kicad.Layers.Count == 2 && kicad.Traces.Count > 3 && kicad.Vias is [{ At.X: 100, Net: "GND" }] &&
        kicad.Segments.Count == 0);

    var zoned = Text("(kicad_pcb (net 1 \"GND\") (footprint \"f\" (layer \"F.Cu\") (at 0 0) " +
        "(pad \"1\" smd rect (at 0 0) (size 1 1) (layers \"F.Cu\") (net 1 \"GND\"))) " +
        "(zone (net 1) (net_name \"GND\") (layer \"B.Cu\") " +
        "(filled_polygon (layer \"B.Cu\") (pts (xy 0 0) (xy 2.54 0) (xy 2.54 2.54)))))");
    Check("KiCad filled zones", zoned.Areas is [{ Net: "GND", Points.Count: 3 }] &&
        zoned.Layers[0].Side == OpenBoardView.Core.Side.Bottom);

    var eagle = Text("<?xml version=\"1.0\"?><eagle version=\"9\"><drawing><board><libraries><library name=\"l\">" +
        "<packages><package name=\"p\"><smd name=\"1\" x=\"0\" y=\"0\" dx=\"1\" dy=\"1\" layer=\"1\"/></package>" +
        "</packages></library></libraries><elements><element name=\"R1\" library=\"l\" package=\"p\" x=\"0\" y=\"0\"/>" +
        "</elements><signals><signal name=\"GND\"><wire x1=\"0\" y1=\"0\" x2=\"2.54\" y2=\"0\" width=\"0.254\" layer=\"16\"/>" +
        "<wire x1=\"0\" y1=\"0\" x2=\"1\" y2=\"1\" width=\"0\" layer=\"19\"/>" +
        "<via x=\"2.54\" y=\"0\" drill=\"0.3\"/></signal></signals></board></drawing></eagle>");
    Check("Eagle traces and vias", eagle.Traces is [{ To.X: 100, Net: "GND" }] &&
        eagle.Layers[0].Side == OpenBoardView.Core.Side.Bottom && eagle.Vias.Count == 1);

    var routed = Text(File.ReadAllText(Path.Combine(samples, "demo-altium.pcbdoc")).TrimEnd() +
        "\n|RECORD=Track|LAYER=TOP|NET=0|X1=10mil|Y1=10mil|X2=60mil|Y2=10mil|WIDTH=8mil" +
        "\n|RECORD=Via|NET=1|X=60mil|Y=10mil|DIAMETER=20mil\n");
    Check("Altium traces and vias", routed.Traces is [{ Width: 8, Net: "GND" }] &&
        routed.Vias is [{ Radius: 10, Net: "PP3V3" }] &&
        routed.Segments.Count == BoardLoader.Load(Path.Combine(samples, "demo-altium.pcbdoc")).Segments.Count);
}

{
    // The sorted squares must give the same answers as looking at everything.
    var random = new Random(1);
    var many = new BoardFile();
    for (var i = 0; i < 300; i++)
    {
        int x = random.Next(-2000, 2000), y = random.Next(-2000, 2000);
        many.Parts.Add(new Part { Name = $"R{i}" });
        many.Pins.Add(new Pin { Part = i + 1, Position = new(x, y) });
        many.Pins.Add(new Pin { Part = i + 1, Position = new(x + random.Next(10, 300), y + random.Next(10, 300)) });
    }
    var picking = new Board(many);
    var same = true;
    var hits = 0;
    for (var n = 0; n < 3000; n++)
    {
        double x = random.Next(-2100, 2100), y = random.Next(-2100, 2100), reach = n % 100 == 0 ? 5000 : 30;
        var pin = picking.Pins.Select(p => (Pin: p, D: Math.Sqrt(Math.Pow(p.Position.X - x, 2) + Math.Pow(p.Position.Y - y, 2))))
            .Where(p => p.D <= Math.Max(p.Pin.Radius, reach)).OrderBy(p => p.D).Select(p => p.Pin).FirstOrDefault();
        var part = picking.Components
            .Select(c => (Part: c, W: c.Shape.Outline.Max(p => p.X) - c.Shape.Outline.Min(p => p.X),
                H: c.Shape.Outline.Max(p => p.Y) - c.Shape.Outline.Min(p => p.Y)))
            .Where(c => x >= c.Part.Shape.Outline.Min(p => p.X) && x <= c.Part.Shape.Outline.Max(p => p.X) &&
                        y >= c.Part.Shape.Outline.Min(p => p.Y) && y <= c.Part.Shape.Outline.Max(p => p.Y))
            .OrderBy(c => c.W * c.H).Select(c => c.Part).FirstOrDefault();
        same &= picking.PinAt(x, y, reach, _ => true) == pin && picking.PartAt(x, y, _ => true) == part;
        if (part is not null) hits++;
    }
    Check("pins and parts are found under the pointer as before", same && hits > 100);
}

{
    using var times = new FrameTimes();
    using var meter = new System.Diagnostics.Metrics.Meter(FrameTimes.MeterName);
    var draw = meter.CreateHistogram<double>("avalonia.comp.render.time");
    var arrange = meter.CreateHistogram<double>("avalonia.ui.arrange.time");
    draw.Record(3);
    draw.Record(35);
    draw.Record(2);
    arrange.Record(1);
    times.BoardRedrawn();
    times.BoardRedrawn();
    var read = times.Read();
    Check("frame times keep the longest since the last redraw of the board",
        read[0].Times is [35] && read[3].Times is [1] && read[4].Times is []);
    for (var i = 0; i < FrameTimes.Kept + 5; i++) { draw.Record(i); times.BoardRedrawn(); }
    var kept = times.Read()[0].Times;
    Check("frame times forget the oldest", kept.Length == FrameTimes.Kept && kept[0] == 5);
}

{
    var series = new BoardFile();
    void TwoPins(string name, string a, string b)
    {
        series.Parts.Add(new Part { Name = name });
        var x = series.Parts.Count * 100;
        series.Pins.Add(new Pin { Part = series.Parts.Count, Position = new(x, 0), Net = a });
        series.Pins.Add(new Pin { Part = series.Parts.Count, Position = new(x + 50, 0), Net = b });
    }
    TwoPins("R1", "DATA", "DATA_OUT");
    TwoPins("R2", "DATA", "+3V3");      // pull-up
    TwoPins("R3", "DATA", "GND");       // pull-down
    TwoPins("C1", "DATA", "AC");        // a capacitor does not carry it on
    TwoPins("L1", "SW_NODE", "+1V8");
    TwoPins("R4", "+12V", "12V_SENSE_IN");
    TwoPins("RT1", "DATA", "NTC");      // not one of the known kinds
    TwoPins("F1", "12V_IN", "+12V");
    TwoPins("R5", "+12V", "+5V");
    var linked = new Board(series);
    string Links(string net) => string.Join(" ", linked.SeriesLinks(net).Select(l => $"{l.Net}/{l.Through.Name}"));
    Check("a net goes on through a series resistor, not to supplies or ground", Links("DATA") == "DATA_OUT/R1");
    Check("a coil carries on from a switching node to its rail", Links("SW_NODE") == "+1V8/L1");
    Check("a rail goes on through fuses and rail-to-rail resistors", Links("+12V") == "+5V/R5 12V_IN/F1");
    Check("ground goes nowhere", Links("GND") == "" && Links("missing") == "");
    Check("upright part outlines are told from tilted ones",
        linked.Components[0].Shape.Upright &&
        !new PartShape([new(0, 0), new(10, 10), new(0, 20), new(-10, 10)], [], 7, null).Upright);
}

{
    var crowded = new BoardFile();
    var names = Enumerable.Range(100, 60).Select(i => $"R{i}").Append("XR1").Append("R1").ToList();
    for (var i = 0; i < names.Count; i++)
    {
        crowded.Parts.Add(new Part { Name = names[i] });
        crowded.Pins.Add(new Pin { Part = i + 1, Position = new(i * 100, 0), Net = $"N{names[i]}" });
    }
    crowded.Pins.Add(new Pin { Part = 1, Position = new(0, 50), Net = "R1" });
    var many = new Board(crowded);
    var listed = Searcher.Parts(many, "r1", SearchMode.Substring, false, 30).Select(p => p.Name).ToList();
    Check("a short list of matches has the exact name first", listed.Count == 30 && listed[0] == "R1" && listed[1] == "R100");
    Check("the same for nets", Searcher.Nets(many, "R1", SearchMode.Substring, false, 30)[0] == "R1");

    var turned = new ViewTransform { SideBySide = true };
    turned.Resize(800, 600);
    turned.Rotate();
    turned.Mirror();
    turned.Flip();
    var upright = turned.Upright();
    Check("a new board is shown from the top, not turned", !upright.BottomSide && !upright.Mirrored &&
        upright.Rotation == 0 && upright.SideBySide && upright.Width == 800 && upright.Height == 600);

    string[] before = ["a", "b", "c", "d"];
    Check("boards out of reach stay where they were in the tab list",
        string.Join("", SavedTabs.Keeping(before, ["a", "d", "e"], ["b", "c"])) == "abcde" &&
        string.Join("", SavedTabs.Keeping(before, [], ["a", "c"])) == "ac" &&
        string.Join("", SavedTabs.Keeping(before, ["c", "a"], ["b"])) == "cab");
    var here = Path.GetTempFileName();
    Check("only a board whose folder is gone is out of reach",
        !SavedTabs.OutOfReach(here) &&
        !SavedTabs.OutOfReach(Path.Combine(Path.GetTempPath(), "gone.brd")) &&
        SavedTabs.OutOfReach(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "gone.brd")));
    File.Delete(here);

    var repair = new RepairData();
    repair.SetReading("+3V3", new(Voltage: "3.3", Diode: "450"));
    repair.SetNow("+3V3", new(Voltage: "1.2", Diode: "455"));
    repair.SetNow("<X>", new(Voltage: "5"));
    var report = RepairReport.Html("b", DateTime.Now, [], repair, []);
    Check("the report marks measured values that differ",
        report.Contains("<td>3.3</td><td class=\"differs\">1.2</td>") && report.Contains("<td>450</td><td>455</td>") &&
        report.Contains("<td>&lt;X&gt;</td>"));
}

static bool Rejects(Action load, string message)
{
    try { load(); return false; }
    catch (InvalidDataException e) { return e.Message.Contains(message); }
}

Check("unknown file is rejected", rejected);

Check("colour names read as words", BoardColors.Label("pinSameNetFillColor") == "Pin same net fill" &&
                                   BoardColors.Label("pinA1PadColor") == "Pin a1 pad");
Check("colours are written as in obv.conf", BoardColors.TryParse(BoardColors.Format(0x0300c3ff), out var rgba) && rgba == 0x0300c3ff);
Check("position is shown in inches and millimetres",
    Readout.Position(1000, -500) == "Position: 1.000\", -0.500\" (25.40, -12.70 mm)");

{
    var demo = new Board(BoardLoader.Load(Path.Combine(samples, "demo.brd2")));
    var part = demo.PartList()[0];
    Check("search finds a part by substring, prefix and whole name",
        Searcher.Parts(demo, part.Name[^1..], SearchMode.Substring, false).Contains(part) &&
        Searcher.Parts(demo, part.Name[..1], SearchMode.Prefix, false).Contains(part) &&
        Searcher.Parts(demo, part.Name.ToLowerInvariant(), SearchMode.Whole, false).SequenceEqual([part]) &&
        Searcher.Parts(demo, "", SearchMode.Substring, false).Count == 0);
    var net = demo.NetList()[0].Key;
    Check("search finds a net", Searcher.Nets(demo, net, SearchMode.Whole, false).SequenceEqual([net]));
}
Check("close names are suggested, the closest first",
    Searcher.Suggest(["PP3V3_S0", "PP3V4_S0", "PP5V_S0", "GND"], "pp3v4").SequenceEqual(["PP3V4_S0", "PP3V3_S0"]) &&
    Searcher.Suggest(["GND"], "XYZ123").Count == 0);
{
    var turning = new ViewTransform { FlipVertically = true };
    turning.Resize(800, 600);
    turning.CenterOn(0, 0);
    var before = turning.ToScreen(10, 20);
    turning.Flip();
    var after = turning.ToScreen(10, 20);
    Check("flipping upside down keeps left and right", turning.BottomSide && after.X == before.X && after.Y == 600 - before.Y);
    turning.FlipAround(100, 50);
    var point = turning.ToBoard(100, 50);
    turning.FlipAround(100, 50);
    var still = turning.ToScreen(point.X, point.Y);
    Check("flipping around the pointer keeps that point", Math.Abs(still.X - 100) < 1e-6 && Math.Abs(still.Y - 50) < 1e-6);
}
for (var turns = 0; turns < 4; turns++)
{
    var sided = new ViewTransform();
    sided.Resize(800, 600);
    sided.CenterOn(0, 0);
    sided.Rotate(turns);
    var before = sided.ToScreen(10, 20);
    sided.Flip();
    var after = sided.ToScreen(10, 20);
    Check($"changing sides turns left to right after {turns} quarter turns",
        sided.BottomSide && after.X == 800 - before.X && after.Y == before.Y);
}
{
    var history = new History<int>((a, b) => a == b);
    history.Add(1); history.Add(2); history.Add(2); history.Add(3);
    Check("history goes back and forward", history.TryMove(-1, out var earlierOne) && earlierOne == 2
        && history.TryMove(1, out var ahead) && ahead == 3 && !history.TryMove(1, out _));
    history.TryMove(-1, out _);
    history.Add(4);
    Check("a new selection drops what was ahead", !history.TryMove(1, out _)
        && history.TryMove(-1, out var earlier) && earlier == 2);

    var repairBoard = Path.Combine(Path.GetTempPath(), $"repair-{Guid.NewGuid():N}.brd");
    var data = new RepairData();
    data.SetReading("PP3V3", new("0.450", "3.3", ""));
    data.SetMark("U1", PartMark.Suspect);
    data.Save(repairBoard);
    var loaded = RepairData.Load(repairBoard);
    Check("readings and marks are saved and loaded",
        loaded.Reading("PP3V3").Diode == "0.450" && loaded.Mark("U1") == PartMark.Suspect);
    File.WriteAllText(RepairData.PathFor(repairBoard), "{ broken");
    var refused = false;
    try { RepairData.Load(repairBoard); } catch (IOException) { refused = true; }
    Check("a damaged repair file is not taken as empty", refused);
    File.Delete(RepairData.PathFor(repairBoard));
}
Check("a distance is given in mm and mil", Distance.Between(0, 0, 300, 400) == "12.70 mm / 500 mil");
{
    var original = new ViewTransform();
    var copy = original.Clone();
    copy.Flip();
    Check("a saved view is not changed by the copy", !original.BottomSide && copy.BottomSide);
}
{
    var mine = new RepairData();
    mine.SetReading("A", new("0.4", "", ""));
    var theirs = new RepairData();
    theirs.SetReading("A", new("0.5", "3.3", ""));
    theirs.SetReading("B", new("1", "", ""));
    theirs.SetMark("U1", PartMark.Replaced);
    var shared = RepairData.Parse(theirs.ExportReadings());
    Check("exported readings carry no marks", shared.Marks.Count == 0 && shared.Readings.Count == 2);
    Check("importing keeps one's own values", mine.Import(shared, n => n == "A") == (1, 1, 1)
        && mine.Reading("A") == new NetReading("0.4", "3.3", ""));
    theirs.SetReading("<x>", new("1", "", ""));
    var page = RepairReport.Html("a&b.brd", new DateTime(2027, 1, 1), [1, 2], theirs, []);
    Check("the report escapes names and lists replaced parts",
        page.Contains("a&amp;b.brd") && page.Contains("&lt;x&gt;") && page.Contains("<td>U1</td><td>Replaced</td>"));
}
{
    var data = new RepairData();
    data.SetReading("B", new("0.5"));
    Check("the next unmeasured net skips measured ones and goes round",
        data.NextUnmeasured(["A", "B", "C"], "A", r => r.Diode) == "C"
        && data.NextUnmeasured(["A", "B", "C"], "C", r => r.Diode) == "A"
        && data.NextUnmeasured(["A", "B"], "A", r => r.Diode) is null);
}
{
    var tuning = new Tuning();
    var count = tuning.Import(new Dictionary<string, string>
    {
        ["zoomFactor"] = "0.5", ["flipMode"] = "1", ["pinShapeSquare"] = "true", ["panModifier"] = "0", ["other"] = "1",
    });
    Check("behaviour settings are read from obv.conf", count == 4 && tuning.ZoomStep == 41 && tuning.FlipAroundPointer &&
        tuning.SquarePins && tuning.PanModifier == 1);
}
Check("GVariant strings round trip", GVariant.FirstString("x.SelectionChanged (" + GVariant.Quote("a'b\\c") + ",)") == "a'b\\c" &&
    GVariant.FirstString("(':1.5',)") == ":1.5" && GVariant.FirstString("()") is null);
{
    var name = SearchPipe.Name(null, "obv-test-" + Environment.ProcessId);
    var received = new TaskCompletionSource<string>();
    using var stop = new CancellationTokenSource();
    var listening = SearchPipe.Listen(name, t => received.TrySetResult(t), stop.Token);
    Check("a reverse search reaches the running program", SearchPipe.Send(name, "R12 Ω") &&
        received.Task.Wait(5000) && received.Task.Result == "R12 Ω");
    stop.Cancel();
    Check("the listener stops", listening.Wait(5000));
    Check("a board's PDF has its own pipe", SearchPipe.Name("a.pdf") != SearchPipe.Name("b.pdf") &&
        SearchPipe.Name("a.pdf") == SearchPipe.Name(Path.GetFullPath("a.pdf")));
}

Check("a single long list takes all the room", SpaceShare.Split(800, [5000], 150).SequenceEqual([800.0]));
Check("short lists leave their room to the long one",
    SpaceShare.Split(800, [5000, 80, 80], 150).SequenceEqual([640.0, 80, 80]));
Check("long lists keep a useful height without room", SpaceShare.Split(100, [5000, 5000], 150).SequenceEqual([150.0, 150]));

// A made-up TVW board: one layer, one two-pin part and one bare test pad.
{
    var bytes = new MemoryStream();
    var w = new BinaryWriter(bytes);
    void U(params int[] values) { foreach (var v in values) w.Write(v); }
    void B(params byte[] values) => w.Write(values);
    void T(string text) { B((byte)text.Length); w.Write(Encoding.ASCII.GetBytes(text)); }
    void Zero(int count) => w.Write(new byte[count]);

    T("O95w-28ps49m 02v9o."); U(1); T(""); T(""); T(""); Zero(3); U(0, 0, 0, 1);
    U(3, 2, 1); T("TOP"); T("TOP"); T(""); U(1, 0, 0);
    U(11); U(1, 4000, 2000, 0, 0, 0); // one round shape
    U(1, 0, 1);
    U(3, 2);
    foreach (var (net, x, exposed) in new[] { (0, 10000, false), (1, 20000, false), (1, 30000, true) })
    {
        U(net, 10, x, 5000); B(exposed ? (byte)1 : (byte)0, 1, 0, 0);
        if (exposed) Zero(16);
        B(0, 0);
    }
    U(0, 0, 0);          // lines, arcs, surfaces
    U(0, 0, 7);          // texts
    U(0, 0, 4, 0, 0, 0, 0, 0, 0); // test points
    U(0, 0, 0, 0);
    U(2, 2); T("GND"); T("VCC");
    U(0, 0, 4); T(""); U(0, 0);
    U(0, 7874); for (var i = 0; i < 8; i++) T("");
    for (var side = 0; side < 2; side++) { U(3); T(""); U(0, 0); U(0, 0); }
    Zero(48); U(10000); Zero(14);
    U(1, 0);
    T("R1"); U(9000, 4000, 21000, 6000, 15000, 5000, 0, 0, 3, 0, 0); B(0); T("10k"); T(""); T(""); T("0402");
    U(2, 0, 0); U(0, 0, 1); T("1"); U(0); U(8, 0, 2); T("2");
    U(0);

    var tvw = BoardLoader.Read(bytes.ToArray());
    Check("TVW part and pins", tvw.Parts[0] is { Name: "R1", Side: OpenBoardView.Core.Side.Top, ManufacturerCode: "10k 0402" } &&
        tvw.Pins.Take(2).Select(p => (p.Position.X, p.Position.Y, p.Net, p.Radius))
            .SequenceEqual([(100, 50, "GND", 10.0), (200, 50, "VCC", 10.0)]));
    Check("TVW bare copper is a test pad", tvw.Nails is [{ Net: "VCC", Position.X: 300 }] && tvw.Pins.Count == 3);
    var cut = false;
    try { BoardLoader.Read(bytes.ToArray()[..200]); }
    catch (InvalidDataException) { cut = true; }
    Check("a cut off TVW file is refused", cut);
}

{
    var kicad = BoardLoader.Load(Path.Combine(samples, "demo.kicad_pcb"));
    Check("KiCad turns and places pads", kicad.Pins.Select(p => (p.Position.X, p.Position.Y, p.Net))
        .SequenceEqual([(394, -157, "GND"), (394, -236, "VCC"), (787, -197, "GND")]));
    Check("KiCad parts, sides and outline", kicad.Parts is [{ Name: "R1", ThroughHole: false }, { Name: "J1", ThroughHole: true }] &&
        kicad.Parts[1].ManufacturerCode == "pins \"A\" Header" && new Board(kicad).Bounds is { Width: 1000, Height: 500 });

    var eagle = BoardLoader.Load(Path.Combine(samples, "demo-eagle.brd"));
    Check("Eagle turns and mirrors pads", eagle.Pins.Select(p => (p.Position.X, p.Position.Y, p.Net))
        .SequenceEqual([(394, 236, "GND"), (394, 157, "UNCONNECTED"), (748, 197, "GND"), (827, 197, "UNCONNECTED")]));
    Check("Eagle sides and curved outline", eagle.Parts[1].Side == OpenBoardView.Core.Side.Bottom &&
        eagle.Pins[2].Side == OpenBoardView.Core.Side.Bottom && new Board(eagle).Bounds is { Width: >= 1248 and <= 1250, Height: 500 });
}

{
    var bv = BoardLoader.Load(Path.Combine(samples, "demo.bv"));
    Check("BV parts, pins and test pads", bv.Parts.Count == 5 && bv.Pins.Count == 14 && bv.Nails.Count == 2 && bv.Outline.Count == 5);
    Check("BV fields, inches to mil and Unicode names",
        bv.Pins[0] is { Position: { X: 10, Y: 500 }, Net: "Ω_NET", Name: "A1", Number: "1", Side: OpenBoardView.Core.Side.Top } &&
        bv.Pins[4].Side == OpenBoardView.Core.Side.Both && bv.Parts[1].Side == OpenBoardView.Core.Side.Bottom);
}

{
    var release = UpdateCheck.Parse($$"""{"tag_name":"v1.2","html_url":"{{UpdateCheck.ReleasesPage}}/tag/v1.2"}""");
    Check("release tag and page are read", release.Version == new Version(1, 2, 0) && release.Url.EndsWith("/tag/v1.2"));
    Check("a foreign release page is not opened",
        UpdateCheck.Parse("""{"tag_name":"1.0.0","html_url":"https://example.com/"}""").Url == UpdateCheck.ReleasesPage);
}

{
    Check("rail voltages from names", RailVoltage.Of("+3V3") == 3.3 && RailVoltage.Of("PP1V05_S0") == 1.05 &&
        RailVoltage.Of("+12V") == 12 && RailVoltage.Of("VCC1.8V") == 1.8 && RailVoltage.Of("+5VSB") == 5);
    Check("signals and other names have no voltage", RailVoltage.Of("+3V3_EN") is null && RailVoltage.Of("GND") is null &&
        RailVoltage.Of("PCIE_RX1") is null);
    Check("readings are compared", !RepairData.Differs("0.450", "0,47") && RepairData.Differs("0.450", "0.02") &&
        !RepairData.Differs("4.7k", "4700") && RepairData.Differs("OL", "0.3") && !RepairData.Differs("3.3V", ""));
    var data = new RepairData();
    data.SetNow("A", new("0.1"));
    Check("today's readings are not exported", !data.ExportReadings().Contains("0.1"));

    var zip = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".zip");
    using (var archive = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
        System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(archive, Path.Combine(samples, "demo.brd2"), "a/demo.brd2");
    Check("board inside a zip", BoardLoader.Load(zip).Pins.Count == BoardLoader.Load(Path.Combine(samples, "demo.brd2")).Pins.Count);
    File.Delete(zip);
}

{
    var ipc = BoardLoader.Load(Path.Combine(samples, "demo.ipc"));
    Check("IPC-D-356 parts, pins and vias", ipc.Parts.Count == 4 && ipc.Pins.Count == 7 && ipc.Nails.Count == 1 && ipc.Warnings.Count == 0);
    Check("IPC-D-356 units, long names and unconnected pins",
        ipc.Pins[0] is { Position: { X: 100, Y: 200 }, Net: "+3V3", Number: "1", Radius: 15 } &&
        ipc.Pins[1].Net == "A_VERY_LONG_NET_NAME" && ipc.Pins.Any(p => p.Net == "UNCONNECTED"));
    Check("IPC-D-356 sides and through holes", ipc.Parts[0].Side == OpenBoardView.Core.Side.Top &&
        ipc.Parts[1].Side == OpenBoardView.Core.Side.Bottom && ipc.Parts[2] is { Side: OpenBoardView.Core.Side.Both, ThroughHole: true });
    Check("IPC-D-356 outline", ipc.Segments.Count == 4 && new Board(ipc).Bounds is { Width: 1000, Height: 800 });
    var metric = OpenBoardView.Core.Formats.IpcReader.Read(System.Text.Encoding.ASCII.GetBytes(
        "P  UNITS CUST 1\n327GND              R1    -1          A01X-025400Y+050800X0508Y0508\n"));
    Check("IPC-D-356 metric units", metric.Pins[0] is { Position: { X: -1000, Y: 2000 }, Radius: 10 });

    var both = new ViewTransform { BothSides = true };
    var shows = both.Shows(OpenBoardView.Core.Side.Top) && both.Shows(OpenBoardView.Core.Side.Bottom);
    Check("both sides show together", shows && both.Faces(OpenBoardView.Core.Side.Top) && !both.Faces(OpenBoardView.Core.Side.Bottom));
}

{
    var split = new ViewTransform { SideBySide = true };
    split.Resize(800, 600);
    split.Fit(new Bounds(0, 0, 1000, 500));
    ViewTransform top = split.Pane(false), bottom = split.Pane(true);
    Check("side by side: a half each, mirrored", top.ToScreen(500, 250) == (200, 300) && bottom.ToScreen(500, 250) == (600, 300) &&
        top.ToScreen(600, 250).X > 200 && bottom.ToScreen(600, 250).X < 600 && top.ToScreen(1000, 250).X <= 400);
    var follows = true;
    foreach (var x in new[] { 100.0, 700.0 })
    {
        var under = split.At(x).ToBoard(x, 100);
        split.Zoom(1.5, x, 100);
        var after = split.At(x).ToBoard(x, 100);
        follows &= Math.Abs(under.X - after.X) < 1e-6 && Math.Abs(under.Y - after.Y) < 1e-6;
        split.Pan(30, -10, x);
        var moved = split.At(x).ToScreen(under.X, under.Y);
        follows &= Math.Abs(moved.X - x - 30) < 1e-6 && Math.Abs(moved.Y - 90) < 1e-6;
    }
    Check("side by side: zoom and drag follow the half used", follows);
}

{
    var found = new Board(BoardLoader.Load(Path.Combine(samples, "demo.brd2")));
    var everything = Searcher.Lookup(found, "", FindKind.All);
    Check("lookup lists everything, parts first",
        everything.Count == found.PartList().Count + found.NetList().Count && !everything[0].IsNet && everything[^1].IsNet);
    Check("lookup keeps to the kind asked for",
        Searcher.Lookup(found, "", FindKind.Parts).All(h => !h.IsNet) && Searcher.Lookup(found, "", FindKind.Nets).All(h => h.IsNet));
    Check("lookup puts the exact name first",
        Searcher.Lookup(found, "gnd", FindKind.All)[0] is { IsNet: true, Name: "GND" } &&
        Searcher.Lookup(found, "u1", FindKind.All)[0] is { IsNet: false, Name: "U1" });
    Check("lookup finds nothing for nonsense", Searcher.Lookup(found, "qqqqqqqq", FindKind.All).Count == 0 &&
        Searcher.Near(found, "qqqqqqqq", FindKind.All).Count == 0);
    Check("near names offered for a typo", Searcher.Near(found, "GNF", FindKind.All).Any(h => h is { IsNet: true, Name: "GND" }));

    var kept = Directory.CreateTempSubdirectory().FullName;
    try
    {
        var store = new RecentCopies(Path.Combine(kept, "recent"), 2);
        Check("no recent files yet", store.List().Count == 0);
        string Make(string name, string text)
        {
            var path = Path.Combine(kept, name);
            File.WriteAllText(path, text);
            return path;
        }
        IEnumerable<string> Names() => store.List().Select(p => Path.GetFileName(p));
        store.Keep(Make("a.brd", "a"));
        store.Keep(Make("b.brd", "b"));
        Check("recent files, newest first", Names().SequenceEqual(["b.brd", "a.brd"]));
        store.Keep(store.List()[1]);
        Check("opening a recent file again moves it up", Names().SequenceEqual(["a.brd", "b.brd"]) &&
            File.ReadAllText(store.List()[0]) == "a");
        store.Keep(Make("c.brd", "c"));
        Check("only so many are kept", Names().SequenceEqual(["c.brd", "a.brd"]));
        store.Keep(Make("c.brd", "changed"));
        Check("another file of the same name is kept too", Names().SequenceEqual(["c.brd", "c.brd"]));
        store.Clear();
        Check("recent files cleared", store.List().Count == 0);
    }
    finally { Directory.Delete(kept, recursive: true); }
}

{
    var defaults = new ViewOptions();
    Check("view options: all on but net web and the dark board", Enum.GetValues<ViewOption>()
        .All(o => defaults[o] == o is not (ViewOption.NetWeb or ViewOption.AlwaysDarkBoard)));
    var changed = new ViewOptions();
    (changed[ViewOption.Pins], changed[ViewOption.AlwaysDarkBoard]) = (false, true);
    var read = ViewOptions.Parse(changed.ToString());
    Check("view options survive saving", Enum.GetValues<ViewOption>().All(o => read[o] == changed[o]));
    var damaged = ViewOptions.Parse("Pins=0\r\nNetWeb=yes\nNonsense=1\n99=1\nVias");
    Check("view options keep defaults for what cannot be read",
        !damaged[ViewOption.Pins] && !damaged[ViewOption.NetWeb] && damaged[ViewOption.Vias]);
}

return failed == 0 ? 0 : 1;
