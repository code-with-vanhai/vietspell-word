using System.Globalization;

namespace VietSpell.Probe
{
    internal readonly struct IssueSnippet
    {
        internal readonly string Before;
        internal readonly string After;

        private IssueSnippet(string before, string after)
        {
            Before = before;
            After = after;
        }

        // Limit display context only. The issue and its Word/UTF-16 positions remain verbatim.
        internal static IssueSnippet From(string paragraph, int start, int end)
        {
            int left = start;
            while (left > 0 && start - left < 25 && !IsBoundary(paragraph[left - 1]))
                --left;
            int right = end;
            while (right < paragraph.Length && right - end < 26 && !IsBoundary(paragraph[right]))
                ++right;
            bool cutLeft = left > 0 && !IsBoundary(paragraph[left - 1]);
            bool cutRight = right < paragraph.Length && !IsBoundary(paragraph[right]);
            if (cutLeft)
            {
                if (!char.IsWhiteSpace(paragraph[left - 1]))
                {
                    int snapped = left;
                    while (snapped < start && !char.IsWhiteSpace(paragraph[snapped]))
                        ++snapped;
                    while (snapped < start && char.IsWhiteSpace(paragraph[snapped]))
                        ++snapped;
                    if (snapped < start)
                        left = snapped;
                }
                else
                {
                    while (left < start && char.IsWhiteSpace(paragraph[left]))
                        ++left;
                }
                while (left < start && (char.IsLowSurrogate(paragraph[left]) || IsMark(paragraph[left])))
                    ++left;
            }
            if (cutRight)
            {
                if (!char.IsWhiteSpace(paragraph[right]))
                {
                    int snapped = right;
                    while (snapped > end && !char.IsWhiteSpace(paragraph[snapped - 1]))
                        --snapped;
                    while (snapped > end && char.IsWhiteSpace(paragraph[snapped - 1]))
                        --snapped;
                    if (snapped > end)
                        right = snapped;
                }
                else
                {
                    while (right > end && char.IsWhiteSpace(paragraph[right - 1]))
                        --right;
                }
                while (right > end && (char.IsLowSurrogate(paragraph[right]) || IsMark(paragraph[right])))
                    --right;
            }
            return new IssueSnippet((cutLeft ? "…" : "") + paragraph.Substring(left, start - left),
                paragraph.Substring(end, right - end) + (cutRight ? "…" : ""));
        }

        private static bool IsBoundary(char ch) => ch == '\n' || ch == '\r' || ch == '\u0007' || ch == '\u000b' || ch == '\t';

        private static bool IsMark(char ch)
        {
            var category = char.GetUnicodeCategory(ch);
            return category == UnicodeCategory.NonSpacingMark || category == UnicodeCategory.SpacingCombiningMark ||
                category == UnicodeCategory.EnclosingMark;
        }
    }
}
