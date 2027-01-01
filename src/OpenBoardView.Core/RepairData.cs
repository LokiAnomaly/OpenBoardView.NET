using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenBoardView.Core;

public enum PartMark { None, Checked, Suspect, Replaced }

/// <summary>Values measured on a known good board, as typed.</summary>
public sealed record NetReading(string Diode = "", string Voltage = "", string Resistance = "");

/// <summary>Readings and check marks, kept in a file next to the board.</summary>
public sealed class RepairData
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public Dictionary<string, NetReading> Readings { get; set; } = [];
    public Dictionary<string, PartMark> Marks { get; set; } = [];
    /// <summary>What the meter shows on the unit being repaired. Never exported as reference.</summary>
    public Dictionary<string, NetReading> Measured { get; set; } = [];

    public static string PathFor(string boardPath) => boardPath + ".repair.json";

    public NetReading Reading(string net) => Readings.GetValueOrDefault(net) ?? new();
    public PartMark Mark(string part) => Marks.GetValueOrDefault(part);

    public void SetReading(string net, NetReading reading)
    {
        if (reading == new NetReading()) Readings.Remove(net);
        else Readings[net] = reading;
    }

    public void SetMark(string part, PartMark mark)
    {
        if (mark == PartMark.None) Marks.Remove(part);
        else Marks[part] = mark;
    }

    public NetReading Now(string net) => Measured.GetValueOrDefault(net) ?? new();

    public void SetNow(string net, NetReading reading)
    {
        if (reading == new NetReading()) Measured.Remove(net);
        else Measured[net] = reading;
    }

    /// <summary>True when both are filled in and differ: numbers by more than 10 %, other text at all.</summary>
    public static bool Differs(string reference, string now)
    {
        if (reference.Length == 0 || now.Length == 0) return false;
        if (Number(reference) is { } a && Number(now) is { } b)
            return Math.Abs(a - b) > Math.Max(Math.Abs(a) * 0.1, 0.01) + 1e-9;
        return !reference.Equals(now, StringComparison.OrdinalIgnoreCase);
    }

    private static double? Number(string text)
    {
        text = text.Replace("ohm", "", StringComparison.OrdinalIgnoreCase).Replace("Ω", "").Replace(" ", "")
            .Replace(',', '.').TrimEnd('V', 'v', 'R');
        var scale = text.Length == 0 ? 1 : text[^1] switch { 'm' => 0.001, 'k' or 'K' => 1e3, 'M' => 1e6, _ => 1 };
        if (scale != 1) text = text[..^1];
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value * scale : null;
    }

    /// <summary>The next net after this one, going round, that has no value of the asked kind.</summary>
    public string? NextUnmeasured(IReadOnlyList<string> nets, string current, Func<NetReading, string> value)
    {
        var at = 0;
        while (at < nets.Count && nets[at] != current) at++;
        for (var i = 1; i <= nets.Count; i++)
        {
            var net = nets[(at + i) % nets.Count];
            if (net != current && value(Reading(net)).Length == 0) return net;
        }
        return null;
    }

    /// <summary>The readings alone: check marks belong to one unit, not to every board of the model.</summary>
    public string ExportReadings() => JsonSerializer.Serialize(new RepairData { Readings = Readings }, Options);

    public static RepairData Parse(string text) => Usable(text)
        ? JsonSerializer.Deserialize<RepairData>(text, Options)!
        : throw new IOException("Not a readings file.");

    /// <summary>Fills in empty values only, so that one's own measurements are never replaced.</summary>
    /// <returns>Values added, values that differ and were kept, and nets this board does not have.</returns>
    public (int Added, int Kept, int Unknown) Import(RepairData other, Func<string, bool> netExists)
    {
        int added = 0, kept = 0, unknown = 0;
        string Take(string mine, string? theirs)
        {
            if (string.IsNullOrEmpty(theirs)) return mine;
            if (mine.Length == 0) { added++; return theirs; }
            if (mine != theirs) kept++;
            return mine;
        }
        foreach (var (net, theirs) in other.Readings)
        {
            if (!netExists(net)) { unknown++; continue; }
            var mine = Reading(net);
            SetReading(net, new(Take(mine.Diode, theirs?.Diode), Take(mine.Voltage, theirs?.Voltage),
                Take(mine.Resistance, theirs?.Resistance)));
        }
        return (added, kept, unknown);
    }

    /// <summary>Throws when a file is there but cannot be read, so that it is not saved over.</summary>
    public static RepairData Load(string boardPath)
    {
        var path = PathFor(boardPath);
        if (SafeFile.Read(path, Usable) is { } text) return JsonSerializer.Deserialize<RepairData>(text, Options)!;
        if (File.Exists(path)) throw new IOException($"{Path.GetFileName(path)} is damaged and was left as it is.");
        return new();
    }

    public void Save(string boardPath) =>
        SafeFile.Write(PathFor(boardPath), JsonSerializer.Serialize(this, Options), Usable);

    private static bool Usable(string text)
    {
        try { return JsonSerializer.Deserialize<RepairData>(text, Options) is { Readings: not null, Marks: not null, Measured: not null }; }
        catch (JsonException) { return false; }
    }
}
