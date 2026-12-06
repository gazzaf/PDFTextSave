using System;
using System.Text;
using System.Text.RegularExpressions;

internal static class SentenceLines
{
    private static readonly Regex ListStart = new Regex(
        @"^(?:[\u2022\u25CF\u25AA*]\s*|[-\u2013\u2014]\s+|(?:\d+(?:\.\d+)*[.)]|\d+(?:\.\d+)+|[A-Za-z][.)]|\([A-Za-z0-9]+(?:\.\d+)*\))\s+)",
        RegexOptions.CultureInvariant);
    private static readonly Regex Abbreviation = new Regex(
        @"(?:^|\s)(?:Mr|Mrs|Ms|Mx|Dr|Prof|Rev|St|e\.g|i\.e)\.$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    public static string Join(string text)
    {
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var result = new StringBuilder(text.Length);
        result.Append(lines[0]);
        for (int index = 1; index < lines.Length; index++)
        {
            string next = lines[index].TrimStart();
            if (ContinuesSentence(lines[index - 1].TrimEnd(), next))
            {
                while (result.Length > 0 && (result[result.Length - 1] == ' ' || result[result.Length - 1] == '\t'))
                    result.Length--;
                result.Append(' ').Append(next);
            }
            else
            {
                result.AppendLine().Append(lines[index]);
            }
        }
        return result.ToString();
    }

    private static bool ContinuesSentence(string previous, string next)
    {
        if (previous.Length == 0 || next.Length == 0 || ListStart.IsMatch(next))
            return false;

        // Isolated headings and ruled lines often have no terminal punctuation.
        if (!Regex.IsMatch(previous, @"[\p{Ll}\p{Nd}]")) return false;

        string ending = previous.TrimEnd('"', '\'', '\u2019', '\u201D', ')', ']', '}');
        if (ending.Length == 0) return false;
        char last = ending[ending.Length - 1];
        return ".!?:\u2026".IndexOf(last) < 0 || (last == '.' && Abbreviation.IsMatch(ending));
    }
}
