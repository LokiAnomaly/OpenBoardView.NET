using System.Diagnostics.Metrics;

namespace OpenBoardView.Core;

/// <summary>
/// How long the parts of drawing took, over the last redraws of the board. The numbers are the ones the
/// window toolkit (Avalonia) publishes as .NET metrics.
/// </summary>
public sealed class FrameTimes : IDisposable
{
    public const string MeterName = "Avalonia.Diagnostic.Meter";
    public const int Kept = 240;

    private static readonly (string Title, string[] Instruments)[] Kinds =
    [
        ("Draw (graphics thread)", ["avalonia.comp.render.time"]),
        ("Scene update (graphics thread)", ["avalonia.comp.update.time"]),
        ("Build (program thread)", ["avalonia.ui.render.time"]),
        ("Layout", ["avalonia.ui.measure.time", "avalonia.ui.arrange.time"]),
        ("Input", ["avalonia.ui.input.time"]),
    ];

    private readonly Lock _lock = new();
    private readonly Queue<double>[] _history = Kinds.Select(_ => new Queue<double>()).ToArray();
    private readonly double?[] _longest = new double?[Kinds.Length];
    private readonly MeterListener _listener = new();

    public FrameTimes()
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name != MeterName) return;
            var kind = Array.FindIndex(Kinds, k => k.Instruments.Contains(instrument.Name));
            if (kind >= 0) listener.EnableMeasurementEvents(instrument, kind);
        };
        _listener.SetMeasurementEventCallback<double>((_, milliseconds, _, kind) =>
        {
            lock (_lock)
                if (_longest[(int)kind!] is not { } longest || milliseconds > longest)
                    _longest[(int)kind] = milliseconds;
        });
        _listener.Start();
    }

    /// <summary>
    /// Makes one point of what was measured since the last redraw: the longest of each kind, so that the
    /// quick redraws of other windows do not count.
    /// </summary>
    public void BoardRedrawn()
    {
        lock (_lock)
            for (var i = 0; i < Kinds.Length; i++)
            {
                if (_longest[i] is not { } value) continue;
                _history[i].Enqueue(value);
                if (_history[i].Count > Kept) _history[i].Dequeue();
                _longest[i] = null;
            }
    }

    /// <summary>Each kind with its times in milliseconds, oldest first.</summary>
    public IReadOnlyList<(string Title, double[] Times)> Read()
    {
        lock (_lock) return Kinds.Select((k, i) => (k.Title, _history[i].ToArray())).ToList();
    }

    public void Dispose() => _listener.Dispose();
}
