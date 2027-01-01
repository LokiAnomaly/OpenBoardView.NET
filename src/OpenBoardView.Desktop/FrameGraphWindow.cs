using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>Graphs of how long drawing the board takes. Opened by clicking the FPS counter.</summary>
internal sealed class FrameGraphWindow : Window
{
    private readonly FrameTimes _times = new();
    private readonly BoardView _view;

    public FrameGraphWindow(BoardView view)
    {
        _view = view;
        Title = "Frame times";
        Width = 440;
        Height = 520;
        MinWidth = 300;
        MinHeight = 300;
        ShowInTaskbar = false;
        var graphs = new Graphs(_times);
        Content = graphs;

        var refresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        refresh.Tick += (_, _) => graphs.InvalidateVisual();
        refresh.Start();
        _view.Redrawn += _times.BoardRedrawn;
        Closed += (_, _) =>
        {
            refresh.Stop();
            _view.Redrawn -= _times.BoardRedrawn;
            _times.Dispose();
        };
    }

    private sealed class Graphs(FrameTimes times) : Control
    {
        private static readonly IBrush Back = new SolidColorBrush(Color.FromRgb(0x1e, 0x1e, 0x1e));
        private static readonly IBrush Label = new SolidColorBrush(Color.FromRgb(0xdd, 0xdd, 0xdd));
        private static readonly IBrush Slow = new SolidColorBrush(Color.FromRgb(0xff, 0x66, 0x55));
        private static readonly IBrush Bar = new SolidColorBrush(Color.FromRgb(0x4a, 0x9e, 0xff));
        private static readonly Pen Limit = new(new SolidColorBrush(Color.FromArgb(0x80, 0xff, 0x66, 0x55)), 1);

        /// <summary>A frame at 60 per second, in milliseconds.</summary>
        private const double Budget = 1000.0 / 60;

        public override void Render(DrawingContext context)
        {
            context.FillRectangle(Back, new Rect(Bounds.Size));
            var all = times.Read();
            var height = Bounds.Height / all.Count;
            for (var i = 0; i < all.Count; i++)
            {
                var (title, values) = all[i];
                var top = i * height;
                context.DrawText(Text(title, Label), new Point(8, top + 4));
                var numbers = values.Length == 0
                    ? Text("no redraws yet", Label)
                    : Text($"last {values[^1]:0.0}   avg {values.Average():0.0}   max {values.Max():0.0} ms",
                        values.Average() > Budget ? Slow : Label);
                context.DrawText(numbers, new Point(8, top + 20));

                var plot = new Rect(8, top + 40, Math.Max(0, Bounds.Width - 16), Math.Max(0, height - 46));
                // The scale holds at least one frame, so that short times look short.
                var scale = plot.Height / Math.Max(Budget, values.Length == 0 ? 0 : values.Max());
                var step = plot.Width / FrameTimes.Kept;
                for (var n = 0; n < values.Length; n++)
                {
                    var bar = values[n] * scale;
                    context.FillRectangle(Bar, new Rect(plot.X + n * step, plot.Bottom - bar, Math.Max(1, step), bar));
                }
                var line = plot.Bottom - Budget * scale;
                context.DrawLine(Limit, new Point(plot.Left, line), new Point(plot.Right, line));
            }
        }

        private static FormattedText Text(string text, IBrush brush) =>
            new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 12, brush);
    }
}
