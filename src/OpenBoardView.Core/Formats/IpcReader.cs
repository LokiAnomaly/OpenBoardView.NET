using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenBoardView.Core.Formats;

/// <summary>
/// IPC-D-356 and D-356A, the netlist that board houses test bare boards against. Records have fixed columns.
/// It has pads, vias and nets, and in D-356A the board outline, but no part shapes and no copper.
/// </summary>
public static partial class IpcReader
{
    /// <summary>The fields after the pin number: drill, access, position, size and rotation.</summary>
    [GeneratedRegex(@"(?:D *(?<drill>\d+)[PU]?)? *A(?<access>\d\d) *X(?<xs>[+\- ]?) *(?<x>\d+) *Y(?<ys>[+\- ]?) *(?<y>\d+)(?: *X *(?<w>\d+))?(?: *Y *(?<h>\d+))?")]
    private static partial Regex Fields();

    [GeneratedRegex(@"(?<pen>\*)? *(?:X(?<x>[+\-]?\d+))?(?:Y(?<y>[+\-]?\d+))?")]
    private static partial Regex Corner();

    public static bool Matches(ReadOnlySpan<byte> data)
    {
        // Long net names are listed first, so the records can start a long way in.
        var left = data[..Math.Min(data.Length, 4 << 20)];
        while (!left.IsEmpty)
        {
            var end = left.IndexOf((byte)'\n');
            var line = end < 0 ? left : left[..end];
            left = end < 0 ? default : left[(end + 1)..];
            if (line.Length > 40 && (line.StartsWith("317"u8) || line.StartsWith("327"u8))
                && Fields().IsMatch(LineReader.Decode(line[32..]))) return true;
        }
        return false;
    }

