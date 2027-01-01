namespace Hex1b.Accessibility;

/// <summary>
/// A chart or legend that can say in words what it shows.
/// </summary>
internal interface IAccessibleChart
{
    string? Title { get; }

    /// <summary>Returns one line for each thing that the chart shows, such as "March: 12".</summary>
    IEnumerable<string> Describe();
}
