using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>The panel beside the board: what is loaded and what is selected.</summary>
public partial class MainWindow
{
    private const int PartsShown = 8;

    private sealed record PinEntry(Pin Pin)
    {
        public override string ToString() => $"{Pin.Name ?? Pin.Number,4}  {Pin.Net}";
    }

    private readonly List<(ListBox List, int Rows)> _pinLists = [];

    /// <summary>Gives the pin lists the height the panel has left over.</summary>
    private void FitPinLists()
    {
        if (_pinLists.Count == 0 || InfoScroll.Bounds.Height <= 0) return;
        // Everything in the panel that is not a list keeps its height.
        var other = InfoContent.Bounds.Height - _pinLists.Sum(l => l.List.Bounds.Height);
        var wanted = _pinLists
            .Select(l => l.Rows * (l.List.ContainerFromIndex(0)?.Bounds.Height ?? FontSize * 2.7) + 4)
            .ToList();
        var shares = SpaceShare.Split(InfoScroll.Bounds.Height - other, wanted, least: FontSize * 14);
        for (var n = 0; n < shares.Length; n++)
            // Small differences are left alone, so that setting a height does not go on forever.
            if (Math.Abs(_pinLists[n].List.MaxHeight - shares[n]) > 1) _pinLists[n].List.MaxHeight = shares[n];
    }

    private void ShowInfo()
    {
        SaveRepair();
        InfoContent.Children.Clear();
        _pinLists.Clear();
        var board = View.Board;
        BoardSummary.Text = board is null
            ? "No board loaded."
            : $"Pins: {board.Pins.Count}    Parts: {board.Components.Count(c => !c.IsTestPads)}\n" +
              $"Nets: {board.Nets.Count}\n" +
              $"Size: {board.Bounds.Width * 0.0254:0.0} x {board.Bounds.Height * 0.0254:0.0} mm " +
              $"({board.Bounds.Width / 1000:0.00} x {board.Bounds.Height / 1000:0.00}\")";
        if (board is null || !InfoPanel.IsVisible) return;

        if (board.Traces.Count > 0 || board.Vias.Count > 0 || board.Areas.Count > 0) InfoContent.Children.Add(CopperControls(board));

        if (_tab?.Comparison is { } comparison) InfoContent.Children.Add(ComparisonPanel(comparison));

        var parts = View.SelectedParts;
        // A test pad belongs to no part, so the net is shown on its own.
        if (View.SelectedNet is { } net) InfoContent.Children.Add(NetInfo(board, net));
        if (parts.Count == 0)
        {
            if (View.SelectedNet is not null) return;
            InfoContent.Children.Add(new TextBlock { Text = "Nothing selected.", Opacity = 0.6 });
            return;
        }
        InfoContent.Children.Add(new TextBlock { Text = parts.Count == 1 ? "1 part selected" : $"{parts.Count} parts selected" });
        if (parts.Count > 1)
        {
            var copyAll = new Button { Content = "Copy All" };
            ToolTip.SetTip(copyAll, "Copy every selected part and its pins");
            copyAll.Click += (_, _) => Copy(View.SelectedParts);
            InfoContent.Children.Add(copyAll);
        }
        // The one picked last comes first.
        foreach (var part in parts.Reverse().Take(PartsShown))
            InfoContent.Children.Add(PartInfo(part));
        if (parts.Count > PartsShown)
            InfoContent.Children.Add(new TextBlock { Text = $"and {parts.Count - PartsShown} more", Opacity = 0.6 });
    }

    private bool _copperOpen = true;
    /// <summary>The side the layer boxes were filled in for.</summary>
    private (bool Bottom, bool Both) _copperSide;

