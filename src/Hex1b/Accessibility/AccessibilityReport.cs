using Hex1b.Input;
using Hex1b.Tokens;

namespace Hex1b.Accessibility;

/// <summary>
/// A message from the terminal for the OSC 508 client, queued with the app's input so that it is handled in order.
/// </summary>
internal sealed record AccessibilityReport(string Sequence) : Hex1bEvent
{
    /// <summary>
    /// Returns the message in <paramref name="token"/>, or <see langword="null"/> when it isn't one that the client
    /// needs: a private message with the final byte <c>y</c>, a DA1 reply, or an inbound OSC 508.
    /// </summary>
    internal static AccessibilityReport? FromToken(AnsiToken token) => token switch
    {
        UnrecognizedSequenceToken { Sequence: var sequence }
            when sequence.StartsWith("\x1b[?", StringComparison.Ordinal) && sequence[^1] is 'y' or 'c'
            => new AccessibilityReport(sequence),
        OscToken { Command: "508" } osc => new AccessibilityReport(AnsiTokenSerializer.Serialize(osc)),
        _ => null
    };
}
