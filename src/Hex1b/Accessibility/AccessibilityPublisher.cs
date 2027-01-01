using System.Text;
using Hex1b.Input;
using Osc508;

namespace Hex1b.Accessibility;

/// <summary>
/// Publishes an app's accessibility tree to the terminal with OSC 508, and carries out the actions that come back.
/// </summary>
/// <remarks>
/// Used from the app's own loop only. The client's output is collected here, because only the app knows when it can
/// write between frames, so every call that can produce output is followed by <see cref="TakeOutput"/>.
/// </remarks>
internal sealed class AccessibilityPublisher
{
    private readonly StringBuilder _output = new();
    private readonly Queue<ActionRequest> _actions = new();
    private readonly AccessibilityTreeBuilder _builder = new();
    private readonly string _name;
    private readonly Client _client;

    internal AccessibilityPublisher(string name)
    {
        _name = name;
        _client = new Client(name, text => _output.Append(text)) { OnAction = _actions.Enqueue };
    }

    /// <summary>Whether something is reading the tree, so that a frame needs to be published.</summary>
    internal bool Wanted => _client.Wanted;

    /// <summary>Whether the terminal has answered everything that was sent, so that no reply is still on its way.</summary>
    internal bool Drained => _client.Drained;

    /// <summary>Why the last tree wasn't sent, or <see langword="null"/> if it was.</summary>
    internal TreeError? Error { get; private set; }

    internal void Start() => _client.Start();

    internal void Stop() => _client.Close(TimeSpan.Zero);

    internal void Publish(Hex1bNode? root, Hex1bNode? focused, int width, int height)
    {
        if (_client.Wanted)
            Error = _client.Publish(_builder.Build(root, focused, _name, width, height));
    }

    internal async Task ReceiveAsync(AccessibilityReport report, Func<InputBindingActionContext> createContext)
    {
        _client.Feed(report.Sequence);
        while (_actions.TryDequeue(out var action))
        {
            if (_builder.HandlerFor(action.Key) is { } handler)
                await handler(action, createContext());
        }
    }

    internal string TakeOutput()
    {
        var output = _output.ToString();
        _output.Clear();
        return output;
    }
}