    /// <summary>Switches for traces, vias and each copper layer.</summary>
    private Expander CopperControls(Board board)
    {
        var stack = new StackPanel();
        CheckBox Add(object content, bool on, Action<bool> set)
        {
            var box = new CheckBox { Content = content, IsChecked = on, MinHeight = 24 };
            box.IsCheckedChanged += (_, _) => set(box.IsChecked == true);
            stack.Children.Add(box);
            return box;
        }
        void Save()
        {
            if (SaveSettings() is { } error) Info.Text = error;
        }

        if (board.Traces.Count > 0)
            Add("Traces", View.ShowTraces, on => { View.ShowTraces = _settings.ShowTraces = on; Save(); });
        if (board.Areas.Count > 0)
            Add("Planes and pours", View.ShowAreas, on => { View.ShowAreas = _settings.ShowAreas = on; Save(); });
        if (board.Vias.Count > 0)
            Add($"Vias ({board.Vias.Count})", View.ShowVias, on => { View.ShowVias = _settings.ShowVias = on; Save(); });
        if (board.Layers.Count > 0)
        {
            var presets = new WrapPanel();
            void Preset(string text, string tip, bool? on)
            {
                var button = new Button { Content = text, Margin = new Avalonia.Thickness(0, 4, 4, 4) };
                ToolTip.SetTip(button, tip);
                button.Click += (_, _) =>
                {
                    View.SetAllLayers(on);
                    // Posted, because this rebuilds the panel the button is in.
                    Avalonia.Threading.Dispatcher.UIThread.Post(ShowInfo);
                };
                presets.Children.Add(button);
            }
            Preset("All layers", "Show every layer", true);
            Preset("None", "Hide every layer", false);
            Preset("This side", "The outer layer of the side being viewed", null);
            stack.Children.Add(presets);
        }
        _copperSide = (View.BottomSide, View.BothSides || View.SideBySide);
        for (var i = 0; i < board.Layers.Count; i++)
        {
            var layer = i;
            var name = new TextBlock
            {
                Text = board.Layers[layer].Name,
                Foreground = new SolidColorBrush(Color.FromRgb(View.LayerColor(layer).R, View.LayerColor(layer).G,
                    View.LayerColor(layer).B)),
            };
            Add(name, View.LayerOn(layer), on => View.SetLayer(layer, on));
        }

        var expander = new Expander
        {
            Header = "Copper",
            Content = stack,
            IsExpanded = _copperOpen,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
        };
        expander.PropertyChanged += (_, e) =>
        {
            if (e.Property == Expander.IsExpandedProperty) _copperOpen = expander.IsExpanded;
        };
        return expander;
    }

    private sealed record NetEntry(Pin Pin, string Label)
    {
        public override string ToString() => Label;
    }

    private StackPanel NetInfo(Board board, string net)
    {
        var pins = board.NetPins(net).Select(p => new NetEntry(p.Pin, p.Label)).ToList();
        var list = new ListBox
        {
            ItemsSource = pins,
            SelectedItem = pins.FirstOrDefault(e => e.Pin == View.SelectedPin),
            MaxHeight = FontSize * 14, // until the panel has been measured
            FontSize = 12,
            Background = Brushes.Transparent,
        };
        list.Classes.Add("pins");
        list.SelectionChanged += (_, _) =>
        {
            // Posted, because showing the pin rebuilds this very list.
            if (list.SelectedItem is NetEntry entry && entry.Pin != View.SelectedPin)
                Avalonia.Threading.Dispatcher.UIThread.Post(() => View.ShowPin(entry.Pin));
        };

        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(Copyable(net));
        stack.Children.Add(new TextBlock { Text = $"Net, {Pins(pins.Count)}", FontSize = 12 });
        if (_settings.PanelReadings) stack.Children.Add(ReadingBoxes(net));
        if (board.SeriesLinks(net) is { Count: > 0 } links) stack.Children.Add(SeriesInfo(links));
        var frame = new Border { Child = list };
        frame.Classes.Add("pins");
        stack.Children.Add(frame);
        _pinLists.Add((list, pins.Count));
        return stack;
    }

    private const int LinksShown = 8;

