using Hex1b.Accessibility;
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
