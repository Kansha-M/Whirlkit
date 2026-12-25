using System.Windows;
using System.Windows.Controls;
using Whirlkit.Core;

namespace Whirlkit.Ui;

/// <summary>Renames many files, showing every new name before anything happens.</summary>
internal sealed class RenameWindow : AppWindow
{
    private readonly IReadOnlyList<string> _files;
    private readonly TextBox _pattern = new() { Text = "{name}" };
    private readonly TextBox _find = new();
    private readonly TextBox _replace = new();
    private readonly TextBox _start = new() { Text = "1", Width = 80, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly StackPanel _preview = new();
    private readonly TextBlock _status;
    private readonly Button _go;
    private IReadOnlyList<RenameStep> _plan = [];

    public RenameWindow(IReadOnlyList<string> files, Action<IReadOnlyList<RenameStep>> apply) : base("Rename files", 620)
    {
        _files = files;
        _status = Note("");
        _status.Margin = new Thickness(0, 10, 0, 12);
        _go = Button("Rename", () => { Close(); apply(_plan); }, primary: true);
        _go.HorizontalAlignment = HorizontalAlignment.Left;

        var insert = Row(
            Insert("Old name", "{name}"), Insert("Number", "{n}"), Insert("Date", "{date}"));
        insert.Margin = new Thickness(0, -4, 0, 12);

        var replace = new Grid { ColumnDefinitions = { new(), new() { Width = new GridLength(12) }, new() } };
        var find = Field("Find in the old name", _find);
        var with = Field("Replace with", _replace);
        Grid.SetColumn(with, 2);
        replace.Children.Add(find);
        replace.Children.Add(with);

        foreach (var box in new[] { _pattern, _find, _replace, _start }) box.TextChanged += (_, _) => Update();

        Page = new Border
        {
            Padding = new Thickness(24, 20, 24, 22),
            Child = Column(
                Field("New name", _pattern), insert, replace, Field("Numbers start at", _start),
                new Border
                {
                    Background = Theme.BladeOff, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 4, 8),
                    Child = Scrolling.Calm(new ScrollViewer { Content = _preview, Height = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }),
                },
                _status, _go),
        };
        Loaded += (_, _) => { _pattern.Focus(); _pattern.SelectAll(); };
        Update();
    }

    private Button Insert(string label, string token)
    {
        var button = Button(label, () =>
        {
            _pattern.SelectedText = token;
            _pattern.CaretIndex = _pattern.SelectionStart + token.Length;
            _pattern.Focus();
        });
        button.MinWidth = 0;
        return button;
    }

    private void Update()
    {
        var start = int.TryParse(_start.Text, out var number) && number is >= 0 and < 1_000_000 ? number : 1;
        _plan = Renamer.Plan(_files, new RenameRules(_pattern.Text, _find.Text, _replace.Text, start));

        // Hundreds of rows would make typing slow. The first ones and every problem are what matters.
        const int shown = 100;
        _preview.Children.Clear();
        foreach (var step in _plan.OrderBy(step => step.Problem is null).Take(shown)) _preview.Children.Add(Line(step));
        if (_plan.Count > shown) _preview.Children.Add(Note($"and {_plan.Count - shown} more"));

        var changes = _plan.Count(step => step.Changes);
        var problems = _plan.Count(step => step.Problem is not null);
        _status.Text = problems > 0 ? $"{WheelMenu.Count(problems, "name")} will not work. Fix them to continue."
            : changes == 0 ? "Type a new name above. Nothing changes until you press Rename."
            : $"{WheelMenu.Count(changes, "file")} will get a new name.";
        _status.Foreground = problems > 0 ? Theme.Danger : Theme.TextSoft;
        _go.IsEnabled = problems == 0 && changes > 0;
    }

    private static Grid Line(RenameStep step)
    {
        var grid = new Grid { ColumnDefinitions = { new(), new() { Width = new GridLength(30) }, new() }, Margin = new Thickness(0, 2, 8, 2) };
        Add(Path.GetFileName(step.From), Theme.TextSoft, 0);
        Add("→", Theme.TextOff, 1);
        Add(step.Problem ?? Path.GetFileName(step.To), step.Problem is null ? Theme.Text : Theme.Danger, 2);
        return grid;

        void Add(string text, System.Windows.Media.Brush colour, int column)
        {
            var block = new TextBlock { Text = text, Foreground = colour, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = text };
            Grid.SetColumn(block, column);
            grid.Children.Add(block);
        }
    }
}
