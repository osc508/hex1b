using System.Globalization;
using Hex1b.Documents;
using Hex1b.Input;
using Hex1b.Layout;
using Hex1b.Markdown;
using Hex1b.Nodes;
using Hex1b.Widgets;
using Osc508;

namespace Hex1b.Accessibility;

/// <summary>
/// The widgets with a structure of their own, such as menus, trees, tables and editors.
/// </summary>
internal sealed partial class AccessibilityTreeBuilder
{
    /// <summary>
    /// Adds the elements of a node, or returns <see langword="false"/> if it's of a kind without a description.
    /// </summary>
    private bool AddWidget(Hex1bNode node, List<Element> elements)
    {
        switch (node)
        {
            case SliderNode slider:
                elements.Add(Slider(slider));
                break;
            case ProgressNode progress:
                elements.Add(Progress(progress));
                break;
            case HyperlinkNode link:
                elements.Add(Control(link, Role.Link, link.Text, link.ClickAction));
                break;
            case ToggleSwitchNode toggle:
                elements.Add(ToggleSwitch(toggle));
                break;
            case TabBarNode bar:
                elements.Add(TabList(bar, bar.Tabs, bar.SelectedIndex, bar.GetTabBounds, bar.SelectTabAsync));
                break;
            case TabPanelNode panel:
                AddTabPanel(panel, elements);
                break;
            case FormTextFieldNode field:
                AddField(field, elements);
                break;
            case ValidationMessageNode message:
                AddText(message, Role.Status, TextIn(message), elements);
                break;
            case ScrollPanelNode panel:
                AddScrollPanel(panel, elements);
                break;
            case ScrollbarNode { IsScrollable: true } bar:
                elements.Add(Scrollbar(
                    Focusable(bar), bar, bar.Bounds, bar.Offset, bar.MaxOffset, bar.ViewportSize, null,
                    (offset, _) => bar.SetOffset(offset)));
                break;
            case SplitButtonNode split:
                elements.Add(SplitButton(split));
                break;
            case PickerNode { ContentChild: ButtonNode button }:
                elements.Add(PopupButton(button, Popup.Listbox));
                break;
            case DatePickerNode { Child: ButtonNode button }:
                elements.Add(PopupButton(button, Popup.Grid));
                break;
            case IconNode { IsClickable: true } icon:
                elements.Add(Control(icon, Role.Button, icon.SourceWidget?.Label ?? icon.Icon, icon.ClickCallback));
                break;
            case IconNode { SourceWidget.Label: { } label } icon:
                elements.Add(new Element(Role.Image, Key(icon)) { Label = LabelText.OneLine(label), Bounds = Clip(icon.Bounds) });
                break;
            case MenuBarNode bar:
                elements.Add(Menu(bar, Role.MenuBar, null, bar.MenuNodes));
                break;
            case MenuPopupNode popup:
                elements.Add(Menu(popup, Role.Menu, popup.OwnerNode?.Label, popup.ChildNodes));
                break;
            case TreeNode tree:
                elements.Add(TreeOf(tree));
                break;
            case IAccessibleTable table:
                AddTable(node, table, elements);
                break;
            case GridNode grid when grid.CellEntries.Count > 0
                    && grid.CellEntries.All(entry => entry.Node is InteractableNode { Child: DatePickerCellNode }):
                elements.Add(Grid(grid, Role.Grid, null, PickerCell));
                break;
            case GridNode { GridLines: GridLinesMode.All } grid when grid.CellEntries.Count > 0
                    && grid.CellEntries.All(entry => entry.Node is MarkdownTextBlockNode):
                elements.Add(Grid(grid, Role.Table, null, MarkdownCell));
                break;
            case CalendarNode { Child: GridNode grid } calendar:
                elements.Add(Grid(
                    grid, Role.Grid, calendar.Month.ToString("Y", CultureInfo.CurrentCulture),
                    entry => CalendarCell(calendar, entry)));
                break;
            case EditorNode editor:
                AddEditor(editor, elements);
                break;
            case AccordionNode accordion:
                AddAccordion(accordion, elements);
                break;
            case WindowNode window:
                elements.Add(Window(window));
                break;
            case TitleBarIconNode { Action: { } action, Entry: { } entry } icon:
                elements.Add(Control(icon, Role.Button, action.Tooltip ?? action.Icon, context =>
                {
                    action.Handler(new WindowActionContext(entry, context));
                    return Task.CompletedTask;
                }));
                break;
            case NotificationCardNode card:
                elements.Add(NotificationCard(card));
                break;
            case NotificationIconNode icon:
                elements.Add(NotificationIcon(icon));
                break;
            case SplitterNode splitter:
                AddSplitter(splitter, elements);
                break;
            case InteractableNode interactable:
                elements.Add(Control(interactable, Role.Button, TextIn(interactable), interactable.ClickAction));
                break;
            case IAccessibleChart chart:
                AddChart(node, chart, elements);
                break;
            case MarkdownTextBlockNode block:
                AddMarkdownBlock(block, elements);
                break;
            case MarkdownCodeBlockNode code:
                elements.Add(new Element(Role.Code, Key(code)) { Value = code.CachedContent ?? "", Bounds = Clip(code.Bounds) });
                break;
            case MarkdownLinkRegionNode link:
                elements.Add(Control(link, Role.Link, link.LinkText, link.ActivateCallback));
                break;
#pragma warning disable HEX1B_SIXEL // Describing a Sixel image doesn't depend on how the experiment ends.
            case KgpImageNode or SixelNode or MarkdownImageNode:
#pragma warning restore HEX1B_SIXEL
                elements.Add(Picture(node, LabelText.OneLine(TextIn(node)) is { Length: > 0 } text ? text : "Image"));
                break;
            case QrCodeNode code:
                elements.Add(Picture(code, $"QR code: {code.Data}"));
                break;
            case FigletTextNode banner:
                AddText(banner, Role.Text, banner.Text, elements);
                break;
            case TerminalNode { FallbackChild: null } terminal:
                elements.Add(new Element(Role.Terminal, Focusable(terminal))
                {
                    Label = LabelText.OneLine(terminal.Handle?.WindowTitle ?? "") is { Length: > 0 } title
                        ? title
                        : "Terminal",
                    Bounds = Clip(terminal.Bounds)
                });
                break;
            default:
                return false;
        }
        return true;
    }

