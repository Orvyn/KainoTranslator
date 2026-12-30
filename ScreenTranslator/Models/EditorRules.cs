namespace ScreenTranslator.Models;

public static class EditorRules
{
    public static string ProcessId(string? value)
    {
        var name = value?.Trim() ?? "";
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    public static bool SameGame(string? a, string? b) =>
        string.Equals(ProcessId(a), ProcessId(b), StringComparison.OrdinalIgnoreCase);

    public static string Shortcut(string value)
    {
        var parts = value.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length < 2) return value.Trim().ToUpperInvariant();
        var mods = parts[..^1].Select(x => x.ToUpperInvariant() switch
        {
            "CONTROL" => "CTRL", "WINDOWS" => "WIN", var name => name
        }).Distinct().OrderBy(x => x, StringComparer.Ordinal);
        return string.Join("+", mods.Append(parts[^1].ToUpperInvariant()));
    }

    public static int BadTerm(IEnumerable<GlossaryEntry> rows)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int index = 0;
        foreach (var row in rows)
        {
            index++;
            var source = row.SourceTerm?.Trim() ?? "";
            if (source.Length == 0 && string.IsNullOrWhiteSpace(row.TargetTerm) && string.IsNullOrWhiteSpace(row.Notes)) continue;
            if (source.Length == 0 || !seen.Add(source)) return index;
        }
        return 0;
    }

    public static bool TryInterval(string text, out int ms)
    {
        ms = 0;
        if (!InputValues.Seconds(text, out double seconds)) return false;
        ms = (int)Math.Round(seconds * 1000, MidpointRounding.AwayFromZero);
        return true;
    }
}
