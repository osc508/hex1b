using Hex1b.Composition;
using Hex1b.Input;
using Hex1b.Theming;

namespace Hex1b.Widgets;

/// <summary>
/// Per-instance state for <see cref="SelectionPromptWidget{T}"/>: the current
/// filter text and the highlighted-row index within the filtered view.
/// </summary>
internal sealed class SelectionPromptState
{
    public string Filter = string.Empty;
    public int SelectedIndex = 0;

    /// <summary>
    /// The version of the text box when the arrow keys last moved through the list. While it's still the current one,
    /// the user is in the list, and any typing or caret movement since then has brought them back to the text box.
    /// </summary>
    public long? MovedAt;

    // For the accessibility tree, set by each build.
    public string Label = string.Empty;
    public Func<int, string> ItemLabel = _ => string.Empty;
    public Func<int, Task> Choose = _ => Task.CompletedTask;
}
