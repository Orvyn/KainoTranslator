using System.Globalization;
namespace ScreenTranslator.Models;

public static class InputValues
{
    public static bool Number(string input, out double value) =>
        double.TryParse(input.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    public static bool Seconds(string input, out double value) => Number(input, out value) && value is >= .1 and <= 5;
    public static bool Matches(string query, string source, string target, string notes)
    {
        var term = query.Trim();
        return term.Length == 0 || source.Contains(term, StringComparison.OrdinalIgnoreCase) ||
            target.Contains(term, StringComparison.OrdinalIgnoreCase) || notes.Contains(term, StringComparison.OrdinalIgnoreCase);
    }
}
