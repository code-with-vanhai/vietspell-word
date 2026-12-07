using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace VietSpell.Probe
{
    // Uses .NET UTF-16 offsets. Only the Word adapter may translate them to Word positions.
    internal sealed class VietnameseRules
    {
        internal static readonly Regex Word = new Regex(
            @"(?<![\p{L}\p{M}\p{N}\p{Pc}])\p{L}[\p{L}\p{M}]*(?![\p{L}\p{M}\p{N}\p{Pc}])",
            RegexOptions.CultureInvariant);
        private readonly Dictionary<string, Dictionary<string, Rule>> entries =
            new Dictionary<string, Dictionary<string, Rule>>(StringComparer.OrdinalIgnoreCase);

        internal static readonly Lazy<VietnameseRules> Local = new Lazy<VietnameseRules>(() =>
        {
            using (Stream stream = typeof(VietnameseRules).Assembly.GetManifestResourceStream("VietSpell.VietnameseRules.tsv"))
            {
                if (stream == null)
                    throw new InvalidOperationException("Không tìm thấy bộ luật chính tả tiếng Việt trong bản thử.");
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                    return new VietnameseRules(reader);
            }
        });

        internal VietnameseRules(TextReader reader)
        {
            for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
            {
                if (line.Length == 0 || line[0] == '#')
                    continue;
                AddRule(line);
            }
        }

        private void AddRule(string line)
        {
            string[] columns = line.Split('\t');
            if (columns.Length != 2 || string.IsNullOrWhiteSpace(columns[0]) || string.IsNullOrWhiteSpace(columns[1]))
                throw new InvalidOperationException("Sai định dạng bộ luật chính tả tiếng Việt.");
            string correct = columns[1].Normalize(NormalizationForm.FormC);
            string[] fixes = correct.Split(' ');
            if (fixes.Length != 2 || fixes[0].Length == 0 || fixes[1].Length == 0)
                throw new InvalidOperationException("Bộ luật yêu cầu cụm hai tiếng.");

            string[] words;
            if (columns[0] == "@repeat-last")
                words = new[] { fixes[0], fixes[1] + fixes[1][fixes[1].Length - 1] };
            else
            {
                if (columns[0][0] == '@')
                    throw new InvalidOperationException("Không nhận diện được loại luật VietSpell.");
                words = columns[0].Normalize(NormalizationForm.FormC).Split(' ');
                if (words.Length != 2 || words[0].Length == 0 || words[1].Length == 0)
                    throw new InvalidOperationException("Bộ luật yêu cầu cụm hai tiếng.");
            }

            bool firstChanged = !string.Equals(words[0], fixes[0], StringComparison.OrdinalIgnoreCase);
            bool lastChanged = !string.Equals(words[1], fixes[1], StringComparison.OrdinalIgnoreCase);
            if (!firstChanged && !lastChanged)
                throw new InvalidOperationException("Luật VietSpell không có phần cần đổi.");
            var rule = firstChanged && lastChanged ? new Rule(correct, SpanKind.Pair)
                : firstChanged ? new Rule(fixes[0], SpanKind.First) : new Rule(fixes[1], SpanKind.Last);

            if (!entries.TryGetValue(words[0], out Dictionary<string, Rule> endings))
            {
                endings = new Dictionary<string, Rule>(StringComparer.OrdinalIgnoreCase);
                entries.Add(words[0], endings);
            }
            endings.Add(words[1], rule);
        }

        internal IEnumerable<TypoMatch> Find(string paragraph)
        {
            Match current = Word.Match(paragraph);
            while (current.Success)
            {
                Match next = current.NextMatch();
                int end = current.Index + current.Length;
                bool startsUpper = char.IsUpper(paragraph[current.Index]);
                bool joinedToTitle = next.Success && char.IsUpper(paragraph[next.Index]) &&
                    HasSpaceBetween(paragraph, end, next.Index);
                if (!IsJoinedToken(paragraph, current) &&
                    (!startsUpper || (!joinedToTitle && IsSentenceStart(paragraph, current.Index))))
                {
                    string token = current.Value;
                    if (next.Success && HasSpaceBetween(paragraph, end, next.Index) &&
                        HasLowerTail(paragraph, current, true) && HasLowerTail(paragraph, next, false) &&
                        !IsJoinedToken(paragraph, next) &&
                        entries.TryGetValue(token.Normalize(NormalizationForm.FormC), out Dictionary<string, Rule> endings) &&
                        endings.TryGetValue(next.Value.Normalize(NormalizationForm.FormC), out Rule rule))
                    {
                        string replacement = rule.Suggestion;
                        if (startsUpper && rule.Span != SpanKind.Last)
                            replacement = char.ToUpperInvariant(replacement[0]) + replacement.Substring(1);
                        yield return new TypoMatch(rule.Span == SpanKind.Last ? next.Index : current.Index,
                            rule.Span == SpanKind.First ? end : next.Index + next.Length, replacement);
                        current = next.NextMatch();
                        continue;
                    }
                    if (VietnameseSyllable.IsSuspect(token, startsUpper))
                        yield return new TypoMatch(current.Index, end, null);
                }
                current = next;
            }
        }

        internal static bool IsSentenceStart(string text, int index)
        {
            for (int i = index - 1; i >= 0; --i)
            {
                char c = text[i];
                if (c == '\r' || c == '\n' || c == '.' || c == '!' || c == '?' || c == '…')
                    return true;
                if (!char.IsWhiteSpace(c) && c != '(' && c != '[' && c != '“' && c != '‘' && c != '"')
                    return false;
            }
            return true;
        }

        internal static bool IsJoinedToken(string text, Match word)
        {
            int start = word.Index;
            int end = start + word.Length;
            return (start > 1 && IsConnector(text[start - 1]) &&
                    (char.IsLetterOrDigit(text[start - 2]) || (text[start - 1] == '/' && text[start - 2] == '/'))) ||
                (end + 1 < text.Length && IsConnector(text[end]) && char.IsLetterOrDigit(text[end + 1]));
        }

        private static bool IsConnector(char c) => c == '-' || c == '\u2011' ||
            c == '/' || c == '\\' || c == '.' || c == '@' || c == '\'' || c == '’';

        internal static bool HasSpaceBetween(string text, int end, int start)
        {
            if (end == start)
                return false;
            for (int i = end; i < start; ++i)
                if (text[i] != ' ' && text[i] != '\u00a0')
                    return false;
            return true;
        }

        internal static bool HasLowerTail(string text, Match word, bool allowInitialCapital)
        {
            for (int i = word.Index + (allowInitialCapital ? 1 : 0); i < word.Index + word.Length; ++i)
                if (char.IsUpper(text[i]))
                    return false;
            return true;
        }

        private readonly struct Rule
        {
            internal Rule(string suggestion, SpanKind span) { Suggestion = suggestion; Span = span; }
            internal string Suggestion { get; }
            internal SpanKind Span { get; }
        }

        private enum SpanKind { First, Last, Pair }
    }

    internal enum FindingChannel
    {
        Spelling = 0,
        Context = 1,
        Editorial = 2,
        Personal = 3
    }

    internal readonly struct TypoMatch
    {
        internal TypoMatch(int start, int end, string suggestion, string context = null,
            FindingChannel channel = FindingChannel.Spelling, bool isHint = false, string note = null)
        {
            Start = start;
            End = end;
            Suggestion = suggestion;
            Context = context;
            Channel = channel;
            IsHint = isHint;
            Note = note;
        }

        internal int Start { get; }
        internal int End { get; }
        internal string Suggestion { get; }
        internal string Context { get; }
        internal FindingChannel Channel { get; }
        internal bool IsHint { get; }
        internal string Note { get; }
    }
}
