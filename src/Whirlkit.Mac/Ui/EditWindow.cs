using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Whirlkit.Core;
using Whirlkit.Photo;

namespace Whirlkit.Ui;

/// <summary>Crops, turns and draws on one photo. Saving always makes a new file.</summary>
internal sealed class EditWindow : AppWindow
{
    private static readonly Color[] Colours =
        [Color.FromRgb(0xE5, 0x32, 0x2A), Color.FromRgb(0xFF, 0xC2, 0x1A), Color.FromRgb(0x23, 0xA4, 0x55), Color.FromRgb(0x1E, 0x7B, 0xE0), Colors.White, Color.FromRgb(0x1A, 0x1A, 0x1A)];

    private static readonly (string Label, double Size)[] Sizes = [("Thin", 0.004), ("Medium", 0.008), ("Thick", 0.015)];

    private static readonly (string Label, double? Ratio)[] Shapes =
        [("Any shape", null), ("Square", 1), ("4 : 3", 4 / 3.0), ("16 : 9", 16 / 9.0), ("Passport photo", 35 / 45.0)];

    private readonly Pixels _original;
    private readonly List<EditStep> _steps = [];
    private readonly PhotoSurface _surface = new();
    private readonly Canvas _above = new();
    private readonly ContentControl _choices = new() { Focusable = false, MinHeight = 40, Margin = new Thickness(0, 10) };
    private readonly TextBlock _size;
    private readonly Dictionary<EditTool, Button> _tools = [];
    private readonly Button _undo;
    private readonly Button _save;
    private TextBox? _writing;
    private bool _saved;

    /// <param name="save">Gets the finished photo. The window has closed by then.</param>
    public EditWindow(string name, Pixels photo, Action<Pixels> save) : base($"Edit {name}", 1040)
    {
        _original = photo;
        _surface.Photo = photo;
        _surface.Colour = Colours[0];
        _surface.LineSize = Sizes[1].Size;
        SizeToContent = SizeToContent.Manual;
        CanResize = true;
        Height = Math.Min(800, (Screens.Primary?.WorkingArea.Height ?? 900) - 40);
        MinWidth = 820;
        MinHeight = 520;

        _undo = ToolButton("Undo", Sign.Undo, UndoLast);
        var bar = Row(
            Tool(EditTool.Crop, "Crop", Sign.Crop),
            ToolButton("Turn left", Sign.TurnLeft, () => Do(new EditStep.Turn(false))),
            ToolButton("Turn right", Sign.TurnRight, () => Do(new EditStep.Turn(true))),
            ToolButton("Mirror", Sign.Mirror, () => Do(new EditStep.Flip())),
            Divider(),
            Tool(EditTool.Arrow, "Arrow", Sign.Arrow),
            Tool(EditTool.Box, "Box", Sign.Square),
            Tool(EditTool.Pen, "Pen", Sign.Pen),
            Tool(EditTool.Text, "Text", Sign.Text),
            Divider(),
            _undo);

        _size = Note("");
        _size.VerticalAlignment = VerticalAlignment.Center;
        var note = Note("Your original photo stays as it is.");
        note.VerticalAlignment = VerticalAlignment.Center;
        note.Margin = new Thickness(8, 0, 0, 0);
        _save = Button("Save as a new file", () =>
        {
            FinishText();
            // Someone who set a crop frame and presses Save means the cropped photo.
            Cut();
            _saved = true;
            Close();
            save(_surface.Photo);
        }, primary: true);
        // Return ends a text on the photo. It must never save and close as well.
        _save.IsDefault = false;
        DockPanel.SetDock(_size, Dock.Right);
        var bottom = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false, Children = { _size, _save, note } };

        DockPanel.SetDock(bar, Dock.Top);
        DockPanel.SetDock(_choices, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        Page = new DockPanel
        {
            Margin = new Thickness(20, 14, 20, 18),
            Children = { bar, _choices, bottom, new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = new Panel { Children = { _surface, _above } } } },
        };