    public static BoardFile Read(byte[] data)
    {
        var file = new BoardFile();
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        var parts = new Dictionary<string, List<Pin>>(StringComparer.Ordinal);
        var order = new List<string>();
        var testPads = new List<Pin>();
        var seen = new Dictionary<(string, string, BoardPoint), Pin>();
        var drilled = new HashSet<string>(StringComparer.Ordinal);
        var perMil = 10.0; // CUST and CUST 0: 0.0001 inch
        var outline = false;
        var everySize = true;
        double lastX = 0, lastY = 0;
        BoardPoint? from = null;
        var unreadable = 0;

        double Mil(Group digits) => double.Parse(digits.ValueSpan, CultureInfo.InvariantCulture) / perMil;

        // Corners of one outline record. A coordinate that is left out has not changed; "*" lifts the pen.
        void ReadOutline(string text)
        {
            foreach (Match m in Corner().Matches(text))
            {
                if (m.Groups["pen"].Success) from = null;
                if (!m.Groups["x"].Success && !m.Groups["y"].Success) continue;
                if (m.Groups["x"].Success) lastX = Mil(m.Groups["x"]);
                if (m.Groups["y"].Success) lastY = Mil(m.Groups["y"]);
                var to = new BoardPoint((int)Math.Round(lastX), (int)Math.Round(lastY));
                if (from is { } start && start != to) file.Segments.Add((start, to));
                from = to;
            }
        }

        foreach (var raw in LineReader.Lines(data))
        {
            var line = LineReader.Decode(raw).TrimEnd();
            if (line.StartsWith("999", StringComparison.Ordinal)) break;
            if (line.StartsWith("P ", StringComparison.Ordinal))
            {
                var words = line[1..].Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (words.Length < 2) continue;
                if (words[0] == "UNITS")
                    // SI and CUST 1 are 0.001 mm; the others are inches.
                    perMil = words[1].StartsWith("SI", StringComparison.Ordinal) || words[1] == "CUST 1" ? 25.4 : 10;
                else if (words[0].StartsWith("NNAME", StringComparison.Ordinal)) aliases[words[0]] = words[1];
                continue;
            }
            if (line.StartsWith("389", StringComparison.Ordinal))
            {
                var body = line[3..].TrimStart();
                outline = body.StartsWith("BOARD_EDGE", StringComparison.Ordinal);
                from = null;
                if (outline) ReadOutline(body["BOARD_EDGE".Length..]);
                continue;
            }
            if (line.StartsWith("089", StringComparison.Ordinal))
            {
                if (outline) ReadOutline(line[3..]);
                continue;
            }
            outline = false;

            // 317 is a drilled point and 327 a surface pad. Tooling holes, conductors and the rest are left out.
            var through = line.StartsWith("317", StringComparison.Ordinal);
            if (!through && !line.StartsWith("327", StringComparison.Ordinal)) continue;
            var m = line.Length > 32 ? Fields().Match(line, 32) : Match.Empty;
            if (!m.Success) { unreadable++; continue; }

            var net = line[3..17].Trim();
            if (aliases.TryGetValue(net, out var full)) net = full;
            if (net == "N/C") net = "UNCONNECTED";
            var reference = line[20..26].Trim();
            var number = line[27..31].Trim();

            double x = Mil(m.Groups["x"]), y = Mil(m.Groups["y"]);
            if (m.Groups["xs"].Value == "-") x = -x;
            if (m.Groups["ys"].Value == "-") y = -y;
            var position = new BoardPoint((int)Math.Round(x), (int)Math.Round(y));

            // 00 is reachable from both sides and 01 from the top; anything higher is the far side.
            var access = int.Parse(m.Groups["access"].ValueSpan, CultureInfo.InvariantCulture);
            var side = access == 0 ? Side.Both : access == 1 ? Side.Top : Side.Bottom;

            // A rectangle's shorter side, or a round pad's diameter, else the hole's.
            var width = m.Groups["w"].Success ? Mil(m.Groups["w"]) : 0;
            var height = m.Groups["h"].Success ? Mil(m.Groups["h"]) : 0;
            var across = width > 0 && height > 0 ? Math.Min(width, height) : Math.Max(width, height);
            // The drill is in thousandths of an inch, or hundredths of a millimetre, ten times the other fields.
            if (across <= 0 && m.Groups["drill"].Success) across = Mil(m.Groups["drill"]) * 10;

            var loose = reference is "" or "VIA" or "NOREF";
            // The same pad can be listed once for each side.
            if (seen.TryGetValue((reference, number, position), out var same) && same.Net == net)
            {
                if (same.Side != side) same.Side = Side.Both;
                continue;
            }
            var pin = new Pin
            {
                Position = position, Side = side, Net = net, Radius = across / 2,
                Number = loose || number.Length == 0 ? null : number,
            };
            seen[(reference, number, position)] = pin;
            everySize &= across > 0;
            if (loose) { testPads.Add(pin); continue; }
            if (!parts.TryGetValue(reference, out var pins))
            {
                parts[reference] = pins = [];
                order.Add(reference);
            }
            pins.Add(pin);
            if (through) drilled.Add(reference);
        }

        foreach (var name in order)
        {
            var pins = parts[name];
            var side = pins.All(p => p.Side == Side.Top) ? Side.Top
                : pins.All(p => p.Side == Side.Bottom) ? Side.Bottom : Side.Both;
            file.Parts.Add(new Part { Name = name, Side = side, ThroughHole = drilled.Contains(name) });
            foreach (var pin in pins)
            {
                pin.Part = file.Parts.Count;
                file.Pins.Add(pin);
            }
        }
        if (testPads.Count > 0)
        {
            file.Parts.Add(new Part { Name = BoardFile.TestPadPart, Side = Side.Both });
            foreach (var pin in testPads)
            {
                pin.Part = file.Parts.Count;
                file.Pins.Add(pin);
                file.Nails.Add(new Nail { Position = pin.Position, Side = pin.Side, Net = pin.Net });
            }
        }
        if (file.Pins.Count == 0) throw new InvalidDataException("The IPC-D-356 file has no test points.");
        file.HasPadSizes = everySize;
        if (unreadable > 0) file.Warnings.Add($"{unreadable} test records could not be read.");
        return file;
    }
}
