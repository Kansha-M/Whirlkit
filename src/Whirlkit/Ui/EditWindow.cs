using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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

    private readonly BitmapSource _original;
    private readonly List<EditStep> _steps = [];
    private readonly PhotoSurface _surface = new();
    private readonly Canvas _above = new();
    private readonly ContentControl _choices = new() { Focusable = false, MinHeight = 40, Margin = new Thickness(0, 10, 0, 10) };
    private readonly TextBlock _size;
    private readonly Dictionary<EditTool, Button> _tools = [];
    private readonly Button _undo;
    private readonly Button _save;
    private TextBox? _writing;
    private bool _saved;

    /// <param name="save">Gets the finished photo. The window has closed by then.</param>
    public EditWindow(string name, BitmapSource photo, Action<BitmapSource> save) : base($"Edit {name}", 1040)
    {
        _original = photo;
        _surface.Photo = photo;
        _surface.Colour = Colours[0];
        _surface.LineSize = Sizes[1].Size;
        SizeToContent = SizeToContent.Manual;
        ResizeMode = ResizeMode.CanResize;
        Height = Math.Min(800, SystemParameters.WorkArea.Height - 20);
        MinWidth = 820;
        MinHeight = 520;

        _undo = ToolButton("Undo", "\uE7A7", UndoLast);
        var bar = Row(
            Tool(EditTool.Crop, "Crop", "\uE7A8"),
            ToolButton("Turn left", "\uE7AD", () => Do(new EditStep.Turn(false)), mirrored: true),
            ToolButton("Turn right", "\uE7AD", () => Do(new EditStep.Turn(true))),
            ToolButton("Mirror", "\uE8AB", () => Do(new EditStep.Flip())),
            Divider(),
            Tool(EditTool.Arrow, "Arrow", "\uE72A"),
            Tool(EditTool.Box, "Box", "\uE739"),
            Tool(EditTool.Pen, "Pen", "\uE76D"),
            Tool(EditTool.Text, "Text", "\uE8D2"),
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
        // Enter ends a text on the photo. It must never save and close as well.
        _save.IsDefault = false;
        var bottom = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
        DockPanel.SetDock(_size, Dock.Right);
        bottom.Children.Add(_size);
        bottom.Children.Add(_save);
        bottom.Children.Add(note);

        var page = new DockPanel { Margin = new Thickness(20, 14, 20, 18) };
        DockPanel.SetDock(bar, Dock.Top);
        DockPanel.SetDock(_choices, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        page.Children.Add(bar);
        page.Children.Add(_choices);
        page.Children.Add(bottom);
        page.Children.Add(new Border { CornerRadius = new CornerRadius(8), Child = new Grid { Children = { _surface, _above } } });
        Page = page;

        _surface.Drawn += mark => Do(new EditStep.Add(mark));
        _surface.TextWanted += Write;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Z || Keyboard.Modifiers != ModifierKeys.Control || _writing is not null) return;
            e.Handled = true;
            UndoLast();
        };
        Closing += (_, e) =>
        {
            if (_saved || _steps.Count == 0) return;
            e.Cancel = MessageBox.Show(this, "Leave without saving what you changed?", "Whirlkit", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes;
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
        foreach (var (each, button) in _tools) Paint(button, each == tool);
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
        _undo.Opacity = _undo.IsEnabled ? 1 : 0.4;
        _size.Text = $"{_surface.Photo.PixelWidth} × {_surface.Photo.PixelHeight} pixels";
    }

    private StackPanel CropChoices()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (label, ratio) in Shapes)
        {
            var shape = new RadioButton { Content = label, GroupName = "shape", IsChecked = ratio is null, MinWidth = 0, Margin = new Thickness(0, 0, 18, 0) };
            shape.Checked += (_, _) => _surface.SetRatio(ratio);
            row.Children.Add(shape);
        }

        row.Children.Add(Button("Crop", () => { if (!Cut()) Pick(EditTool.None); }, primary: true));
        return row;
    }

    /// <summary>Crops to the frame. Returns false if there is none, or it is still around the whole photo.</summary>
    private bool Cut()
    {
        if (_surface.Frame is not { IsWhole: false } frame) return false;
        var (width, height) = ((double)_surface.Photo.PixelWidth, (double)_surface.Photo.PixelHeight);
        Do(new EditStep.Crop(new Rect(frame.Left / width, frame.Top / height, (frame.Right - frame.Left) / width, (frame.Bottom - frame.Top) / height)));
        return true;
    }

    private StackPanel DrawChoices(EditTool tool)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var colour in Colours)
        {
            var dot = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(colour), BorderBrush = Theme.TextOff, BorderThickness = new Thickness(1) };
            var ring = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), BorderThickness = new Thickness(2), Padding = new Thickness(3), Child = dot, Cursor = Cursors.Hand, Tag = colour, Background = Brushes.Transparent, Margin = new Thickness(0, 0, 2, 0) };
            ring.MouseLeftButtonUp += (_, _) => { _surface.Colour = colour; if (_writing is not null) _writing.Foreground = new SolidColorBrush(colour); Rings(); };
            row.Children.Add(ring);
        }

        void Rings()
        {
            foreach (var ring in row.Children.OfType<Border>()) ring.BorderBrush = (Color)ring.Tag == _surface.Colour ? Theme.Text : Brushes.Transparent;
        }

        Rings();
        var first = true;
        foreach (var (label, size) in Sizes)
        {
            var name = tool == EditTool.Text ? label switch { "Thin" => "Small", "Thick" => "Large", _ => label } : label;
            var pick = new RadioButton { Content = name, GroupName = "size", IsChecked = size == _surface.LineSize, MinWidth = 0, Margin = new Thickness(first ? 18 : 0, 0, 18, 0) };
            pick.Checked += (_, _) => _surface.LineSize = size;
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

    private static TextBlock Quiet(string text) => new() { Text = text, FontSize = 13, Foreground = Theme.TextSoft, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Lets the user type right on the photo.</summary>
    private void Write(Point onPhoto, Point here)
    {
        FinishText();
        var area = _surface.Area;
        var height = Math.Max(10, _surface.LineSize * Math.Max(area.Width, area.Height) * Mark.TextHeight);
        _writing = new TextBox
        {
            Tag = onPhoto, FontSize = height, FontWeight = FontWeights.Bold, FontFamily = Theme.Font, Foreground = new SolidColorBrush(_surface.Colour),
            Background = new SolidColorBrush(Color.FromArgb(60, 128, 128, 128)), BorderThickness = new Thickness(1), Padding = default, MinWidth = 80, MinHeight = 0,
            Template = PlainBox(),
        };
        Canvas.SetLeft(_writing, here.X);
        Canvas.SetTop(_writing, here.Y);
        _writing.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            FinishText();
        };
        _above.Children.Add(_writing);
        var box = _writing;
        Dispatcher.BeginInvoke(() => box.Focus());
    }

    private void FinishText()
    {
        if (_writing is not { } box) return;
        CloseText();
        if (box.Text.Trim().Length > 0) Do(new EditStep.Add(new Mark(MarkKind.Text, [(Point)box.Tag], ((SolidColorBrush)box.Foreground).Color, _surface.LineSize, box.Text.Trim())));
    }

    private void CloseText()
    {
        _above.Children.Clear();
        _writing = null;
    }

    /// <summary>Without the usual frame and padding, so the letters stand exactly where they will be drawn.</summary>
    private static ControlTemplate PlainBox()
    {
        var back = new FrameworkElementFactory(typeof(Border));
        back.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        back.AppendChild(new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost"));
        return new ControlTemplate(typeof(TextBox)) { VisualTree = back };
    }

    private Button Tool(EditTool tool, string label, string glyph)
    {
        var button = ToolButton(label, glyph, () => Pick(tool), turned: tool == EditTool.Arrow);
        _tools[tool] = button;
        return button;
    }

    private static Button ToolButton(string label, string glyph, Action click, bool mirrored = false, bool turned = false)
    {
        var icon = new TextBlock { Text = glyph, FontFamily = Theme.IconFont, FontSize = 19, HorizontalAlignment = HorizontalAlignment.Center, RenderTransformOrigin = new Point(0.5, 0.5) };
        if (mirrored) icon.RenderTransform = new ScaleTransform(-1, 1);
        if (turned) icon.RenderTransform = new RotateTransform(-45);
        var words = new TextBlock { Text = label, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
        var button = Button("", click);
        button.Content = Column(icon, words);
        button.MinWidth = 74;
        button.Padding = new Thickness(6, 8, 6, 8);
        button.Margin = new Thickness(0, 0, 6, 0);
        AutomationProperties.SetName(button, label);
        return button;
    }

    private static void Paint(Button button, bool chosen)
    {
        if (chosen) (button.Background, button.Foreground) = (Theme.Accent, Theme.OnAccent);
        else
        {
            button.ClearValue(BackgroundProperty);
            button.ClearValue(ForegroundProperty);
        }
    }

    private static Border Divider() => new() { Width = 1, Background = Theme.Blade, Margin = new Thickness(8, 6, 14, 6) };
}
