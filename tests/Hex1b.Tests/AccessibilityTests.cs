using Hex1b.Accessibility;
using Hex1b.Charts;
using Hex1b.Documents;
using Hex1b.Input;
using Hex1b.Tokens;
using Hex1b.Widgets;

namespace Hex1b.Tests;

/// <summary>
/// Runs apps against a presentation that answers OSC 508 like a terminal with a screen reader attached, and reads the
/// updates that it gets.
/// </summary>
[TestClass]
public class AccessibilityTests
{
    public TestContext TestContext { get; set; } = null!;

    private static Hex1bWidget Palette(RootContext ctx, Action<string> picked) => ctx.VStack(v =>
    [
        v.SelectionPrompt(new[] { "open", "save", "save as" })
            .Prompt("> ").Label("Command").EmptyMessage("(nothing)").OnSelected(picked),
    ]);

    [TestMethod]
    public async Task SelectionPrompt_WhenShown_IsAComboboxWithItsList()
    {
        await using var app = await AccessibleTestApp.StartAsync(ctx => Palette(ctx, _ => { }), TestContext);

        var tree = await app.WaitForAsync("\"role\":\"combobox\"");

        StringAssert.Contains(tree, "\"role\":\"combobox\",\"label\":\"Command\",\"value\":\"\"");
        StringAssert.Contains(tree, "\"role\":\"option\",\"label\":\"open\",\"actions\":[\"click\"],\"selected\":true,\"pos\":1,\"size\":3");
        Assert.AreEqual(AccessibleTestApp.IdOf(tree, "\"role\":\"combobox\""), AccessibleTestApp.FocusIn(tree));
    }

    [TestMethod]
    public async Task SelectionPrompt_ArrowThenTyping_MovesFocusToTheOptionAndBack()
    {
        await using var app = await AccessibleTestApp.StartAsync(ctx => Palette(ctx, _ => { }), TestContext);
        var tree = await app.WaitForAsync("\"role\":\"combobox\"");
        var combobox = AccessibleTestApp.IdOf(tree, "\"role\":\"combobox\"");
        var save = AccessibleTestApp.IdOf(tree, "\"label\":\"save\"");

        app.Send("\x1b[B");
        Assert.AreEqual(save, AccessibleTestApp.FocusIn(await app.WaitForAsync($"\"focus\":{save}")));

        app.Send("s");
        var typed = await app.WaitForAsync("\"value\":\"s\"");
        Assert.AreEqual(combobox, AccessibleTestApp.FocusIn(typed));
    }

    [TestMethod]
    public async Task SelectionPrompt_NoMatches_ReportsAStatus()
    {
        await using var app = await AccessibleTestApp.StartAsync(ctx => Palette(ctx, _ => { }), TestContext);
        await app.WaitForAsync("\"role\":\"combobox\"");

        app.Send("x");

        StringAssert.Contains(await app.WaitForAsync("(nothing)"), "\"role\":\"status\",\"value\":\"(nothing)\"");
    }

    [TestMethod]
    public async Task SelectionPrompt_MatchesComeBack_KeepsFocusInTheFilter()
    {
        await using var app = await AccessibleTestApp.StartAsync(ctx => Palette(ctx, _ => { }), TestContext);
        await app.WaitForAsync("\"role\":\"combobox\"");

        app.Send("x");
        await app.WaitForAsync("(nothing)");
        app.Send("\x7f");
        await app.WaitForAsync("\"expanded\":true");
        app.Send("s");

        await app.WaitForAsync("\"value\":\"s\"");
    }

    [TestMethod]
    public async Task SelectionPrompt_ClickFromTheTerminal_PicksTheOption()
    {
        var picked = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var app = await AccessibleTestApp.StartAsync(ctx => Palette(ctx, item => picked.TrySetResult(item)), TestContext);
        var tree = await app.WaitForAsync("\"role\":\"combobox\"");

        app.Send($"\x1b[?508;4;0;{AccessibleTestApp.IdOf(tree, "\"label\":\"save as\"")};1y");

