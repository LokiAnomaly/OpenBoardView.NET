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
        try { return JsonSerializer.Deserialize<RepairData>(text, Options) is { Readings: not null, Marks: not null }; }
        catch (JsonException) { return false; }
    }
}
