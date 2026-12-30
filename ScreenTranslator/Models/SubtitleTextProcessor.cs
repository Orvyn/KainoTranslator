using System.Text.RegularExpressions;
namespace ScreenTranslator.Models;
public static class SubtitleTextProcessor
{
    public static (string? Speaker, string Body) SplitSpeakerAndBody(string rawText,
        IReadOnlyList<GlossaryEntry>? glossary = null, bool noSpeaker = false)
    {
        var lines = rawText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        string? speaker = null;
        if (!noSpeaker && lines.Count > 1 && lines[0].Length <= 40)
        {
            string first = lines[0], name = first.TrimEnd(':', '：', ' ');
            if (name.Length > 0 && (name != first || LikelySpeaker(lines) || (glossary != null && GlossaryProcessor.FindSpeakerEntry(name, glossary) != null)))
            { speaker = name; lines.RemoveAt(0); }
        }
        var body = Regex.Replace(string.Join("\n", lines), @"(?<=[ぁ-ヿ㐀-鿿。、！？])\n(?=[ぁ-ヿ㐀-鿿。、！？])", "");
        return (speaker, Regex.Replace(body, @"\s+", " ").Trim());
    }
    // Unmarked labels are ambiguous. Require a name-like first line and a
    // sentence following it, so short menu choices and wrapped prose stay intact.
    static bool LikelySpeaker(IReadOnlyList<string> lines)
    {
        if (lines.Count < 2 || lines[0].Length > 30) return false;
        var first = lines[0];
        var next = lines[1];
        bool quoted = "「『“\"«".Contains(next[0]);
        if (quoted && Regex.IsMatch(first, @"^[ぁ-ヿ㐀-鿿々·・]{1,10}$")) return true;
        if (!quoted && (!char.IsUpper(next[0]) || !Regex.IsMatch(lines[^1], @"[.!?…]$"))) return false;
        if (Regex.IsMatch(first, @"^(The|This|That|You|We|She|He|They|It|My|Your|Our|And|But|If|Open|Save|Load|Exit|Cancel|Yes|No|Items|Options|Settings|Back|Continue|New Game|Game Over)$", RegexOptions.IgnoreCase)) return false;
        return Regex.IsMatch(first, @"^\p{Lu}\p{Ll}+(?:[-'’ ]\p{Lu}\p{Ll}+){0,2}$");
    }
    // Preserve independent short labels while allowing wrapped speech to flow.
    public static bool SeparateRows(string[] rows, IReadOnlyList<GlossaryEntry> glossary, bool noSpeaker)
    {
        if (rows.Length < 2) return false;
        if (!noSpeaker && (rows[0].EndsWith(':') || rows[0].EndsWith('：') ||
            GlossaryProcessor.FindSpeakerEntry(rows[0], glossary) != null)) return false;
        return rows.All(row => row.Length is > 0 and <= 28 && row.Count(char.IsWhiteSpace) <= 3 &&
            !Regex.IsMatch(row, @"[.,;:，。、「」…！!？?]$") &&
            !char.IsLower(row[0])) &&
            (rows.Length >= 3 || rows.All(row => !row.Any(char.IsWhiteSpace) && row.Length <= 14));
    }
    public static string Combine(string? speaker, string body) => string.IsNullOrWhiteSpace(speaker) ? body : speaker + "\n" + body;
    public static string NormalizeForComparison(string text) => Regex.Replace(text.Trim(), @"[ \t]+", " ");
    public static bool LooksPlausible(string s) => s.Any(char.IsLetterOrDigit);
}