        Assert.AreEqual("save as", await picked.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task List_WithButtonAndCheckbox_DescribesEachOne()
    {
        await using var app = await AccessibleTestApp.StartAsync(ctx => ctx.Border(b =>
        [
            b.VStack(v => [v.Text("  Hello  "), v.Button("Go").OnClick(_ => { }), v.Checkbox(true, "Loud"), v.List(["one", "two"])])
        ]).Title(" Main "), TestContext);

        var tree = await app.WaitForAsync("\"role\":\"listbox\"");

        StringAssert.Contains(tree, "\"role\":\"group\",\"label\":\"Main\"");
        StringAssert.Contains(tree, "\"role\":\"text\",\"value\":\"Hello\"");
        StringAssert.Contains(tree, "\"role\":\"button\",\"label\":\"Go\"");
        StringAssert.Contains(tree, "\"role\":\"checkbox\",\"label\":\"Loud\"");
        StringAssert.Contains(tree, "\"checked\":true");
        StringAssert.Contains(tree, "\"role\":\"option\",\"label\":\"two\"");
        Assert.AreEqual(AccessibleTestApp.IdOf(tree, "\"role\":\"button\""), AccessibleTestApp.FocusIn(tree));
    }

    private async Task<string> TreeOfAsync(Func<RootContext, Hex1bWidget> builder, string text)
    {
        await using var app = await AccessibleTestApp.StartAsync(builder, TestContext);
        return await app.WaitForAsync(text);
    }

    [TestMethod]
    public async Task ControlsWithValues_WhenShown_SayTheirValues()
    {
        var tree = await TreeOfAsync(ctx => ctx.VStack(v =>
        [
            v.Slider(initialValue: 25, min: 0, max: 50, step: 5).AccessibleName("Volume"),
            v.Progress(67),
            v.Hyperlink("API", "https://example.com").OnClick(_ => { }),
            v.ToggleSwitch(["Dark", "Light"]),
            v.Picker(["Low", "High"], 0),
            v.Icon("x").OnClick(_ => { }) with { Label = "Remove" },
        ]), "\"role\":\"slider\"");

        StringAssert.Contains(tree, "\"role\":\"slider\",\"label\":\"Volume\"");
        StringAssert.Contains(tree, "\"num\":25,\"min\":0,\"max\":50,\"step\":5");
        StringAssert.Contains(tree, "\"role\":\"progressbar\",\"num\":67");
        StringAssert.Contains(tree, "\"role\":\"link\",\"label\":\"API\"");
        StringAssert.Contains(tree, "\"role\":\"radio\",\"label\":\"Dark\",\"actions\":[\"click\"],\"checked\":true,\"pos\":1,\"size\":2");
        StringAssert.Contains(tree, "\"orientation\":\"horizontal\"");
        StringAssert.Contains(tree, "\"role\":\"button\",\"label\":\"Low\"");
        StringAssert.Contains(tree, "\"has_popup\":\"listbox\"");
        StringAssert.Contains(tree, "\"role\":\"button\",\"label\":\"Remove\"");
    }

    [TestMethod]
    public async Task Slider_IncrementFromTheTerminal_MovesByOneStep()
    {
        await using var app = await AccessibleTestApp.StartAsync(
            ctx => ctx.Slider(initialValue: 25, min: 0, max: 50, step: 5), TestContext);
        var tree = await app.WaitForAsync("\"role\":\"slider\"");

        app.Send($"\x1b[?508;4;0;{AccessibleTestApp.IdOf(tree, "\"role\":\"slider\"")};5y");

        await app.WaitForAsync("\"num\":30");
    }

    [TestMethod]
    public async Task ToggleSwitch_RightArrow_MovesFocusToTheNextOption()
    {
        var selected = 0;
        await using var app = await AccessibleTestApp.StartAsync(
            ctx => ctx.ToggleSwitch(["Dark", "Light"], selected).OnSelectionChanged(e => selected = e.SelectedIndex), TestContext);
        var tree = await app.WaitForAsync("\"role\":\"radiogroup\"");
        var light = AccessibleTestApp.IdOf(tree, "\"label\":\"Light\"");

        app.Send("\x1b[C");

        await app.WaitForAsync($"\"focus\":{light}");
    }

