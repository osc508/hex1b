using System.Globalization;
using Osc508;

namespace Hex1b.Accessibility;

/// <summary>
/// Puts the values of charts into words.
/// </summary>
internal static class ChartText
{
    internal static string Format(double value, Func<double, string>? format = null)
        => format?.Invoke(value) ?? value.ToString("#,0.##", CultureInfo.CurrentCulture);

    /// <summary>
    /// Describes one category. The names of the series are left out if there is only one without a name.
    /// </summary>
    internal static string Describe(
        string label, IReadOnlyList<string> names, IReadOnlyList<double> values, Func<double, string>? format)
    {
        var parts = values.Select((value, i) => i < names.Count && names[i].Length > 0
            ? $"{names[i]} {Format(value, format)}"
            : Format(value, format));
        var text = string.Join(", ", parts);
        return LabelText.OneLine(label.Length == 0 ? text : $"{label}: {text}");
    }

    internal static string DescribePart(string label, double value, double total)
        => LabelText.OneLine(
            $"{label}: {Format(value)}, {(value / total).ToString("P0", CultureInfo.CurrentCulture)}");
}
