using System.Runtime.CompilerServices;
using Hex1b.Input;
using Hex1b.Layout;
using Hex1b.Nodes;
using Hex1b.Widgets;
using Osc508;
using Tree = Osc508.Tree;

namespace Hex1b.Accessibility;

/// <summary>
/// Describes the node tree of a frame as an OSC 508 accessibility tree.
/// </summary>
/// <remarks>
/// Nodes that only arrange others, such as stacks, are left out and their children take their place. So are nodes that
/// this class doesn't know, unless they have the focus, which always needs an element to be on.
/// </remarks>
internal sealed partial class AccessibilityTreeBuilder
{
    private const string RootKey = "root";

    // Nodes persist from frame to frame, so a node keeps the key that it got first.
    private readonly ConditionalWeakTable<Hex1bNode, string> _keys = new();
    private int _lastKey;

    private readonly Dictionary<string, Func<ActionRequest, InputBindingActionContext, Task>> _handlers = new();
    private Hex1bNode? _focused;
    private string? _focusKey;
    private Rect _screen;

    internal Tree Build(Hex1bNode? root, Hex1bNode? focused, string name, int width, int height)
    {
        _handlers.Clear();
        _focused = focused;
        _focusKey = null;
        _screen = new Rect(0, 0, width, height);

        var children = new List<Element>();
        if (root is not null)
            Add(root, children);

        // A border around the whole app names the app, so it doesn't need another group around it.
        if (children is [{ Role: Role.Group, Label: not null } only])
            return new Tree(only) { Focus = _focusKey ?? only.Key };
        return new Tree(new Element(Role.Group, RootKey) { Label = name, Children = children })
        {
            Focus = _focusKey ?? RootKey
        };
    }

    /// <summary>
    /// Returns what carries out an action on the element with this key, or <see langword="null"/> if nothing does.
    /// </summary>
    internal Func<ActionRequest, InputBindingActionContext, Task>? HandlerFor(string key)
        => _handlers.GetValueOrDefault(key);

    private void Add(Hex1bNode node, List<Element> elements)
    {
        var first = elements.Count;
        AddNode(node, elements);
        if (node.AccessibleName is { } name && elements.Count > first)
            elements[first].Label = LabelText.OneLine(name);
    }

    private void AddNode(Hex1bNode node, List<Element> elements)
    {
        switch (node)
        {
            case RescueNode { HasError: true } rescue:
                elements.Add(new Element(Role.Alert, Key(rescue)) { Value = LabelText.OneLine(TextIn(rescue)) });
                AddChildren(rescue, elements);
                break;
            case TextBlockNode text:
                AddText(text, text.IsStatus ? Role.Status : Role.Text, text.Text, elements);
                break;
            case InfoBarNode infoBar:
                AddText(infoBar, Role.Text, string.Join(' ', Texts(infoBar)), elements);
                break;
            case BorderNode border:
                AddBorder(border, elements);
                break;
            case Hex1bCompositeNode composite when composite.FindState<SelectionPromptState>() is { } prompt:
                AddPrompt(composite, prompt, elements);
                break;
            case TextBoxNode textBox:
                elements.Add(TextBox(textBox, Role.Textbox));
                break;
            case IAccessibleList list:
                elements.Add(Listbox(node, list, list.Label, list.ChooseAsync));
                break;
            case ButtonNode button:
                elements.Add(Control(button, Role.Button, button.Label, button.ClickAction));
                break;
            case CheckboxNode checkbox:
                var element = Control(checkbox, Role.Checkbox, checkbox.Label, checkbox.Toggle);
                element.Checked = checkbox.State.Value switch
                {
                    CheckboxValue.Checked => Checked.True,
                    CheckboxValue.Indeterminate => Checked.Mixed,
                    _ => Checked.False
                };
                elements.Add(element);
                break;
            default:
                if (AddWidget(node, elements))
                    break;
                if (ReferenceEquals(node, _focused))
                {
                    var group = new Element(Role.Group, Focusable(node))
                    {
                        Label = LabelText.OneLine(TextIn(node)),
                        Bounds = Clip(node.Bounds)
                    };
                    var children = new List<Element>();
                    AddChildren(node, children);
                    group.Children = children;
                    elements.Add(group);
                }
                else
                    AddChildren(node, elements);
                break;
        }
    }

    private void AddChildren(Hex1bNode node, List<Element> elements)
    {
        foreach (var child in node.GetChildren())
            Add(child, elements);
    }

    private void AddText(Hex1bNode node, Role role, string text, List<Element> elements)
    {
        text = LabelText.OneLine(text);
        // A status stays in the tree while it's empty, so that its first text is a change to announce.
        if (text.Length > 0 || role == Role.Status)
            elements.Add(new Element(role, Key(node)) { Value = text, Bounds = Clip(node.Bounds) });
    }

    private void AddBorder(BorderNode border, List<Element> elements)
    {
        var title = LabelText.OneLine(border.Title ?? "");
        if (title.Length == 0)
        {
            AddChildren(border, elements);
            return;
        }
        var children = new List<Element>();
        AddChildren(border, children);
        elements.Add(new Element(Role.Group, Key(border))
        {
            Label = title,
            Bounds = Clip(border.Bounds),
            Children = children
        });
    }