    [TestMethod]
    public async Task MenuBar_OpenedWithEnter_ShowsAMenuWithTheFocusInIt()
    {
        await using var app = await AccessibleTestApp.StartAsync(ctx => ctx.VStack(v =>
        [
            v.MenuBar(m =>
            [
                m.Menu("&File", f => [f.MenuItem("&New"), f.Separator(), f.MenuItem("Save").Disabled()]),
                m.Menu("Help", h => [h.MenuItem("About")]),
            ]),
        ]), TestContext);
        var bar = await app.WaitForAsync("\"role\":\"menubar\"");
        StringAssert.Contains(bar, "\"role\":\"menuitem\",\"label\":\"File\"");
        StringAssert.Contains(bar, "\"has_popup\":\"menu\"");

        app.Send("\r");

        var menu = await app.WaitForAsync("\"role\":\"menu\",\"label\":\"File\"");
        StringAssert.Contains(menu, "\"expanded\":true");
        StringAssert.Contains(menu, "\"role\":\"menuitem\",\"label\":\"Save\",\"disabled\":true,\"pos\":2,\"size\":2");
        Assert.AreEqual(AccessibleTestApp.IdOf(menu, "\"label\":\"New\""), AccessibleTestApp.FocusIn(menu));
    }

    [TestMethod]
    public async Task TabPanel_Shown_ConnectsTheTabToItsPanel()
    {
        await using var app = await AccessibleTestApp.StartAsync(ctx => ctx.TabPanel(tp =>
        [
            tp.Tab("One", t => [t.Text("First")]),
            tp.Tab("Two", t => [t.Text("Second")]),
        ]), TestContext);
        var tree = await app.WaitForAsync("\"role\":\"tablist\"");

        StringAssert.Contains(tree, "\"role\":\"tabpanel\",\"label\":\"One\"");
        StringAssert.Contains(tree, "\"controls\":[");
        Assert.AreEqual(AccessibleTestApp.IdOf(tree, "\"label\":\"One\""), AccessibleTestApp.FocusIn(tree));

        app.Send($"\x1b[?508;4;0;{AccessibleTestApp.IdOf(tree, "\"label\":\"Two\"")};1y");

