using Hex1b.Input;
using Hex1b.Layout;

namespace Hex1b.Accessibility;

/// <summary>
/// What <see cref="AccessibilityTreeBuilder"/> needs to know about a table, whatever the type of its rows.
/// </summary>
internal interface IAccessibleTable
{
    /// <summary>The number of rows, including rows that are scrolled out of view or not loaded.</summary>
    int Count { get; }

    /// <summary>The index of the first row in view.</summary>
    int First { get; }

    /// <summary>The number of rows that fit in view.</summary>
    int Visible { get; }

    /// <summary>The largest value that <see cref="First"/> can have.</summary>
    int MaxFirst { get; }

    bool IsScrollable { get; }

    /// <summary>Whether rows have checkboxes.</summary>
    bool CanSelect { get; }

    bool CanActivate { get; }

    Rect HeaderBounds { get; }

    Rect FooterBounds { get; }

    IReadOnlyList<string> Header { get; }

    IReadOnlyList<string> Footer { get; }

    /// <summary>Returns the texts of a row's cells, or <see langword="null"/> while the row is loading.</summary>
    IReadOnlyList<string>? Row(int index);

    bool IsFocused(int index);

    bool IsSelected(int index);

    Rect RowBounds(int index);

    Task FocusRowAsync(int index);

    /// <summary>Activates the focused row, as Enter does.</summary>
    Task ActivateAsync(InputBindingActionContext context);

    /// <summary>Ticks or unticks the focused row, as Space does.</summary>
    Task ToggleAsync(InputBindingActionContext context);

    void ScrollTo(int first);
}
