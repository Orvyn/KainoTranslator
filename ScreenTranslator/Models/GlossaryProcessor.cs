using System.IO;
using System.Text.RegularExpressions;
namespace ScreenTranslator.Models;
public static class GlossaryProcessor
{
    public static GlossaryEntry? FindSpeakerEntry(string? name, IReadOnlyList<GlossaryEntry> glossary) =>
        string.IsNullOrWhiteSpace(name) ? null : glossary.FirstOrDefault(e =>
        string.Equals(e.SourceTerm.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));

    public static bool Asian(char c) => c is >= '\u3040' and <= '\u30ff' or >= '\u3400' and <= '\u9fff' or >= '\uf900' and <= '\ufaff';
    public static string ProtectTerms(string body, IReadOnlyList<GlossaryEntry> glossary, out List<(string Placeholder, string Replacement)> restore)
    {
        restore = new();
        var used = new bool[body.Length];
        var edits = new List<(int Start, int Length, string Marker)>();
        foreach (var entry in glossary.OrderByDescending(e => e.SourceTerm.Trim().Length))
        {
            var term = entry.SourceTerm.Trim();
            if (term.Length == 0 || !body.Contains(term, StringComparison.OrdinalIgnoreCase)) continue;
            bool Edge(char c) => !Asian(c) && (char.IsLetterOrDigit(c) || c == '_');
            var pattern = (Edge(term[0]) ? @"(?<![\p{L}\p{M}\p{N}_])" : "") + Regex.Escape(term) +
                        (Edge(term[^1]) ? @"(?![\p{L}\p{M}\p{N}_])" : "");
            foreach (Match m in Regex.Matches(body, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                if (Array.IndexOf(used, true, m.Index, m.Length) >= 0) continue;
                Array.Fill(used, true, m.Index, m.Length);
                var marker = "⟦" + restore.Count + "⟧";
                if (body.Contains(marker)) throw new InvalidDataException("Конфликт меток глоссария.");
                restore.Add((marker, string.IsNullOrWhiteSpace(entry.TargetTerm) ? m.Value : entry.TargetTerm.Trim()));
                edits.Add((m.Index, m.Length, marker));
            }
        }
        foreach (var x in edits.OrderByDescending(x => x.Start)) body = body.Remove(x.Start, x.Length).Insert(x.Start, x.Marker);
        return body;
    }
    public static string RestoreTerms(string text, List<(string Placeholder, string Replacement)> restore)
    {
        if (restore.Count == 0) return text;
        var seen = new HashSet<int>();
        var result = Regex.Replace(text, @"⟦\s*(\d+)\s*⟧", m =>
        {
            if (!int.TryParse(m.Groups[1].Value, out int i) || i >= restore.Count) return m.Value;
            seen.Add(i); return restore[i].Replacement;
        });
        if (seen.Count != restore.Count || Regex.IsMatch(result, @"⟦\s*\d+\s*⟧")) throw new InvalidDataException("Сервис изменил метки глоссария.");
        return result;
    }
}