        await app.WaitForAsync("Second");
    }

    [TestMethod]
    public async Task Tree_ArrowKeys_MoveFocusAndExpand()
    {
        await using var app = await AccessibleTestApp.StartAsync(ctx => ctx.Tree(t =>
        [
            t.Item("src", s => [s.Item("app.cs"), s.Item("lib.cs")]),
            t.Item("docs"),
        ]).AccessibleName("Files"), TestContext);
        var tree = await app.WaitForAsync("\"role\":\"tree\"");
        StringAssert.Contains(tree, "\"role\":\"tree\",\"label\":\"Files\"");
        Assert.AreEqual(AccessibleTestApp.IdOf(tree, "\"label\":\"src\""), AccessibleTestApp.FocusIn(tree));

        app.Send("\x1b[C");

        var open = await app.WaitForAsync("\"label\":\"lib.cs\"");
        StringAssert.Contains(open, "\"level\":2");
        StringAssert.Contains(open, "\"expanded\":true");
    }

    [TestMethod]
    public async Task Table_MovingDown_FocusesTheRowWithItsCells()
    {
        object? focus = "Ann";
        IReadOnlyList<string> names = ["Ann", "Bo", "Cy"];
        await using var app = await AccessibleTestApp.StartAsync(ctx => ctx.Table(names)
            .RowKey(name => name).Header(h => [h.Cell("Name"), h.Cell("Length")])
            .Row((r, name, _) => [r.Cell(name), r.Cell($"{name.Length}")])
            .Focus(focus).OnFocusChanged(key => focus = key), TestContext);
        var tree = await app.WaitForAsync("\"role\":\"grid\"");
        StringAssert.Contains(tree, "\"rows\":4,\"cols\":2");
        StringAssert.Contains(tree, "\"role\":\"columnheader\",\"label\":\"Length\"");
        StringAssert.Contains(tree, "\"role\":\"row\",\"label\":\"Ann, 3\"");
        Assert.AreEqual(AccessibleTestApp.IdOf(tree, "\"label\":\"Ann, 3\""), AccessibleTestApp.FocusIn(tree));

        app.Send("\x1b[B");

        await app.WaitForAsync($"\"focus\":{AccessibleTestApp.IdOf(tree, "\"label\":\"Bo, 2\"")}");
    }

    [TestMethod]
    public async Task Editor_LongDocument_ShowsTheLinesInView()
    {
        var state = new EditorState(new Hex1bDocument(string.Join('\n', Enumerable.Range(1, 100).Select(i => $"line {i}"))));
        await using var app = await AccessibleTestApp.StartAsync(ctx => ctx.Editor(state).AccessibleName("Notes"), TestContext);

        var tree = await app.WaitForAsync("\"role\":\"textbox\"");

        StringAssert.Contains(tree, "\"label\":\"Notes\",\"value\":\"line 1\\nline 2\\n");
        StringAssert.Contains(tree, "\"description\":\"lines 1 to 24 of 100\"");
        StringAssert.Contains(tree, "\"multiline\":true");
        StringAssert.Contains(tree, "\"role\":\"scrollbar\"");

        app.Send("\x1b[B\x1b[C");
        await app.WaitForAsync("\"selection\":{\"anchor\":8,\"focus\":8}");
    }

    [TestMethod]
    public async Task Accordion_ArrowAndEnter_MovesBetweenHeadersAndOpensThem()
    {
        await using var app = await AccessibleTestApp.StartAsync(ctx => ctx.Accordion(a =>
        [
            a.Section(s => [s.Text("Content 1")]).Title("First"),
            a.Section(s => [s.Text("Content 2")]).Title("Second"),
        ]), TestContext);
        var tree = await app.WaitForAsync("\"label\":\"Second\"");
        StringAssert.Contains(tree, "\"role\":\"region\",\"label\":\"First\"");
        Assert.AreEqual(AccessibleTestApp.IdOf(tree, "\"role\":\"button\",\"label\":\"First\""), AccessibleTestApp.FocusIn(tree));

        app.Send("\x1b[B");
        await app.WaitForAsync($"\"focus\":{AccessibleTestApp.IdOf(tree, "\"label\":\"Second\"")}");
        app.Send("\r");
        await app.WaitForAsync("\"role\":\"region\",\"label\":\"Second\"");
    }

    [TestMethod]
    public async Task Calendar_Shown_IsAGridOfDays()
    {
        var tree = await TreeOfAsync(ctx => ctx.Calendar(2026, 3), "\"role\":\"grid\"");

        StringAssert.Contains(tree, "March");
        StringAssert.Contains(tree, "\"role\":\"columnheader\",\"label\":\"");
        StringAssert.Contains(tree, new DateOnly(2026, 3, 31).ToString("D", System.Globalization.CultureInfo.CurrentCulture));
    }

    [TestMethod]
    public async Task DatePicker_Opened_IsAGridWithTheFocusOnAYear()
    {
        await using var app = await AccessibleTestApp.StartAsync(ctx => ctx.VStack(v => [v.DatePicker()]), TestContext);
        await app.WaitForAsync("\"has_popup\":\"grid\"");

        app.Send("\r");

        var tree = await app.WaitForAsync("\"role\":\"gridcell\"");
        Assert.AreEqual(
            AccessibleTestApp.IdOf(tree, $"\"role\":\"gridcell\",\"label\":\"{DateTime.Today.Year}\""),
            AccessibleTestApp.FocusIn(tree));
        StringAssert.Contains(tree, "\"label\":\"Next years\"");
    }

    [TestMethod]
    public async Task ChartsAndMarkdown_WhenShown_SayWhatTheyShow()
    {
        var tree = await TreeOfAsync(ctx => ctx.VStack(v =>
        [
            v.BarChart([new ChartItem("Go", 8), new ChartItem("Rust", 4)]).Title("Repos").FixedHeight(4),
            v.Markdown("# Intro\n\nSome *text*.\n\n| A | B |\n|---|---|\n| 1 | 2 |"),
        ]), "\"role\":\"figure\"");

        StringAssert.Contains(tree, "\"role\":\"figure\",\"label\":\"Repos\"");
        StringAssert.Contains(tree, "\"label\":\"Rust: 4\"");
        StringAssert.Contains(tree, "\"role\":\"heading\",\"label\":\"Intro\"");
        StringAssert.Contains(tree, "\"role\":\"paragraph\",\"value\":\"Some text.\"");
        StringAssert.Contains(tree, "\"role\":\"table\"");
        StringAssert.Contains(tree, "\"role\":\"cell\",\"label\":\"2\"");
    }

    [TestMethod]
    public async Task ScrollPanel_ScrollDownFromTheTerminal_MovesAPage()
    {
        await using var app = await AccessibleTestApp.StartAsync(ctx => ctx.VScrollPanel(sp =>
            Enumerable.Range(1, 60).Select(i => sp.Text($"row {i}")).ToArray<Hex1bWidget>()), TestContext);
        var tree = await app.WaitForAsync("lines 1 to 24 of 60");

        app.Send($"\x1b[?508;4;0;{AccessibleTestApp.IdOf(tree, "\"Scrollable area\"")};9y");

        await app.WaitForAsync("lines 24 to 47 of 60");
    }

    [TestMethod]
    public async Task Splitter_IncrementFromTheTerminal_ResizesTheFirstPane()
    {
        await using var app = await AccessibleTestApp.StartAsync(
            ctx => ctx.HSplitter(ctx.Text("left"), ctx.Text("right"), leftWidth: 30), TestContext);
        var tree = await app.WaitForAsync("\"role\":\"separator\"");
        StringAssert.Contains(tree, "\"orientation\":\"vertical\"");

        app.Send($"\x1b[?508;4;0;{AccessibleTestApp.IdOf(tree, "\"role\":\"separator\"")};5y");

        await app.WaitForAsync("\"num\":32");
    }

    [TestMethod]
    public async Task Window_Opened_IsADialogWithACloseButton()
    {
        await using var app = await AccessibleTestApp.StartAsync(ctx => ctx.WindowPanel().Background(bg => bg.Button("Open").OnClick(e =>
            e.Windows.Open(e.Windows.Window(w => w.Button("Inside")).Title("Settings").Size(30, 8)))), TestContext);
        await app.WaitForAsync("\"label\":\"Open\"");

        app.Send("\r");

        var tree = await app.WaitForAsync("\"role\":\"dialog\"");
        StringAssert.Contains(tree, "\"role\":\"dialog\",\"label\":\"Settings\"");
        StringAssert.Contains(tree, "\"role\":\"button\",\"label\":\"Close\"");
        StringAssert.Contains(tree, "\"role\":\"button\",\"label\":\"Inside\"");
    }

    [TestMethod]
    public async Task Form_FieldWithAnError_IsInvalidAndSaysWhy()
    {
        await using var app = await AccessibleTestApp.StartAsync(ctx => ctx.Form(form =>
            [form.TextField("Name").Validate(value => value.Length > 2 ? ValidationResult.Valid : ValidationResult.Error("Too short"))]), TestContext);
        await app.WaitForAsync("\"role\":\"textbox\",\"label\":\"Name\"");

        app.Send("a");

        var tree = await app.WaitForAsync("\"invalid\":true");
        StringAssert.Contains(tree, "\"description\":\"Too short\"");
    }

    [TestMethod]
    public async Task Notification_Posted_IsAStatusWithItsButtons()
    {
        await using var app = await AccessibleTestApp.StartAsync(ctx => ctx.NotificationPanel(ctx.Button("Send").OnClick(e =>
            e.Context.Notifications.Post(new Notification("Saved", "All files")))), TestContext);
        await app.WaitForAsync("\"label\":\"Send\"");

        app.Send("\r");

        var tree = await app.WaitForAsync("\"role\":\"status\"");
        StringAssert.Contains(tree, "\"value\":\"Saved: All files\"");
        StringAssert.Contains(tree, "\"role\":\"button\",\"label\":\"Dismiss\"");
    }

    [TestMethod]
    public async Task Run_WhenTheTerminalSaysNo_SendsNoTree()
    {
        await using var app = await AccessibleTestApp.StartAsync(
            ctx => Palette(ctx, _ => { }), TestContext, supported: false);

        app.Send("s");
        await app.WaitForOutputAsync("s");

        Assert.IsFalse(app.Output.Contains("\x1b]508;", StringComparison.Ordinal));
        Assert.IsFalse(app.Output.Contains("\x1b[?2508h", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task Stop_AfterPublishing_TurnsTheModesOffBeforeLeavingTheScreen()
    {
        var app = await AccessibleTestApp.StartAsync(ctx => Palette(ctx, _ => { }), TestContext);
        await app.WaitForAsync("\"role\":\"combobox\"");

        app.Send("\x03");
        await app.DisposeAsync();

        var off = app.Output.IndexOf("\x1b[?2508l", StringComparison.Ordinal);
        Assert.IsTrue(off >= 0 && off < app.Output.LastIndexOf("\x1b[?1049l", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("\x1b[?508;2y", true)]
    [DataRow("\x1b[?2508;2$y", true)]
    [DataRow("\x1b[?62;22c", true)]
    [DataRow("\x1b[?1u", false)]
    [DataRow("\x1b[B", false)]
    [DataRow("y", false)]
    public void FromToken_AnyInput_TakesOnlyTheClientsMessages(string input, bool expected)
    {
        var token = TestSeq.Single(AnsiTokenizer.Tokenize(input));

        Assert.AreEqual(expected ? input : null, AccessibilityReport.FromToken(token)?.Sequence);
    }
}