    private Element Slider(SliderNode node)
    {
        var key = Focusable(node);
        var element = new Element(Role.Slider, key) { Bounds = Clip(node.Bounds) };
        element.Num = node.Value;
        element.Min = node.Minimum;
        element.Max = node.Maximum;
        element.Step = node.EffectiveStep;
        element.Actions = [ActionName.Increment, ActionName.Decrement, ActionName.SetValue, ActionName.Focus];
        Handle(key, async (request, context) =>
        {
            await Focus(node, context);
            var step = request.Name switch
            {
                ActionName.Increment => node.EffectiveStep,
                ActionName.Decrement => -node.EffectiveStep,
                _ => 0
            };
            if (step != 0)
                await node.SetValueAsync(node.Value + step, context);
            else if (request is { Name: ActionName.SetValue } && Number(request) is { } value)
                await node.SetValueAsync(value, context);
        });
        return element;
    }

    private static double? Number(ActionRequest request)
        => request.Num ?? (double.TryParse(request.Value, CultureInfo.InvariantCulture, out var value) ? value : null);

    private Element Progress(ProgressNode node)
    {
        var element = new Element(Role.ProgressBar, Key(node)) { Bounds = Clip(node.Bounds) };
        if (node.IsIndeterminate)
            element.Busy = true;
        else
        {
            element.Num = node.Value;
            element.Min = node.Minimum;
            element.Max = node.Maximum;
        }
        return element;
    }

    // One of several options, so a group of radio buttons rather than a switch that is on or off.
    private Element ToggleSwitch(ToggleSwitchNode node)
    {
        var key = Key(node);
        var options = new List<Element>();
        var x = node.Bounds.X;
        for (var i = 0; i < node.Options.Count; i++)
        {
            var index = i;
            var width = DisplayWidth.GetStringWidth(node.Options[index]) + 2; // One cell of padding on each side
            var optionKey = $"{key}/{index}";
            options.Add(new Element(Role.Radio, optionKey)
            {
                Label = LabelText.OneLine(node.Options[index]),
                Checked = index == node.SelectedIndex,
                Pos = index + 1,
                Size = node.Options.Count,
                Bounds = Clip(new Rect(x, node.Bounds.Y, width, 1)),
                Actions = [ActionName.Click]
            });
            x += width;
            Handle(optionKey, async (_, context) =>
            {
                await Focus(node, context);
                await node.SelectAsync(index, context);
            });
            if (index == node.SelectedIndex && ReferenceEquals(node, _focused))
                _focusKey = optionKey;
        }
        if (ReferenceEquals(node, _focused))
            _focusKey ??= key;
        return new Element(Role.RadioGroup, key)
        {
            Orientation = Orientation.Horizontal, Bounds = Clip(node.Bounds), Children = options
        };
    }

