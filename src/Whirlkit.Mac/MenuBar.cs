using Avalonia.Controls;
using Avalonia.Platform;

namespace Whirlkit;

/// <summary>Whirlkit's icon at the top of the screen, and the menu under it.</summary>
internal sealed class MenuBar : IDisposable
{
    private readonly TrayIcon _icon;
    private readonly NativeMenuItem _undo;
    private readonly NativeMenuItem _shortcut = new() { IsEnabled = false };

    public MenuBar(Action chooseFiles, Action history, Action settings, Action help, Func<bool> canUndo, Action undo, Action quit)
    {
        _undo = Item("Undo last change", undo);
        var menu = new NativeMenu
        {
            _shortcut, new NativeMenuItemSeparator(),
            Item("Choose files…", chooseFiles), Item("Clipboard", history), _undo, new NativeMenuItemSeparator(),
            Item("Settings", settings), Item("Help", help), new NativeMenuItemSeparator(),
            Item("Quit Whirlkit", quit),
        };
        menu.Opening += (_, _) => _undo.IsEnabled = canUndo();
        _undo.IsEnabled = false;
        _icon = new TrayIcon { Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Whirlkit/Assets/menubar.png"))), ToolTipText = "Whirlkit", Menu = menu };
        // Black in a light menu bar, white in a dark one.
        MacOSProperties.SetIsTemplateIcon(_icon, true);
        TrayIcon.SetIcons(Avalonia.Application.Current!, [_icon]);
    }

    public string Shortcut
    {
        set => _shortcut.Header = value.Length > 0 ? $"Open the wheel: {value}" : "No shortcut";
    }

    public void Dispose() => _icon.Dispose();

    private static NativeMenuItem Item(string text, Action click)
    {
        var item = new NativeMenuItem(text);
        item.Click += (_, _) => click();
        return item;
    }
}
