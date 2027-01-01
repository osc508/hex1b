using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Hex1b.Widgets;

namespace Hex1b.Tests;

/// <summary>
/// A running app on a stand-in for a terminal that supports OSC 508 and has a screen reader attached.
/// </summary>
internal sealed partial class AccessibleTestApp : IHex1bTerminalPresentationAdapter
{
    private readonly bool _supported;
    private readonly Channel<byte[]> _input = Channel.CreateUnbounded<byte[]>();
    private readonly StringBuilder _output = new();
    private readonly CancellationTokenSource _cancellation;
    private int _read;
    private int _answered;
    private Hex1bTerminal? _terminal;
    private Task _run = Task.CompletedTask;

    private AccessibleTestApp(bool supported, CancellationToken cancellationToken)
    {
        _supported = supported;
        _cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    }

    public static Task<AccessibleTestApp> StartAsync(
        Func<RootContext, Hex1bWidget> builder, TestContext context, bool supported = true)
    {
        var app = new AccessibleTestApp(supported, context.CancellationToken);
        app._terminal = Hex1bTerminal.CreateBuilder().WithHex1bApp(builder).WithPresentation(app).Build();
        app._run = app._terminal.RunAsync(app._cancellation.Token);
        return Task.FromResult(app);
    }

    public string Output
    {
        get
        {
            lock (_output)
                return _output.ToString();
        }
    }

    public void Send(string input) => _input.Writer.TryWrite(Encoding.UTF8.GetBytes(input));

    /// <summary>Returns the first update that contains <paramref name="text"/> and hasn't been read yet.</summary>
    public async Task<string> WaitForAsync(string text)
    {
        for (var tries = 0; tries < 500; tries++)
        {
            foreach (var update in Updates().Skip(_read))
            {
                _read++;
                if (update.Contains(text, StringComparison.Ordinal))
                    return update;
            }
            await Task.Delay(20, _cancellation.Token);
        }
        throw new TimeoutException($"No update contains {text}. Got:\n{string.Join('\n', Updates())}");
    }

    public async Task WaitForOutputAsync(string text)
    {
        for (var tries = 0; tries < 500 && !Output.Contains(text, StringComparison.Ordinal); tries++)
            await Task.Delay(20, _cancellation.Token);
    }

    /// <summary>Returns the id of the node in <paramref name="update"/> that contains <paramref name="text"/>.</summary>
    public static int IdOf(string update, string text)
    {
        var end = update.IndexOf(text, StringComparison.Ordinal);
        Assert.IsTrue(end >= 0, $"{text} isn't in {update}");
        return Number(update, "{\"id\":", update.LastIndexOf("{\"id\":", end, StringComparison.Ordinal));
    }

    public static int FocusIn(string update) => Number(update, "\"focus\":", 0);

    private static int Number(string update, string name, int from)
    {
        var start = update.IndexOf(name, from, StringComparison.Ordinal) + name.Length;
        var end = update.IndexOfAny([',', '}'], start);
        return int.Parse(update[start..end], CultureInfo.InvariantCulture);
    }

    // A long update comes in chunks, and all of them but the last say m=1.
    private List<string> Updates()
    {
        var updates = new List<string>();
        var data = new StringBuilder();
        foreach (Match match in UpdateSequence().Matches(Output))
        {
            data.Append(match.Groups[2].Value);
            if (match.Groups[1].Value.Split(':').Contains("m=1"))
                continue;
            updates.Add(Encoding.UTF8.GetString(
                Convert.FromBase64String(data.ToString().PadRight((data.Length + 3) / 4 * 4, '='))));
            data.Clear();
        }
        return updates;
    }

    [GeneratedRegex(@"\x1b\]508;(t=update[^;]*);([^\x1b\x07]*)")]
    private static partial Regex UpdateSequence();

    [GeneratedRegex(@"\x1b\[\?2508\$p|\x1b\[c|\x1b\[\?2508h")]
    private static partial Regex Question();

    public ValueTask WriteOutputAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
    {
        lock (_output)
        {
            _output.Append(Encoding.UTF8.GetString(data.Span));
            foreach (var question in Question().Matches(_output.ToString()).Skip(_answered))
            {
                _answered++;
                if (question.Value.EndsWith('c'))
                    Send("\x1b[?62;22c");
                else if (question.Value.EndsWith('h'))
                    Send("\x1b[?508;1;1;4;65536;1000000;7;111;222;333y\x1b[?508;2y");
                else if (_supported)
                    Send("\x1b[?2508;2$y");
            }
        }
        return ValueTask.CompletedTask;
    }

    public async ValueTask<ReadOnlyMemory<byte>> ReadInputAsync(CancellationToken ct = default)
        => await _input.Reader.WaitToReadAsync(ct) && _input.Reader.TryRead(out var data)
            ? data
            : ReadOnlyMemory<byte>.Empty;

    public int Width => 90;
    public int Height => 24;
    public TerminalCapabilities Capabilities => TerminalCapabilities.Minimal;
    public bool AnswersProtocolQueriesDirectly => true;
    public event Action<int, int>? Resized { add { } remove { } }
    public event Action? Disconnected { add { } remove { } }
    public ValueTask FlushAsync(CancellationToken ct = default) => ValueTask.CompletedTask;
    public ValueTask EnterRawModeAsync(CancellationToken ct = default) => ValueTask.CompletedTask;
    public ValueTask ExitRawModeAsync(CancellationToken ct = default) => ValueTask.CompletedTask;
    public (int Row, int Column) GetCursorPosition() => (0, 0);

    public async ValueTask DisposeAsync()
    {
        Send("\x03");
        // Leaves by itself on Ctrl+C. Terminal disposal also disposes this presentation, which has nothing left to do.
        if (_terminal is not { } terminal)
            return;
        _terminal = null;
        await _run.WaitAsync(TimeSpan.FromSeconds(10));
        await terminal.DisposeAsync();
        _cancellation.Dispose();
    }
}
