using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace VietSpell.Probe
{
    internal sealed class OovCompound
    {
        private static readonly string[] OnsetPairs = { "s/x", "ch/tr", "l/n", "r/d", "r/gi", "d/gi", "c/k", "ng/ngh", "g/gh" };
        private static readonly string[] CodaPairs = { "c/t", "n/ng", "ch/nh", "m/n" };
        private readonly VietnameseLexicon lexicon;
        private readonly HashSet<string> properNames = new HashSet<string>(StringComparer.Ordinal);

        internal OovCompound(VietnameseLexicon lexicon) { this.lexicon = lexicon; }
        internal VietnameseLexicon Lexicon => lexicon;


        internal static IEnumerable<TypoMatch> FindAll(VietnameseRules rules, OovCompound oov, string paragraph)
        {
            if (oov == null)
            {
                foreach (TypoMatch match in rules.Find(paragraph)) yield return match;
                yield break;
            }
            var tier1 = new List<TypoMatch>();
            foreach (TypoMatch match in rules.Find(paragraph))
            {
                if (match.Suggestion == null)
                {
                    // The added phonotactics must not override attested spellings such as huỡn.
                    string original = paragraph.Substring(match.Start, match.End - match.Start);
                    if (oov.lexicon.Lookup(VietnameseCanonical.Key(original)) >= VietnameseLexicon.FirstId &&
                        !VietnameseSyllable.IsSuspect(original, char.IsUpper(original[0]), checkNewPhonotactics: false))
                        continue;
                }
                tier1.Add(match);
            }
            int index = 0;
            foreach (TypoMatch match in oov.Find(paragraph, tier1))
            {
                while (index < tier1.Count && tier1[index].End <= match.Start)
                    yield return tier1[index++];
                yield return match;
            }
            while (index < tier1.Count) yield return tier1[index++];
        }
        internal void ObserveNames(string paragraph)
        {
            for (Match word = VietnameseRules.Word.Match(paragraph); word.Success; word = word.NextMatch())
                if (char.IsUpper(paragraph[word.Index]) && VietnameseRules.HasLowerTail(paragraph, word, true) &&
                    !VietnameseRules.IsSentenceStart(paragraph, word.Index) && !VietnameseRules.IsJoinedToken(paragraph, word))
                    properNames.Add(VietnameseCanonical.Key(word.Value));
        }

        internal IEnumerable<TypoMatch> Find(string paragraph, IReadOnlyList<TypoMatch> tier1)
        {
            var tokens = new List<Token>();
            int priorEnd = 0, group = 0, occupied = 0;
            for (Match word = VietnameseRules.Word.Match(paragraph); word.Success; word = word.NextMatch())
            {
                int end = word.Index + word.Length;
                if (tokens.Count != 0 && !VietnameseRules.HasSpaceBetween(paragraph, priorEnd, word.Index)) ++group;
                priorEnd = end;
                while (occupied < tier1.Count && tier1[occupied].End <= word.Index) ++occupied;
                if (occupied < tier1.Count && tier1[occupied].Start < end || VietnameseRules.IsJoinedToken(paragraph, word))
                {
                    ++group;
                    continue;
                }
                bool capital = char.IsUpper(paragraph[word.Index]);
                if (!VietnameseRules.HasLowerTail(paragraph, word, true) || capital &&
                    (!VietnameseRules.IsSentenceStart(paragraph, word.Index) || IsFollowedByCapital(paragraph, word, end)))
                {
                    ++group;
                    continue;
                }
                string key = VietnameseCanonical.Key(word.Value);
                if (!LooksVietnamese(key, out bool marked))
                {
                    ++group;
                    continue;
                }
                tokens.Add(new Token(word.Index, end, group, lexicon.Lookup(key), marked, key, capital));
            }

            for (int i = 0; i < tokens.Count; ++i)
            {
                Token token = tokens[i];
                if (token.Id != VietnameseLexicon.Unknown || !token.Marked || properNames.Contains(token.Key)) continue;
                int best = VietnameseLexicon.Unknown, bestStart = 0, bestEnd = 0;
                string replacement = null;
                // Across all eligible contexts, the replacement syllable itself must be unique.
                for (int size = 2; size <= 3 && best >= 0; ++size)
                    for (int lo = Math.Max(0, i - size + 1); lo <= i && lo + size <= tokens.Count && best >= 0; ++lo)
                    {
                        int hi = lo + size - 1;
                        if (tokens[lo].Group != token.Group || tokens[hi].Group != token.Group ||
                            Covered(tokens, lo, hi)) continue;
                        int a = tokens[lo].Id, b = tokens[lo + 1].Id, c = size == 3 ? tokens[hi].Id : 0;
                        if ((a == 0 ? 1 : 0) + (b == 0 ? 1 : 0) + (size == 3 && c == 0 ? 1 : 0) != 1) continue;
                        foreach (int id in size == 2 ? lexicon.PairCandidates(i == lo ? b : a, i == lo)
                            : lexicon.TripleCandidates(a, b, c, i - lo))
                        {
                            if (id == best) continue;
                            string candidate = lexicon.Word(id);
                            if (!LooksVietnamese(candidate, out _) || !Edit(token.Key, candidate)) continue;
                            if (best != VietnameseLexicon.Unknown)
                            {
                                best = -1;
                                break;
                            }
                            best = id;
                            replacement = candidate;
                            bestStart = tokens[lo].Start;
                            bestEnd = tokens[hi].End;
                        }
                    }
                if (best <= 0) continue;
                if (token.Capital) replacement = char.ToUpperInvariant(replacement[0]) + replacement.Substring(1);
                yield return new TypoMatch(token.Start, token.End, replacement,
                    paragraph.Substring(bestStart, bestEnd - bestStart) + " → " +
                    paragraph.Substring(bestStart, token.Start - bestStart) + replacement +
                    paragraph.Substring(token.End, bestEnd - token.End));
            }
        }

        private bool Covered(List<Token> tokens, int lo, int hi)
        {
            int group = tokens[lo].Group;
            if (lo > 0 && tokens[lo - 1].Group == group && lexicon.HasPair(tokens[lo - 1].Id, tokens[lo].Id) ||
                hi + 1 < tokens.Count && tokens[hi + 1].Group == group && lexicon.HasPair(tokens[hi].Id, tokens[hi + 1].Id))
                return true;
            // An attested phrase covering either outside boundary competes with the proposed grouping.
            return lo > 0 && tokens[lo - 1].Group == group && lexicon.HasTriple(tokens[lo - 1].Id, tokens[lo].Id, tokens[lo + 1].Id) ||
                hi + 1 < tokens.Count && tokens[hi + 1].Group == group && lexicon.HasTriple(tokens[hi - 1].Id, tokens[hi].Id, tokens[hi + 1].Id);
        }

        private static bool IsFollowedByCapital(string text, Match word, int end)
        {
            Match next = word.NextMatch();
            return next.Success && char.IsUpper(text[next.Index]) && VietnameseRules.HasSpaceBetween(text, end, next.Index);
        }

        private static bool LooksVietnamese(string key, out bool marked)
        {
            marked = false;
            foreach (char c in key.Normalize(NormalizationForm.FormD))
            {
                if (c >= 'a' && c <= 'z' && c != 'f' && c != 'j' && c != 'w' && c != 'z') continue;
                if (c != 'đ' && !VietnameseCanonical.IsTone(c) && !VietnameseCanonical.IsShape(c)) return false;
                marked = true;
            }
            return true;
        }

        private static bool Edit(string a, string b)
        {
            if (a == b) return false;
            if (DistanceOne(a, b)) return true;
            foreach (string pair in OnsetPairs)
                if (Swap(a, b, pair, false)) return true;
            foreach (string pair in CodaPairs)
                if (Swap(a, b, pair, true)) return true;
            // Tone changes and a single Telex vowel-shape edit, optionally with a different tone.
            string at = WithoutTone(a), bt = WithoutTone(b);
            return at == bt || DistanceOne(at, bt) && WithoutShape(at) == WithoutShape(bt);
        }

        private static string WithoutTone(string value) => Strip(value.Normalize(NormalizationForm.FormD), true);
        private static string WithoutShape(string value) => Strip(value, false);
        private static string Strip(string value, bool tone)
        {
            var result = new StringBuilder(value.Length);
            foreach (char c in value)
                if (!(tone ? VietnameseCanonical.IsTone(c) : VietnameseCanonical.IsShape(c))) result.Append(c);
            return result.ToString();
        }

        private static bool Swap(string a, string b, string pair, bool suffix)
        {
            int slash = pair.IndexOf('/');
            int right = pair.Length - slash - 1;
            return Swap(a, b, pair, 0, slash, slash + 1, right, suffix) ||
                   Swap(b, a, pair, 0, slash, slash + 1, right, suffix);
        }

        private static bool Swap(string a, string b, string pair, int x, int xn, int y, int yn, bool suffix)
        {
            int rest = a.Length - xn;
            return rest >= 0 && rest == b.Length - yn &&
                string.CompareOrdinal(a, suffix ? rest : 0, pair, x, xn) == 0 &&
                string.CompareOrdinal(b, suffix ? rest : 0, pair, y, yn) == 0 &&
                string.CompareOrdinal(a, suffix ? 0 : xn, b, suffix ? 0 : yn, rest) == 0;
        }

        private static bool DistanceOne(string a, string b)
        {
            if (a.Length > b.Length) return DistanceOne(b, a);
            if (b.Length - a.Length > 1) return false;
            int i = 0;
            while (i < a.Length && a[i] == b[i]) ++i;
            if (a.Length != b.Length)
                return string.CompareOrdinal(a, i, b, i + 1, a.Length - i) == 0;
            return i < a.Length && (string.CompareOrdinal(a, i + 1, b, i + 1, a.Length - i - 1) == 0 ||
                i + 1 < a.Length && a[i] == b[i + 1] && a[i + 1] == b[i] &&
                string.CompareOrdinal(a, i + 2, b, i + 2, a.Length - i - 2) == 0);
        }

        private readonly struct Token
        {
            internal readonly int Start, End, Group, Id;
            internal readonly bool Marked, Capital;
            internal readonly string Key;
            internal Token(int start, int end, int group, int id, bool marked, string key, bool capital)
            {
                Start = start; End = end; Group = group; Id = id; Marked = marked; Key = key; Capital = capital;
            }
        }
    }
}
