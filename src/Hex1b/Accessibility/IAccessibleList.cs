using Hex1b.Input;
using Hex1b.Layout;

namespace Hex1b.Accessibility;

/// <summary>
/// What the accessibility tree needs to know about a list, whatever the type of its items.
/// </summary>
internal interface IAccessibleList
{
    int Count { get; }

    int First { get; }

    int Visible { get; }

    int Current { get; }

    bool MultiSelect { get; }

    bool IsChecked(int index);

    string Label(int index);

    string Key(int index);

    Rect RowBounds(int index);

    Task ChooseAsync(int index, InputBindingActionContext context);
}
