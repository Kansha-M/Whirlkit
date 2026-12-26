using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Whirlkit.Core;

namespace Whirlkit.Ui;

/// <summary>Asks how small a photo has to be.</summary>
internal sealed class LimitWindow : AppWindow
{
    private static readonly string[] Common = ["50 KB", "100 KB", "200 KB", "500 KB", "1 MB", "2 MB"];
    private readonly TextBox _size;
    private readonly Button _go;

    public LimitWindow(int photos, string lastUsed, Action<long, string> chosen) : base("Size limit", 430)
    {
        _size = new TextBox { Text = lastUsed, FontSize = 16 };
        _go = Button($"Compress {WheelMenu.Count(photos, "photo")}", () =>
        {
            if (ByteSize.Parse(_size.Text ?? "") is not { } bytes) return;
            Close();
            chosen(bytes, _size.Text!.Trim());
        }, primary: true);
        _go.HorizontalAlignment = HorizontalAlignment.Left;
        _size.TextChanged += (_, _) => Check();

        var common = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
        foreach (var text in Common)
        {
            var pick = Button(text, () => { _size.Text = text; _size.Focus(); });
            pick.MinWidth = 0;
            pick.Margin = new Thickness(0, 0, 6, 6);
            common.Children.Add(pick);
        }

        Page = new Border
        {
            Padding = new Thickness(24, 20, 24, 22),
            Child = Column(
                Field("Each photo should be under", _size),
                common,
                _go,
                Note("Camera details such as the date and place are left out. Your original photo stays as it is.")),
        };
        Opened += (_, _) => { _size.Focus(); _size.SelectAll(); };
        Check();
    }

    private void Check() => _go.IsEnabled = ByteSize.Parse(_size.Text ?? "") is not null;
}