    // A text box that filters the list below it is a combobox. While the arrow keys move through the list, the focus is
    // reported on the current option, although the text box still has it, because screen readers read options best that
    // way (https://osc508.github.io/patterns/combobox/). Typing brings it back to the text box.
    private void AddPrompt(Hex1bCompositeNode composite, SelectionPromptState prompt, List<Element> elements)
    {
        var parts = composite.Child?.GetChildren().ToList() ?? [];
        if (parts.OfType<TextBoxNode>().FirstOrDefault() is not { } textBox)
        {
            AddChildren(composite, elements);
            return;
        }

        var combobox = TextBox(textBox, Role.Combobox);
        combobox.Label = prompt.Label;
        combobox.Expanded = false;
        elements.Add(combobox);

        var last = parts[^1];
        if (last is not IAccessibleList list)
        {
            AddText(last, Role.Status, TextIn(last), elements);
            return;
        }

        var listbox = Listbox(last, list, prompt.ItemLabel, (index, _) => prompt.Choose(index));
        listbox.Label = prompt.Label;
        elements.Add(listbox);
        var current = listbox.Children.FirstOrDefault(option => option.Selected == true)?.Key;
        var focus = combobox.ConnectList(listbox, current, atItem: prompt.MovedAt == textBox.State.Version);
        if (textBox.IsFocused)
            _focusKey = focus;
    }

    private Element TextBox(TextBoxNode node, Role role)
    {
        var state = node.State;
        var key = Focusable(node);
        Handle(key, (_, context) => Focus(node, context));
        return new Element(role, key)
        {
            Value = state.Text,
            Selection = Selection.FromIndexes(
                state.Text, state.SelectionAnchor ?? state.CursorPosition, state.CursorPosition),
            Bounds = Clip(node.Bounds),
            Actions = [ActionName.Focus]
        };
    }

    private Element Listbox(
        Hex1bNode node, IAccessibleList list, Func<int, string> label,
        Func<int, InputBindingActionContext, Task> choose)
    {
        var key = Key(node);
        var options = new List<Element>();
        var used = new HashSet<string>();
        for (var i = list.First; i < Math.Min(list.First + list.Visible, list.Count); i++)
        {
            var index = i;
            var optionKey = $"{key}/{list.Key(index)}";
            if (!used.Add(optionKey))
            {
                optionKey = $"{optionKey}/{index}";
                used.Add(optionKey);
            }
            options.Add(new Element(Role.Option, optionKey)
            {
                Label = LabelText.OneLine(label(index)),
                Selected = list.MultiSelect ? list.IsChecked(index) : index == list.Current,
                Pos = index + 1,
                Size = list.Count,
                Bounds = Clip(list.RowBounds(index)),
                Actions = [ActionName.Click]
            });
            Handle(optionKey, (_, context) => choose(index, context));
            if (index == list.Current && ReferenceEquals(node, _focused))
                _focusKey = optionKey;
        }
        if (ReferenceEquals(node, _focused))
            _focusKey ??= key;
        return new Element(Role.Listbox, key) { Bounds = Clip(node.Bounds), Children = options };
    }

    private Element Control(
        Hex1bNode node, Role role, string? label, Func<InputBindingActionContext, Task>? click)
    {
        var key = Focusable(node);
        Handle(key, async (request, context) =>
        {
            await Focus(node, context);
            if (request.Name == ActionName.Click && click is not null)
                await click(context);
        });
        return new Element(role, key)
        {
            Label = LabelText.OneLine(label ?? ""),
            Bounds = Clip(node.Bounds),
            Actions = click is null ? [ActionName.Focus] : [ActionName.Click, ActionName.Focus]
        };
    }

    private static Task Focus(Hex1bNode node, InputBindingActionContext context)
    {
        context.Focus(node);
        return Task.CompletedTask;
    }

    private void Handle(string key, Func<ActionRequest, InputBindingActionContext, Task> handler)
        => _handlers[key] = handler;

    private string Focusable(Hex1bNode node)
    {
        var key = Key(node);
        if (ReferenceEquals(node, _focused))
            _focusKey = key;
        return key;
    }

    private string Key(Hex1bNode node) => _keys.GetValue(node, _ => $"node{++_lastKey}");

    // Bounds have to be on the screen, and a scrolled node can be partly or completely off it.
    private Bounds? Clip(Rect rect)
        => new Bounds(rect.X, rect.Y, rect.Width, rect.Height).Clip(
            new Bounds(_screen.X, _screen.Y, _screen.Width, _screen.Height));

    internal static string TextIn(Hex1bNode node)
        => string.Concat(Texts(node));

    private static IEnumerable<string> Texts(Hex1bNode node)
        => node switch
        {
            TextBlockNode text => [text.Text],
            MarkdownTextBlockNode block => [PlainText(block)],
            _ => node.GetChildren().SelectMany(Texts)
        };
}