    /// <summary>The nets one resistor, coil or fuse away, as suggestions of where this one goes on.</summary>
    private StackPanel SeriesInfo(IReadOnlyList<SeriesLink> links)
    {
        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(new TextBlock { Text = "May continue as (guessed from part names):", FontSize = 12, Opacity = 0.6, TextWrapping = TextWrapping.Wrap });
        var nets = links.GroupBy(l => l.Net, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var group in nets.Take(LinksShown))
        {
            var name = group.Key;
            var through = string.Join(", ", group.Select(l => l.Through.Name).Take(3)) + (group.Count() > 3 ? ", …" : "");
            var button = new Button
            {
                // A text block, as a plain string would lose the first underscore to a shortcut key.
                Content = new TextBlock { Text = $"{name}  via {through}", TextWrapping = TextWrapping.Wrap, FontStyle = FontStyle.Italic },
                FontSize = 12,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            };
            // Posted, because showing the net rebuilds the panel this button is in.
            button.Click += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => View.FindNet(name));
            stack.Children.Add(button);
        }
        if (nets.Count > LinksShown)
            stack.Children.Add(new TextBlock { Text = $"and {nets.Count - LinksShown} more", FontSize = 12, Opacity = 0.6 });
        return stack;
    }

    private StackPanel PartInfo(Component part)
    {
        var buttons = new WrapPanel();
        Button Add(string text, string tip, Action click)
        {
            var button = new Button { Content = text, Margin = new Avalonia.Thickness(0, 0, 4, 4) };
            ToolTip.SetTip(button, tip);
            button.Click += (_, _) => click();
            buttons.Children.Add(button);
            return button;
        }
        Add("Go to", "Show only this part", () => View.ShowPart(part));
        Add("Copy", "Copy the part and its pins", () => Copy([part]));
        Add("PDF", "Find in the PDF", () => PdfSearch(part.Name));

        var pins = part.Pins.Select(p => new PinEntry(p)).ToList();
        var list = new ListBox
        {
            ItemsSource = pins,
            SelectedItem = pins.FirstOrDefault(e => e.Pin == View.SelectedPin),
            MaxHeight = FontSize * 14, // until the panel has been measured
            FontSize = 12,
            Background = Brushes.Transparent,
        };
        list.Classes.Add("pins");
        list.SelectionChanged += (_, _) =>
        {
            // Posted, because showing the pin rebuilds this very list.
            if (list.SelectedItem is PinEntry entry && entry.Pin != View.SelectedPin)
                Avalonia.Threading.Dispatcher.UIThread.Post(() => View.ShowPin(entry.Pin));
        };

        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(Copyable(part.Name));
        stack.Children.Add(new TextBlock { Text = Pins(part.Pins.Count), FontSize = 12 });
        if (part.Part.ManufacturerCode is { Length: > 0 } code)
            stack.Children.Add(new SelectableTextBlock { Text = code, TextWrapping = TextWrapping.Wrap, FontSize = 12 });
        stack.Children.Add(buttons);
        if (_settings.PanelMarks) stack.Children.Add(MarkBox(part.Name));
        var frame = new Border { Child = list };
        frame.Classes.Add("pins");
        stack.Children.Add(frame);
        _pinLists.Add((list, pins.Count));
        return stack;
    }

    /// <summary>A name that can be selected with the mouse, then copied with Ctrl+C or the right-click menu.</summary>
    private static SelectableTextBlock Copyable(string text)
    {
        var block = new SelectableTextBlock
        {
            Text = text,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        };
        var copy = new MenuItem { Header = "Copy" };
        copy.Click += (_, _) =>
        {
            // Without a selection the whole name is taken.
            if (string.IsNullOrEmpty(block.SelectedText)) block.SelectAll();
            block.Copy();
        };
        block.ContextFlyout = new MenuFlyout { Items = { copy } };
        return block;
    }

    private async void Copy(IReadOnlyList<Component> parts)
    {
        // In the order they were picked, each as its name and code followed by its pins.
        var lines = parts.SelectMany(part => part.Pins
            .Select(p => $"{p.Name ?? p.Number} {p.Net}")
            .Prepend($"{part.Name} {part.Part.ManufacturerCode}".TrimEnd())).ToList();
        var copied = parts.Count == 1 ? parts[0].Name : $"{parts.Count} parts";
        try
        {
            if (Clipboard is { } clipboard) await clipboard.SetTextAsync(string.Join(Environment.NewLine, lines));
            Info.Text = $"Copied {copied}.";
        }
        catch (Exception e) // another program can hold the clipboard
        {
            Info.Text = $"Could not copy: {e.Message}";
        }
    }
}