    private Element TabList(
        Hex1bNode node, IReadOnlyList<TabBarNode.TabInfo> tabs, int selected, Func<int, Rect> bounds,
        Func<int, Task> select)
    {
        var key = $"{Key(node)}/tabs";
        var elements = new List<Element>();
        for (var i = 0; i < tabs.Count; i++)
        {
            var index = i;
            var tabKey = $"{key}/{index}";
            var tab = new Element(Role.Tab, tabKey)
            {
                Label = LabelText.OneLine(tabs[index].Title),
                Selected = index == selected,
                Pos = index + 1,
                Size = tabs.Count,
                Bounds = Clip(bounds(index))
            };
            if (tabs[index].IsDisabled)
                tab.Disabled = true;
            else
            {
                tab.Actions = [ActionName.Click];
                Handle(tabKey, (_, _) => select(index));
            }
            elements.Add(tab);
            if (index == selected && ReferenceEquals(node, _focused))
                _focusKey = tabKey;
        }
        if (ReferenceEquals(node, _focused))
            _focusKey ??= key;
        return new Element(Role.TabList, key) { Children = elements };
    }

    private void AddTabPanel(TabPanelNode node, List<Element> elements)
    {
        var tabs = TabList(node, node.Tabs, node.SelectedIndex, node.GetTabBounds, node.SelectTabAsync);
        elements.Add(tabs);
        var children = new List<Element>();
        AddChildren(node, children);
        var panel = new Element(Role.TabPanel, Key(node))
        {
            Label = LabelText.OneLine(node.Tabs.ElementAtOrDefault(node.SelectedIndex)?.Title ?? ""),
            Bounds = Clip(node.ClipRect),
            Children = children
        };
        elements.Add(panel);
        if (tabs.Children.ElementAtOrDefault(node.SelectedIndex) is { } current)
            current.Controls = [Key(node)];
    }

    private void AddField(FormTextFieldNode node, List<Element> elements)
    {
        if (node.InputChild is null || Descendants(node.InputChild).OfType<TextBoxNode>().FirstOrDefault() is not { } input)
        {
            AddChildren(node, elements);
            return;
        }
        var element = TextBox(input, Role.Textbox);
        element.Label = LabelText.OneLine(node.Label);
        if (!node.IsEnabled)
            element.Disabled = true;
        if (!node.CurrentValidationResult.IsValid)
        {
            element.Invalid = true;
            element.Description = LabelText.OneLine(node.CurrentValidationResult.ErrorMessage ?? "");
        }
        elements.Add(element);
        foreach (var child in node.GetChildren())
        {
            if (!ReferenceEquals(child, node.LabelChild) && !ReferenceEquals(child, node.InputChild))
                Add(child, elements);
        }
    }

    private static IEnumerable<Hex1bNode> Descendants(Hex1bNode node)
        => node.GetChildren().SelectMany(Descendants).Prepend(node);

    private void AddScrollPanel(ScrollPanelNode node, List<Element> elements)
    {
        var focused = ReferenceEquals(node, _focused);
        if (!node.IsScrollable && !focused)
        {
            AddChildren(node, elements);
            return;
        }
        var key = Focusable(node);
        var children = new List<Element>();
        AddChildren(node, children);
        var vertical = node.Orientation == ScrollOrientation.Vertical;
        var element = new Element(Role.Group, key)
        {
            Label = "Scrollable area",
            Description = node.IsScrollable
                ? Position(vertical ? "lines" : "columns", node.Offset, node.ViewportSize, node.ContentSize)
                : null,
            Bounds = Clip(node.Bounds),
            Children = children,
            Actions = node.IsScrollable
                ? [ActionName.ScrollUp, ActionName.ScrollDown, ActionName.Focus]
                : [ActionName.Focus]
        };
        Handle(key, (request, context) =>
        {
            if (request.Name == ActionName.Focus)
                return Focus(node, context);
            node.SetOffset(node.Offset + Pages(request) * Math.Max(1, node.ViewportSize - 1), context);
            return Task.CompletedTask;
        });
        elements.Add(element);
        if (node is { IsScrollable: true, ShowScrollbar: true })
        {
            var bar = vertical
                ? new Rect(node.Bounds.Right - 1, node.Bounds.Y, 1, node.Bounds.Height)
                : new Rect(node.Bounds.X, node.Bounds.Bottom - 1, node.Bounds.Width, 1);
            elements.Add(Scrollbar(
                $"{key}/scrollbar", null, bar, node.Offset, node.MaxOffset, node.ViewportSize, key,
                (offset, context) => node.SetOffset(offset, context)));
        }
    }

