using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Whirlkit.Ui;

internal static class Scrolling
{
    /// <summary>
    /// Scrolls as far as the mouse wheel or touchpad says. On its own WPF moves three lines for every report it
    /// gets, however small, and one touchpad swipe sends dozens of small ones, so the page races away.
    /// </summary>
    public static T Calm<T>(T area) where T : FrameworkElement
    {
        const double perUnit = 0.4;
        double? goal = null;
        area.PreviewMouseWheel += (_, e) =>
        {
            if (Viewer(area) is not { } viewer) return;
            e.Handled = true;
            // Several reports can arrive before the page has moved. Count on from where it is going.
            goal = Math.Clamp((goal ?? viewer.VerticalOffset) - e.Delta * perUnit, 0, viewer.ScrollableHeight);
            viewer.ScrollToVerticalOffset(goal.Value);
        };
        area.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => goal = null));
        return area;
    }

    private static ScrollViewer? Viewer(DependencyObject root)
    {
        if (root is ScrollViewer viewer) return viewer;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            if (Viewer(VisualTreeHelper.GetChild(root, index)) is { } found) return found;
        return null;
    }
}
