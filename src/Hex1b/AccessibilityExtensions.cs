using Hex1b.Widgets;

namespace Hex1b;

/// <summary>
/// Extension methods for describing widgets to screen readers.
/// </summary>
public static class AccessibilityExtensions
{
    /// <summary>
    /// Sets what screen readers call this widget.
    /// </summary>
    /// <remarks>
    /// Buttons, checkboxes, links and form fields are called what their text says. Sliders, text boxes, lists, trees and
    /// tables don't show a name of their own, so give them one here. Use the words on the screen next to the widget
    /// if there are any.
    /// </remarks>
    /// <typeparam name="TWidget">The widget type.</typeparam>
    /// <param name="widget">The widget to name.</param>
    /// <param name="name">The name, such as "Volume".</param>
    /// <returns>A copy of the widget with the name set.</returns>
    public static TWidget AccessibleName<TWidget>(this TWidget widget, string name)
        where TWidget : Hex1bWidget
        => (TWidget)widget with { AccessibleName = name };
}