    private static string Position(string units, int offset, int visible, int count)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"{units} {Math.Min(offset + 1, count)} to {Math.Min(offset + visible, count)} of {count}");

    private static int Pages(ActionRequest request) => request.Name switch
    {
        ActionName.ScrollUp => -1,
        ActionName.ScrollDown => 1,
        _ => 0
    };

    private Element Scrollbar(
        string key, Hex1bNode? node, Rect bounds, int offset, int max, int page, string? controls,
        Action<int, InputBindingActionContext> scroll)
    {
        Handle(key, async (request, context) =>
        {
            if (node is not null)
                await Focus(node, context);
            switch (request.Name)
            {
                case ActionName.Increment:
                    scroll(Math.Min(offset + page, max), context);
                    break;
                case ActionName.Decrement:
                    scroll(Math.Max(offset - page, 0), context);
                    break;
                case ActionName.SetValue when Number(request) is { } value:
                    scroll((int)Math.Clamp(value, 0, max), context);
                    break;
            }
        });
        var element = new Element(Role.Scrollbar, key)
        {
            Label = "Scroll position",
            Num = offset,
            Min = 0,
            Max = max,
            Orientation = bounds.Width > bounds.Height ? Orientation.Horizontal : null,
            Bounds = Clip(bounds),
            Actions = node is null
                ? [ActionName.Increment, ActionName.Decrement, ActionName.SetValue]
                : [ActionName.Increment, ActionName.Decrement, ActionName.SetValue, ActionName.Focus]
        };
        if (controls is not null)
            element.Controls = [controls];
        return element;
    }

    // Clicking does the main action, and expanding opens the list of the others.
    private Element SplitButton(SplitButtonNode node)
    {
        var element = Control(node, Role.Button, node.PrimaryLabel, node.PrimaryAction);
        if (node.SecondaryActions.Count == 0)
            return element;
        element.HasPopup = Popup.Listbox;
        element.Expanded = node.IsDropdownOpen;
        element.Actions = [.. element.Actions, ActionName.Expand];
        Handle(Key(node), async (request, context) =>
        {
            await Focus(node, context);
            if (request.Name == ActionName.Expand)
                await node.OpenDropdown(context);
            else if (request.Name == ActionName.Click && node.PrimaryAction is { } click)
                await click(context);
        });
        return element;
    }

    private Element PopupButton(ButtonNode node, Popup popup)
    {
        // The arrow at the end of the label shows what the popup says.
        var element = Control(node, Role.Button, node.Label.TrimEnd(' ', '▼'), node.ClickAction);
        element.HasPopup = popup;
        return element;
    }

    private Element Menu(Hex1bNode node, Role role, string? label, IReadOnlyList<Hex1bNode> children)
    {
        var entries = children.Where(child => child is MenuNode or MenuItemNode).ToList();
        var items = new List<Element>();
        for (var i = 0; i < entries.Count; i++)
        {
            var item = MenuEntry(entries[i]);
            item.Pos = i + 1;
            item.Size = entries.Count;
            items.Add(item);
        }
        var element = new Element(role, Key(node)) { Bounds = Clip(node.Bounds), Children = items };
        if (!string.IsNullOrEmpty(label))
            element.Label = LabelText.OneLine(label);
        // A menu of nothing but separators has the focus on one of them.
        if (children.Any(child => child is MenuSeparatorNode && ReferenceEquals(child, _focused)))
            _focusKey = element.Key;
        return element;
    }

    private Element MenuEntry(Hex1bNode node)
    {
        if (node is MenuNode menu)
        {
            var parent = Control(menu, Role.MenuItem, menu.Label, menu.OpenMenu);
            parent.HasPopup = Popup.Menu;
            parent.Expanded = menu.IsOpen;
            return parent;
        }
        var item = (MenuItemNode)node;
        var element = Control(item, Role.MenuItem, item.Label, item.IsDisabled ? null : item.ActivatedAction);
        if (item.IsDisabled)
        {
            element.Disabled = true;
            element.Actions = [];
        }
        return element;
    }

    private Element TreeOf(TreeNode node)
    {
        var key = Key(node);
        var entries = node.FlattenedItems;
        var items = new List<Element>();
        var visible = node.VisibleCount > 0 ? node.VisibleCount : entries.Count;
        for (var i = node.FirstVisibleIndex; i < Math.Min(node.FirstVisibleIndex + visible, entries.Count); i++)
        {
            var (item, depth, _) = entries[i];
            var siblings = Siblings(entries, i);
            var itemKey = Key(item);
            var element = new Element(Role.TreeItem, itemKey)
            {
                Label = LabelText.OneLine(item.Label),
                Level = depth + 1,
                Pos = siblings.Before + 1,
                Size = siblings.Before + 1 + siblings.After,
                Bounds = Clip(new Rect(node.Bounds.X, node.Bounds.Y + i - node.FirstVisibleIndex, node.Bounds.Width, 1))
            };
            var actions = new List<ActionName> { ActionName.Focus, ActionName.Click };
            if (item.CanExpand)
            {
                element.Expanded = item.IsExpanded;
                actions.Add(item.IsExpanded ? ActionName.Collapse : ActionName.Expand);
            }
            if (item.IsLoading)
                element.Busy = true;
            if (node.MultiSelect)
                element.Checked = item.ComputeSelectionState() switch
                {
                    TreeSelectionState.None => false,
                    TreeSelectionState.Selected => true,
                    _ => node.CascadeSelection ? Checked.Mixed : false
                };
            else
                element.Selected = i == node.FocusedIndex;
            element.Actions = actions;
            Handle(itemKey, async (request, context) =>
            {
                await Focus(node, context);
                node.FocusItem(item);
                if (request.Name is ActionName.Expand or ActionName.Collapse)
                {
                    if (item.IsExpanded != (request.Name == ActionName.Expand))
                        await node.ToggleExpandAsync(item, context);
                }
                else if (request.Name == ActionName.Click)
                {
                    if (node.MultiSelect)
                        await node.ToggleSelectionAsync(item, context);
                    else if (item.ActivateCallback is { } activate)
                        await activate(context);
                    else if (item.CanExpand)
                        await node.ToggleExpandAsync(item, context);
                }
            });
            items.Add(element);
            if (i == node.FocusedIndex && ReferenceEquals(node, _focused))
                _focusKey = itemKey;
        }
        if (ReferenceEquals(node, _focused))
            _focusKey ??= key;
        var tree = new Element(Role.Tree, key) { Bounds = Clip(node.Bounds), Children = items };
        if (node.MultiSelect)
            tree.Multiselectable = true;
        return tree;
    }

    // Counts the items with the same parent before and after this one.
    private static (int Before, int After) Siblings(List<FlattenedTreeEntry> entries, int index)
    {
        var depth = entries[index].Depth;
        int before = 0, after = 0;
        for (var i = index - 1; i >= 0 && entries[i].Depth >= depth; i--)
            before += entries[i].Depth == depth ? 1 : 0;
        for (var i = index + 1; i < entries.Count && entries[i].Depth >= depth; i++)
            after += entries[i].Depth == depth ? 1 : 0;
        return (before, after);
    }

    private void AddTable(Hex1bNode node, IAccessibleTable table, List<Element> elements)
    {
        var key = Key(node);
        var header = table.Header;
        var hasFooter = table.Footer.Count > 0;
        var rows = new List<Element> { TableRow($"{key}/header", 0, header, Role.ColumnHeader, table.HeaderBounds) };
        for (var i = table.First; i < Math.Min(table.First + table.Visible, table.Count); i++)
        {
            var index = i;
            var rowKey = $"{key}/{index}";
            var cells = table.Row(index);
            var row = TableRow(rowKey, index + 1, cells ?? [], Role.GridCell, table.RowBounds(index));
            if (cells is null)
            {
                row.Label = "Loading";
                row.Busy = true;
            }
            row.Selected = table.CanSelect ? table.IsSelected(index) : table.IsFocused(index);
            row.Actions = table.CanSelect || table.CanActivate ? [ActionName.Click, ActionName.Focus] : [ActionName.Focus];
            Handle(rowKey, async (request, context) =>
            {
                await Focus(node, context);
                await table.FocusRowAsync(index);
                if (request.Name != ActionName.Click)
                    return;
                if (table.CanActivate)
                    await table.ActivateAsync(context);
                else
                    await table.ToggleAsync(context);
            });
            rows.Add(row);
            if (table.IsFocused(index) && ReferenceEquals(node, _focused))
                _focusKey = rowKey;
        }
        if (hasFooter)
            rows.Add(TableRow($"{key}/footer", table.Count + 1, table.Footer, Role.GridCell, table.FooterBounds));
        if (ReferenceEquals(node, _focused))
            _focusKey ??= key;

        var element = new Element(Role.Grid, key)
        {
            Rows = table.Count + (hasFooter ? 2 : 1),
            Cols = header.Count,
            Bounds = Clip(node.Bounds),
            Children = rows
        };
        if (table.CanSelect)
            element.Multiselectable = true;
        elements.Add(element);
        if (table.IsScrollable)
            elements.Add(Scrollbar(
                $"{key}/scrollbar", null, new Rect(node.Bounds.Right - 1, node.Bounds.Y, 1, node.Bounds.Height),
                table.First, table.MaxFirst, table.Visible, key, (offset, _) => table.ScrollTo(offset)));
    }

    private Element TableRow(string key, int row, IReadOnlyList<string> texts, Role role, Rect bounds)
    {
        var cells = new List<Element>();
        for (var i = 0; i < texts.Count; i++)
        {
            cells.Add(new Element(role, $"{key}/{i}")
            {
                Label = LabelText.OneLine(texts[i]),
                Row = row,
                Col = i,
                Bounds = Clip(bounds)
            });
        }
        return new Element(Role.Row, key)
        {
            Label = string.Join(", ", cells.Select(cell => cell.Label).Where(text => !string.IsNullOrEmpty(text))),
            Row = row,
            Bounds = Clip(bounds),
            Children = cells
        };
    }

    private Element Grid(GridNode grid, Role role, string? label, Func<GridNode.CellEntry, Element> cell)
    {
        var rows = new List<Element>();
        foreach (var entries in grid.CellEntries.GroupBy(entry => entry.Row).OrderBy(group => group.Key))
        {
            var cells = new List<Element>();
            foreach (var entry in entries.OrderBy(entry => entry.Column))
            {
                var element = cell(entry);
                element.Row = entry.Row;
                element.Col = entry.Column;
                cells.Add(element);
            }
            rows.Add(new Element(Role.Row, $"{Key(grid)}/{entries.Key}") { Row = entries.Key, Children = cells });
        }
        var table = new Element(role, Key(grid))
        {
            Rows = rows.Count,
            Cols = grid.CellEntries.Max(entry => entry.Column) + 1,
            Bounds = Clip(grid.Bounds),
            Children = rows
        };
        if (label is not null)
            table.Label = label;
        return table;
    }

    private Element PickerCell(GridNode.CellEntry entry)
    {
        var node = (InteractableNode)entry.Node;
        var cell = (DatePickerCellNode)node.Child!;
        var element = Control(node, Role.GridCell, cell.Label, node.ClickAction);
        element.Selected = cell.IsSelected;
        return element;
    }

    private Element MarkdownCell(GridNode.CellEntry entry)
    {
        var links = new List<Element>();
        AddChildren(entry.Node, links);
        return new Element(entry.Row == 0 ? Role.ColumnHeader : Role.Cell, Key(entry.Node))
        {
            Label = LabelText.OneLine(PlainText((MarkdownTextBlockNode)entry.Node)),
            Bounds = Clip(entry.Node.Bounds),
            Children = links
        };
    }

    private Element CalendarCell(CalendarNode calendar, GridNode.CellEntry entry)
    {
        var format = CultureInfo.CurrentCulture;
        if (entry.Node is CalendarHeaderNode header)
            return new Element(Role.ColumnHeader, Key(header))
            {
                Label = format.DateTimeFormat.GetDayName(header.DayOfWeek),
                Bounds = Clip(header.Bounds)
            };
        var day = Descendants(entry.Node).OfType<CalendarDayNode>().FirstOrDefault();
        var element = Control(
            entry.Node, Role.GridCell,
            day is null ? TextIn(entry.Node) : new DateOnly(calendar.Month.Year, calendar.Month.Month, day.Day).ToString("D", format),
            (entry.Node as InteractableNode)?.ClickAction);
        if (day is null)
            return element;
        element.Selected = day.IsSelected;
        // Apps can add text of their own to a day, such as the number of events on it.
        var extra = LabelText.OneLine(TextIn(entry.Node));
        if (day.IsCurrentDay)
            extra = extra.Length == 0 ? "today" : $"today, {extra}";
        if (extra.Length > 0)
            element.Description = extra;
        return element;
    }

    // A document can be much longer than the screen, so the value is the lines that show, and the description says
    // which ones they are.
    private void AddEditor(EditorNode node, List<Element> elements)
    {
        var key = Focusable(node);
        var document = node.State.Document;
        var first = Math.Clamp(node.ScrollOffset, 1, Math.Max(1, document.LineCount));
        var last = Math.Min(first + Math.Max(1, node.ViewportLines) - 1, document.LineCount);
        var lines = new List<string>();
        for (var line = first; line <= last; line++)
            lines.Add(document.GetLineText(line));
        var text = string.Join('\n', lines);

        var cursor = node.State.Cursor;
        var element = new Element(Role.Textbox, key)
        {
            Value = text,
            Multiline = true,
            Selection = Selection.FromIndexes(
                text, Index(cursor.SelectionAnchor ?? cursor.Position), Index(cursor.Position)),
            Description = Position("lines", first - 1, last - first + 1, document.LineCount),
            Bounds = Clip(node.Bounds),
            Actions = [ActionName.Focus, ActionName.SetSelection, ActionName.ScrollUp, ActionName.ScrollDown]
        };
        if (node.State.IsReadOnly)
            element.ReadOnly = true;
        elements.Add(element);

        Handle(key, async (request, context) =>
        {
            if (Pages(request) is var pages and not 0)
            {
                node.ScrollOffset += pages * Math.Max(1, node.ViewportLines - 1);
                return;
            }
            await Focus(node, context);
            if (request is { Name: ActionName.SetSelection, Selection: { } selection })
            {
                var (anchor, focus) = selection.ToIndexes(text);
                cursor.SelectionAnchor = anchor == focus ? null : Offset(anchor);
                cursor.Position = Offset(focus);
                node.MarkDirty();
            }
        });

        if (document.LineCount > node.ViewportLines && node.ViewportLines > 0)
            elements.Add(Scrollbar(
                $"{key}/scrollbar", null, new Rect(node.Bounds.Right - 1, node.Bounds.Y, 1, node.Bounds.Height),
                first - 1, Math.Max(first - 1, document.LineCount - node.ViewportLines), node.ViewportLines, key,
                (offset, _) => node.ScrollOffset = offset + 1));

        int Index(DocumentOffset offset)
        {
            var position = document.OffsetToPosition(offset);
            if (position.Line < first)
                return 0;
            if (position.Line > last)
                return text.Length;
            return Math.Min(lines.Take(position.Line - first).Sum(line => line.Length + 1) + position.Column - 1, text.Length);
        }

        DocumentOffset Offset(int index)
        {
            var line = first;
            foreach (var content in lines)
            {
                if (index <= content.Length)
                    break;
                index -= content.Length + 1;
                line++;
            }
            return document.PositionToOffset(new DocumentPosition(line, index + 1));
        }
    }

    // The accordion moves through its headers itself, so the focus goes on the header that it has reached.
    private void AddAccordion(AccordionNode node, List<Element> elements)
    {
        var key = Key(node);
        for (var i = 0; i < node.SectionCount; i++)
        {
            var index = i;
            var headerKey = $"{key}/{index}";
            var title = LabelText.OneLine(node.GetSectionTitle(index));
            var expanded = node.IsSectionExpanded(index);
            var header = new Element(Role.Button, headerKey)
            {
                Label = title,
                Expanded = expanded,
                Bounds = Clip(node.GetHeaderBounds(index)),
                Actions = [ActionName.Click, expanded ? ActionName.Collapse : ActionName.Expand, ActionName.Focus]
            };
            elements.Add(header);
            Handle(headerKey, async (request, context) =>
            {
                await Focus(node, context);
                node.FocusedSectionIndex = index;
                if (request.Name == ActionName.Click || request.Name is ActionName.Expand or ActionName.Collapse
                    && node.IsSectionExpanded(index) != (request.Name == ActionName.Expand))
                    await node.ToggleSectionAsync(index);
            });
            if (index == node.FocusedSectionIndex && ReferenceEquals(node, _focused))
                _focusKey = headerKey;
            if (!expanded || node.GetSectionContent(index) is not { } content)
                continue;
            var children = new List<Element>();
            Add(content, children);
            header.Controls = [$"{headerKey}/content"];
            elements.Add(new Element(Role.Region, $"{headerKey}/content")
            {
                Label = title,
                Bounds = Clip(content.Bounds),
                Children = children
            });
        }
    }

    private Element Window(WindowNode node)
    {
        var key = Focusable(node);
        var children = new List<Element>();
        foreach (var child in node.GetChildren())
        {
            // The title is the name of the window already.
            if (ReferenceEquals(child, node.Content))
                Add(child, children);
            else
                children.AddRange(TitleBarActions(child));
        }
        Handle(key, (_, context) => Focus(node, context));
        return new Element(Role.Dialog, key)
        {
            Label = LabelText.OneLine(node.Title),
            Bounds = Clip(node.Bounds),
            Children = children,
            Actions = [ActionName.Focus]
        };
    }

    private List<Element> TitleBarActions(Hex1bNode titleBar)
    {
        var buttons = new List<Element>();
        foreach (var icon in Descendants(titleBar).OfType<TitleBarIconNode>())
            Add(icon, buttons);
        return buttons;
    }

    private Element NotificationCard(NotificationCardNode node)
    {
        var key = Key(node);
        var title = LabelText.OneLine(node.Title);
        var body = LabelText.OneLine(node.Body ?? "");
        var children = new List<Element>
        {
            new(Role.Status, $"{key}/text")
            {
                Value = body.Length == 0 ? title : $"{title}: {body}",
                Bounds = Clip(node.Bounds)
            }
        };
        if (node.ActionButton is { } action)
            Add(action, children);
        if (node.DismissButton is { } dismiss)
            children.Add(Control(dismiss, Role.Button, "Dismiss", dismiss.ClickAction));
        return new Element(Role.Group, key) { Label = title, Bounds = Clip(node.Bounds), Children = children };
    }

    private Element NotificationIcon(NotificationIconNode node)
    {
        var notifications = node.FindNotificationHost()?.Notifications;
        var element = Control(node, Role.Button, "Notifications", node.TogglePanel);
        element.Expanded = notifications?.IsPanelVisible ?? false;
        if (node.ShowCount && notifications?.Count is > 0 and var count)
            element.Label = string.Create(CultureInfo.InvariantCulture, $"Notifications, {count}");
        return element;
    }

    private void AddSplitter(SplitterNode node, List<Element> elements)
    {
        if (node.First is { } first)
            Add(first, elements);
        var vertical = node.Orientation == SplitterOrientation.Horizontal;
        var size = vertical ? node.Bounds.Width : node.Bounds.Height;
        var max = Math.Max(node.MinFirstSize, size - (vertical ? 3 : 1) - node.MinFirstSize);
        var key = Focusable(node);
        Handle(key, async (request, context) =>
        {
            await Focus(node, context);
            var wanted = request.Name switch
            {
                ActionName.Increment => node.FirstSize + node.ResizeStep,
                ActionName.Decrement => node.FirstSize - node.ResizeStep,
                ActionName.SetValue => (int)Math.Clamp(Number(request) ?? node.FirstSize, 0, size),
                _ => node.FirstSize
            };
            node.FirstSize = Math.Clamp(wanted, node.MinFirstSize, max);
        });
        elements.Add(new Element(Role.Separator, key)
        {
            Label = "Divider",
            // That of the line, which is moved with the keys across it
            Orientation = vertical ? Orientation.Vertical : null,
            Num = node.FirstSize,
            Min = node.MinFirstSize,
            Max = Math.Max(max, node.FirstSize),
            Step = node.ResizeStep,
            Bounds = Clip(vertical
                ? new Rect(node.Bounds.X + node.FirstSize, node.Bounds.Y, 3, node.Bounds.Height)
                : new Rect(node.Bounds.X, node.Bounds.Y + node.FirstSize, node.Bounds.Width, 1)),
            Actions = [ActionName.Increment, ActionName.Decrement, ActionName.SetValue, ActionName.Focus]
        });
        if (node.Second is { } second)
            Add(second, elements);
    }

    private void AddChart(Hex1bNode node, IAccessibleChart chart, List<Element> elements)
    {
        var key = Key(node);
        var lines = chart.Describe().ToList();
        if (lines.Count == 0)
            return;
        var items = lines.Select((line, i) => new Element(Role.ListItem, $"{key}/{i}")
        {
            Label = line,
            Pos = i + 1,
            Size = lines.Count
        }).ToList();
        var title = LabelText.OneLine(chart.Title ?? "");
        elements.Add(new Element(Role.Figure, key)
        {
            Label = title.Length == 0 ? "Chart" : title,
            Bounds = Clip(node.Bounds),
            Children = [new Element(Role.List, $"{key}/values") { Children = items }]
        });
    }

    private void AddMarkdownBlock(MarkdownTextBlockNode node, List<Element> elements)
    {
        var text = PlainText(node);
        if (text.Length == 0)
            return;
        var links = new List<Element>();
        AddChildren(node, links);
        var element = new Element(node.HeadingLevel is null ? Role.Paragraph : Role.Heading, Focusable(node))
        {
            Bounds = Clip(node.Bounds),
            Children = links
        };
        if (node.HeadingLevel is { } level)
        {
            element.Label = text;
            element.Level = level;
        }
        else
            element.Value = text;
        elements.Add(element);
    }

    // The marks in front of headings and quotes are decoration, unlike the numbers and bullets of lists.
    private static string PlainText(MarkdownTextBlockNode node)
        => LabelText.OneLine(MarkdownWidgetRenderer.RenderInlinesToPlainText(node.Inlines).TrimStart('▌', '▎', '│', ' '));

    private Element Picture(Hex1bNode node, string label)
        => new(Role.Image, Key(node)) { Label = LabelText.OneLine(label), Bounds = Clip(node.Bounds) };
}