        _surface.Drawn += mark => Do(new EditStep.Add(mark));
        _surface.TextWanted += Write;
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Z || e.KeyModifiers != KeyModifiers.Meta || _writing is not null) return;
            e.Handled = true;
            UndoLast();
        }, RoutingStrategies.Tunnel);
        Closing += async (_, e) =>
        {
            if (_saved || _steps.Count == 0) return;
            e.Cancel = true;
            if (!await AskWindow.ShowAsync(this, "Leave without saving what you changed?", "Leave", "Keep editing")) return;
            _saved = true;
            Close();
        };
        Pick(EditTool.None);
    }

    /// <summary>First out of what is being done, and only then out of the window.</summary>
    protected override void OnEscape()
    {
        if (_writing is not null) CloseText();
        else if (_surface.Tool != EditTool.None) Pick(EditTool.None);
        else Close();
    }

    /// <summary>For tests: closing then no longer asks.</summary>
    internal void Saved() => _saved = true;

    /// <summary>Does a step and shows the result.</summary>
    internal void Do(EditStep step)
    {
        FinishText();
        _steps.Add(step);
        _surface.Photo = step.Apply(_surface.Photo);
        if (step is EditStep.Crop) Pick(EditTool.None);
        Refreshed();
    }

    internal void Pick(EditTool tool)
    {
        FinishText();
        // Clicking a tool again puts it away.
        tool = tool == _surface.Tool ? EditTool.None : tool;
        _surface.Tool = tool;
        foreach (var (each, button) in _tools) button.Classes.Set("accent", each == tool);
        _choices.Content = tool switch
        {
            EditTool.None => Quiet("Pick what you want to do."),
            EditTool.Crop => CropChoices(),
            _ => DrawChoices(tool),
        };
        Refreshed();
    }

    private void UndoLast()
    {
        CloseText();
        if (_steps.Count == 0) return;
        _steps.RemoveAt(_steps.Count - 1);
        _surface.Photo = EditStep.Apply(_original, _steps);
        Refreshed();
    }

    private void Refreshed()
    {
        _undo.IsEnabled = _steps.Count > 0;
        _save.IsEnabled = _steps.Count > 0 || _surface.Tool == EditTool.Crop;
        _size.Text = $"{_surface.Photo.Width} × {_surface.Photo.Height} pixels";
    }

    private StackPanel CropChoices()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (label, ratio) in Shapes)
        {
            var shape = new RadioButton { Content = label, GroupName = "shape", IsChecked = ratio is null, MinWidth = 0, Margin = new Thickness(0, 0, 18, 0) };
            shape.IsCheckedChanged += (_, _) => { if (shape.IsChecked == true) _surface.SetRatio(ratio); };
            row.Children.Add(shape);
        }

        row.Children.Add(Button("Crop", () => { if (!Cut()) Pick(EditTool.None); }, primary: true));
        return row;
    }

    /// <summary>Crops to the frame. Returns false if there is none, or it is still around the whole photo.</summary>
    private bool Cut()
    {
        if (_surface.Frame is not { IsWhole: false } frame) return false;
        var (width, height) = ((double)_surface.Photo.Width, (double)_surface.Photo.Height);
        Do(new EditStep.Crop(new Rect(frame.Left / width, frame.Top / height, (frame.Right - frame.Left) / width, (frame.Bottom - frame.Top) / height)));
        return true;
    }

    private StackPanel DrawChoices(EditTool tool)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var rings = new List<(Border Ring, Color Colour)>();
        foreach (var colour in Colours)
        {
            var dot = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Paint.Solid(colour), BorderBrush = Paint.TextOff, BorderThickness = new Thickness(1) };
            var ring = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), BorderThickness = new Thickness(2), Child = dot, Cursor = new Cursor(StandardCursorType.Hand), Background = Brushes.Transparent, Margin = new Thickness(0, 0, 2, 0) };
            ring.PointerReleased += (_, _) => { _surface.Colour = colour; if (_writing is not null) _writing.Foreground = Paint.Solid(colour); Rings(); };
            rings.Add((ring, colour));
            row.Children.Add(ring);
        }

        void Rings()
        {
            foreach (var (ring, colour) in rings) ring.BorderBrush = colour == _surface.Colour ? Paint.Text : Brushes.Transparent;
        }

        Rings();
        var first = true;
        foreach (var (label, size) in Sizes)
        {
            var name = tool == EditTool.Text ? label switch { "Thin" => "Small", "Thick" => "Large", _ => label } : label;
            var pick = new RadioButton { Content = name, GroupName = "size", IsChecked = size == _surface.LineSize, MinWidth = 0, Margin = new Thickness(first ? 18 : 0, 0, 18, 0) };
            pick.IsCheckedChanged += (_, _) => { if (pick.IsChecked == true) _surface.LineSize = size; };
            row.Children.Add(pick);
            first = false;
        }

        row.Children.Add(Quiet(tool switch
        {
            EditTool.Arrow => "Drag towards the thing to point at.",
            EditTool.Box => "Drag around something.",
            EditTool.Pen => "Drag to draw.",
            _ => "Click where the text should start.",
        }));
        return row;
    }

    private static TextBlock Quiet(string text) => new() { Text = text, FontSize = 13, Foreground = Paint.TextSoft, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Lets the user type right on the photo.</summary>
    private void Write(Point onPhoto, Point here)
    {
        FinishText();
        var area = _surface.Area;
        var height = Math.Max(10, _surface.LineSize * Math.Max(area.Width, area.Height) * Mark.TextHeight);
        var box = new TextBox
        {
            Tag = onPhoto, FontSize = height, FontWeight = FontWeight.Bold, FontFamily = Paint.Font, Foreground = Paint.Solid(_surface.Colour), CaretBrush = Paint.Solid(_surface.Colour),
            MinWidth = 80, MinHeight = 0,
            // Without the usual frame and padding, so the letters stand exactly where they will be drawn.
            Template = new FuncControlTemplate<TextBox>((owner, scope) =>
            {
                var words = new TextPresenter
                {
                    Name = "PART_TextPresenter",
                    [!TextPresenter.TextProperty] = owner[!TextBox.TextProperty],
                    [!TextPresenter.CaretIndexProperty] = owner[!TextBox.CaretIndexProperty],
                    [!TextPresenter.SelectionStartProperty] = owner[!TextBox.SelectionStartProperty],
                    [!TextPresenter.SelectionEndProperty] = owner[!TextBox.SelectionEndProperty],
                    [!TextPresenter.CaretBrushProperty] = owner[!TextBox.CaretBrushProperty],
                };
                words.RegisterInNameScope(scope);
                return new Border { Background = Paint.Solid(Color.FromArgb(60, 128, 128, 128)), Child = words };
            }),
        };
        _writing = box;
        Canvas.SetLeft(box, here.X);
        Canvas.SetTop(box, here.Y);
        box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            FinishText();
        }, RoutingStrategies.Tunnel);
        _above.Children.Add(box);
        Dispatcher.UIThread.Post(() => box.Focus());
    }

    private void FinishText()
    {
        if (_writing is not { } box) return;
        CloseText();
        if (box.Text?.Trim() is { Length: > 0 } text)
            Do(new EditStep.Add(new Mark(MarkKind.Text, [(Point)box.Tag!], ((ISolidColorBrush)box.Foreground!).Color, _surface.LineSize, text)));
    }

    private void CloseText()
    {
        _above.Children.Clear();
        _writing = null;
    }

    private Button Tool(EditTool tool, string label, Sign icon)
    {
        var button = ToolButton(label, icon, () => Pick(tool));
        _tools[tool] = button;
        return button;
    }

    private static Button ToolButton(string label, Sign icon, Action click)
    {
        var sign = new IconView(icon, 21) { HorizontalAlignment = HorizontalAlignment.Center };
        var words = new TextBlock { Text = label, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
        var button = Button("", click);
        button.Content = Column(sign, words);
        button.MinWidth = 74;
        button.Padding = new Thickness(6, 8);
        button.Margin = new Thickness(0, 0, 6, 0);
        // The icon follows the words, whose colour changes when the tool is picked or cannot be used.
        sign[!IconView.InkProperty] = words[!TextBlock.ForegroundProperty];
        AutomationProperties.SetName(button, label);
        return button;
    }

    private static Border Divider() => new() { Width = 1, Background = Paint.Blade, Margin = new Thickness(8, 6, 14, 6) };
}
