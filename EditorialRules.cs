using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace VietSpell.Probe
{
    internal sealed class PhraseRule
    {
        private static readonly Regex Spaces = new Regex(@"\s+", RegexOptions.CultureInvariant);
        private static readonly Regex Phrase = new Regex(@"\A\p{L}[\p{L}\p{M}]*(?: \p{L}[\p{L}\p{M}]*){0,3}\z", RegexOptions.CultureInvariant);

        internal PhraseRule(string wrong, string suggestion, string note = null)
        {
            Wrong = wrong;
            Suggestion = string.IsNullOrEmpty(suggestion) ? null : suggestion;
            Note = string.IsNullOrEmpty(note) ? null : note;
        }

        internal string Wrong { get; }
        internal string Suggestion { get; }
        internal string Note { get; }
        internal HashSet<string> ExcludedLeft { get; private set; }
        internal HashSet<string> ExcludedRight { get; private set; }

        internal static bool TryNormalize(string value, out string normalized)
        {
            normalized = string.Empty;
            if (value == null)
                return true;
            foreach (char c in value)
                if (char.IsControl(c) || c == '\u2028' || c == '\u2029')
                    return false;
            try { normalized = Spaces.Replace(value.Trim().Normalize(NormalizationForm.FormC), " "); }
            catch (ArgumentException) { return false; }
            return normalized.Length <= 40 && (normalized.Length == 0 || Phrase.IsMatch(normalized));
        }

        internal static bool TryCreate(string wrong, string suggestion, string note, out PhraseRule rule)
        {
            rule = null;
            if (!TryNormalize(wrong, out wrong) || wrong.Length == 0 || !TryNormalize(suggestion, out suggestion) ||
                string.Equals(wrong, suggestion, StringComparison.OrdinalIgnoreCase) ||
                (note != null && (note.Length > 110 || note.Any(c => char.IsControl(c) || c == '\u2028' || c == '\u2029'))))
                return false;
            rule = new PhraseRule(wrong, suggestion, note);
            return true;
        }

        internal static bool TryParse(string line, out PhraseRule rule, bool journalism = false)
        {
            string[] columns = line.Split('\t');
            rule = null;
            if (columns.Length < 3 || columns.Length > (journalism ? 5 : 3) ||
                !TryCreate(columns[0], columns[1], columns[2], out PhraseRule parsed))
                return false;
            for (int i = 3; i < columns.Length; ++i)
            {
                string flag = columns[i];
                bool left = flag.StartsWith("!L:", StringComparison.Ordinal);
                if (left ? parsed.ExcludedLeft != null : !flag.StartsWith("!R:", StringComparison.Ordinal) || parsed.ExcludedRight != null)
                    return false;
                var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string value in flag.Substring(3).Split(','))
                    if (!TryNormalize(value, out string token) || token.Length == 0 || token.IndexOf(' ') >= 0 || !excluded.Add(token))
                        return false;
                if (left) parsed.ExcludedLeft = excluded;
                else parsed.ExcludedRight = excluded;
            }
            rule = parsed;
            return true;
        }
    }

    internal sealed class PhraseRules
    {
        private readonly Node root = new Node();

        internal static readonly Lazy<PhraseRules> Local = new Lazy<PhraseRules>(() =>
        {
            try
            {
                using (Stream stream = typeof(PhraseRules).Assembly.GetManifestResourceStream("VietSpell.JournalismRules.tsv"))
                {
                    if (stream == null) return null;
                    using (var reader = new StreamReader(stream, VietSpellFiles.Utf8))
                        return Read(reader);
                }
            }
            catch (FormatException) { return null; }
            catch (Exception error) when (VietSpellFiles.IsFileError(error)) { return null; }
        });

        internal PhraseRules(IEnumerable<PhraseRule> rules)
        {
            foreach (PhraseRule rule in rules)
            {
                Node node = root;
                foreach (string word in rule.Wrong.Split(' '))
                {
                    if (!node.Children.TryGetValue(word, out Node child))
                        node.Children.Add(word, child = new Node());
                    node = child;
                }
                node.Rule = rule;
            }
        }

        internal static PhraseRules Read(TextReader reader)
        {
            var rules = new List<PhraseRule>();
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (string line; (line = reader.ReadLine()) != null;)
            {
                if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("#", StringComparison.Ordinal))
                    continue;
                if (!PhraseRule.TryParse(line, out PhraseRule rule, journalism: true) || rule.Note == null || !keys.Add(rule.Wrong))
                    throw new FormatException("Invalid or duplicate journalism rule: " + line);
                rules.Add(rule);
            }
            if (rules.Count == 0) throw new FormatException("No journalism rules.");
            return new PhraseRules(rules);
        }

        internal IEnumerable<TypoMatch> Find(string text, FindingChannel channel)
        {
            // The Word adapter excludes the entire paragraph for field/object markers.
            if (text.IndexOf('\u0013') >= 0 || text.IndexOf('\u0014') >= 0 || text.IndexOf('\u0015') >= 0 ||
                text.IndexOf('\ufffc') >= 0)
                yield break;

            int codeCursor = 0;
            int delimiter = 0;
            Match previous = Match.Empty;
            for (Match start = VietnameseRules.Word.Match(text); start.Success; previous = start, start = start.NextMatch())
            {
                while (codeCursor < start.Index)
                {
                    if (text[codeCursor++] != '`') continue;
                    int length = 1;
                    while (codeCursor < text.Length && text[codeCursor] == '`')
                    {
                        ++codeCursor;
                        ++length;
                    }
                    if (delimiter == length) delimiter = 0;
                    else if (delimiter == 0) delimiter = length;
                }
                if (delimiter != 0 || !Eligible(start) || !root.Children.TryGetValue(Key(start), out Node node))
                    continue;
                Match word = start;
                while (true)
                {
                    int end = word.Index + word.Length;
                    if (node.Rule != null &&
                        !Excluded(node.Rule.ExcludedLeft, previous, previous.Index + previous.Length, start.Index) &&
                        !ExcludedRight(node.Rule.ExcludedRight, word, end))
                    {
                        string suggestion = node.Rule.Suggestion;
                        if (suggestion != null && char.IsUpper(text[start.Index]))
                            suggestion = char.ToUpperInvariant(suggestion[0]) + suggestion.Substring(1);
                        yield return new TypoMatch(start.Index, end, suggestion, null, channel, suggestion == null, node.Rule.Note);
                    }
                    if (node.Children.Count == 0) break;
                    word = word.NextMatch();
                    if (!word.Success || !VietnameseRules.HasSpaceBetween(text, end, word.Index) || !Eligible(word) ||
                        !node.Children.TryGetValue(Key(word), out node)) break;
                }
            }

            bool Excluded(HashSet<string> excluded, Match neighbor, int gapStart, int gapEnd) =>
                excluded != null && neighbor.Success && VietnameseRules.HasSpaceBetween(text, gapStart, gapEnd) &&
                Eligible(neighbor) && excluded.Contains(Key(neighbor));
            bool ExcludedRight(HashSet<string> excluded, Match word, int end)
            {
                if (excluded == null) return false;
                Match next = word.NextMatch();
                return Excluded(excluded, next, end, next.Index);
            }

            string Key(Match match) => match.Value.Normalize(NormalizationForm.FormC);
            bool Eligible(Match match) => !VietnameseRules.IsJoinedToken(text, match) &&
                !SupplementaryWordAt(match.Index - 2) && !SupplementaryWordAt(match.Index + match.Length);
            bool SupplementaryWordAt(int i)
            {
                if (i < 0 || i + 1 >= text.Length || !char.IsSurrogatePair(text, i)) return false;
                UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(text, i);
                return category <= UnicodeCategory.OtherNumber || category == UnicodeCategory.ConnectorPunctuation;
            }
        }

        internal static IEnumerable<TypoMatch> Merge(string text, IEnumerable<TypoMatch> standard,
            PhraseRules personal, PhraseRules editorial, bool includeEditorialHints = true)
        {
            if (personal == null && editorial == null) return standard;
            return MergeEditorial();

            IEnumerable<TypoMatch> MergeEditorial()
            {
                // Do not materialize the standard scan unless an extra rule actually matches.
                List<TypoMatch> baseline = null;
                List<TypoMatch> additions = null;
                Add(personal, FindingChannel.Personal, 0);
                int personalCount = additions?.Count ?? 0;
                Add(editorial, FindingChannel.Editorial, personalCount);
                if (additions == null)
                {
                    foreach (TypoMatch hit in baseline ?? standard) yield return hit;
                    yield break;
                }

                int i = 0, j = personalCount;
                foreach (TypoMatch hit in baseline)
                {
                    while ((i < personalCount && additions[i].Start < hit.Start) ||
                           (j < additions.Count && additions[j].Start < hit.Start))
                        yield return Next();
                    yield return hit;
                }
                while (i < personalCount || j < additions.Count) yield return Next();

                TypoMatch Next() => j == additions.Count || (i < personalCount && additions[i].Start < additions[j].Start)
                    ? additions[i++] : additions[j++];

                void Add(PhraseRules source, FindingChannel channel, int priorCount)
                {
                    if (source == null) return;
                    int baselineIndex = 0, personalIndex = 0;
                    TypoMatch? pending = null;
                    foreach (TypoMatch hit in source.Find(text, channel))
                    {
                        if (channel == FindingChannel.Editorial && hit.IsHint && !includeEditorialHints) continue;
                        if (baseline == null) baseline = new List<TypoMatch>(standard);
                        if (pending.HasValue && hit.Start > pending.Value.Start)
                        {
                            (additions ?? (additions = new List<TypoMatch>())).Add(pending.Value);
                            pending = null;
                        }
                        if (additions != null && additions.Count > priorCount && additions[additions.Count - 1].End > hit.Start)
                            continue;
                        if (Overlaps(baseline, baseline.Count, ref baselineIndex, hit) ||
                            (priorCount > 0 && Overlaps(additions, priorCount, ref personalIndex, hit)))
                            continue;
                        pending = hit; // At equal start, the trie emits shorter rules first.
                    }
                    if (pending.HasValue) (additions ?? (additions = new List<TypoMatch>())).Add(pending.Value);
                }
            }
        }

        private static bool Overlaps(List<TypoMatch> values, int count, ref int i, TypoMatch hit)
        {
            while (i < count && values[i].End <= hit.Start) ++i;
            return i < count && values[i].Start < hit.End;
        }

        private sealed class Node
        {
            internal readonly Dictionary<string, Node> Children = new Dictionary<string, Node>(StringComparer.OrdinalIgnoreCase);
            internal PhraseRule Rule;
        }
    }

    internal static class FindingPresentation
    {
        internal static string Label(FindingChannel channel, bool hint)
        {
            switch (channel)
            {
                case FindingChannel.Context: return "Ngữ cảnh";
                case FindingChannel.Editorial: return hint ? "Nhắc nghĩa" : "Biên tập";
                case FindingChannel.Personal: return hint ? "Cá nhân · Nhắc nghĩa" : "Cá nhân";
                default: return "Chính tả";
            }
        }

        internal static string BadgeLabel(FindingChannel channel, bool hint) =>
            Label(channel, channel != FindingChannel.Personal && hint);

        internal static string Narrator(FindingChannel channel, bool hint) => channel == FindingChannel.Personal && hint
            ? "[Cá nhân] [Nhắc nghĩa]" : "[" + Label(channel, hint) + "]";

        internal static string CopyLine(int number, string original, string suggestion, string context, bool isHint, string note)
        {
            string caption = number.ToString("00", CultureInfo.InvariantCulture);
            if (isHint) return $"{caption}. {original} — {note ?? "Nhắc nghĩa"}";
            if (suggestion != null) return $"{caption}. {original} → {suggestion}";
            return $"{caption}. {(string.IsNullOrEmpty(context) ? original : context)}";
        }
    }
}
