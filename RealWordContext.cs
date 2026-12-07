using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace VietSpell.Probe
{
    internal sealed class RealWordContext
    {
        // Primary Noisy Channel & Anti-FP gate thresholds (natural log units / corpus counts).
        private const float Lambda = 1.0f;
        private const float WinningMarginDelta = 4.5f;
        private const float AmbiguityMarginDelta = 1.8f;
        private const float Tier1ACost = 0.0f;
        private const float Tier1BCost = 1.8f;
        private const float ShapeAndToneCost = 2.8f;
        private const int TargetMinSupportLexicon = 5;
        private const int TargetMinSupportCorpus = 15;
        private const int TargetMinSupportHighPmi = 6;
        private const float MinCollocationPmiLexicon = 2.5f;
        private const float MinCollocationPmiCorpus = 3.2f;
        private const float MinCollocationPmiRare = 4.5f;
        private const float VetoPreservePmi = 2.5f;
        private const int VetoBigramSoft = 8;
        private const int VetoBigramHard = 30;
        private const int VetoOverrideRatio = 25;
        private const int VetoTrigramCount = 3;
        private const int VetoLexiconBigramCount = 3;

        private static readonly char[] AllTones = { '\0', '\u0300', '\u0301', '\u0303', '\u0309', '\u0323' };

        private static readonly string[] ValidOnsets =
        {
            "ngh", "ch", "gh", "gi", "kh", "ng", "nh", "ph", "qu", "th", "tr",
            "b", "c", "d", "đ", "g", "h", "k", "l", "m", "n", "p", "r", "s", "t", "v", "x"
        };

        private static readonly HashSet<string> ValidCodas = new HashSet<string>(StringComparer.Ordinal)
        {
            "", "c", "ch", "m", "n", "ng", "nh", "p", "t"
        };

        private static readonly HashSet<string> DuplicateFunctionWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "của", "và", "các", "những", "đang", "sẽ", "cũng", "vẫn", "nhưng",
            "hoặc", "tuy", "nếu", "thì", "vì", "bởi", "rằng", "mỗi", "để"
        };
        private static readonly string[] TelexClusters =
            { "iee", "yee", "uyee", "eeng", "eenh", "eech", "oong", "oonh", "ooch" };

        private static readonly (string Wrong, string Right)[] StructuralOnsets =
            { ("c", "k"), ("k", "c"), ("g", "gh"), ("gh", "g"), ("ng", "ngh"), ("ngh", "ng") };

        private static readonly (char Wrong, char Right)[] HornRepairs =
        {
            ('o', 'ơ'), ('ò', 'ờ'), ('ó', 'ớ'), ('ỏ', 'ở'), ('õ', 'ỡ'), ('ọ', 'ợ'),
            ('u', 'ư'), ('ù', 'ừ'), ('ú', 'ứ'), ('ủ', 'ử'), ('ũ', 'ữ'), ('ụ', 'ự')
        };

        // Valid parallel regional/historical Vietnamese spelling variants that must not be flagged in context.
        private static readonly Dictionary<string, string> ParallelVariants = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "xẩy", "xảy" }, { "xảy", "xẩy" },
            { "gởi", "gửi" }, { "gửi", "gởi" },
            { "bẩy", "bảy" }, { "bảy", "bẩy" }
        };

        // Q1 (Diacritic OOV via N-gram -> Spelling) and Q2 (Scoped ASCII OOV via N-gram -> Context) gates.
        private const float OovMarginStrong = 2.5f;
        private const float OovMarginStrict = 3.0f;
        private const int OovLexMinSupport = 10;
        private const float OovLexMinPmi = 2.0f;
        private const int OovCorpusMinSupport = 20;
        private const float OovCorpusMinPmi = 2.5f;
        private const int OovTrigramMinSupport = 4;
        private const int OovTrigramMinBigramSum = 15;
        private const int OovFunctionMinSupport = 40;
        private const float OovFunctionMinPmi = 0.8f;
        private const int AsciiOovMinSupport = 50;
        private const float AsciiOovMinPmi = 5.0f;

        private readonly VietnameseLexicon lexicon;
        private readonly VietnameseNgram ngram;
        private readonly bool includeContext;
        private readonly HashSet<string> properNames = new HashSet<string>(StringComparer.Ordinal);

        internal RealWordContext(VietnameseLexicon lexicon, VietnameseNgram ngram, bool includeContext = true)
        {
            this.lexicon = lexicon ?? throw new ArgumentNullException(nameof(lexicon));
            this.ngram = ngram;
            this.includeContext = includeContext && ngram != null;
        }

        internal static IEnumerable<TypoMatch> FindAll(
            VietnameseRules rules,
            OovCompound oov,
            RealWordContext context,
            string paragraph)
        {
            var primary = new List<TypoMatch>(OovCompound.FindAll(rules, oov, paragraph));
            VietnameseLexicon lexicon = context?.lexicon ?? oov?.Lexicon;
            if (lexicon != null)
                for (int i = 0; i < primary.Count; ++i)
                {
                    TypoMatch match = primary[i];
                    if (match.Suggestion != null)
                        continue;
                    string suggestion = RepairStructure(paragraph.Substring(match.Start, match.End - match.Start), lexicon);
                    if (suggestion != null)
                        primary[i] = new TypoMatch(match.Start, match.End, suggestion, match.Context, match.Channel);
                }
            if (context == null)
            {
                foreach (TypoMatch match in primary)
                    yield return match;
                yield break;
            }

            int index = 0;
            foreach (TypoMatch match in context.Find(paragraph, primary))
            {
                while (index < primary.Count && primary[index].End <= match.Start)
                    yield return primary[index++];
                yield return match;
            }
            while (index < primary.Count)
                yield return primary[index++];
        }

        private static string RepairStructure(string original, VietnameseLexicon lexicon)
        {
            string word = original.ToLowerInvariant().Normalize(NormalizationForm.FormC);
            int best = VietnameseLexicon.Unknown;
            for (int i = 1; i < word.Length && best >= 0; ++i)
            {
                if (word[i - 1] == word[i])
                    Consider(word.Remove(i, 1));
                bool missingOHorn = "ưừứửữự".IndexOf(word[i - 1]) >= 0;
                bool missingUHorn = "ơờớởỡợ".IndexOf(word[i]) >= 0;
                if (missingOHorn || missingUHorn)
                {
                    int pos = missingOHorn ? i : i - 1;
                    int lo = missingOHorn ? 0 : 6;
                    for (int j = lo; j < lo + 6; ++j)
                        if (HornRepairs[j].Wrong == word[pos])
                            Consider(word.Substring(0, pos) + HornRepairs[j].Right + word.Substring(pos + 1));
                }
            }
            if (word[0] == 'i' && word.Length > 1 && "êềếểễệ".IndexOf(word[1]) >= 0)
                Consider("y" + word.Substring(1));
            string decomposed = null;
            foreach (var onset in StructuralOnsets)
                if (word.StartsWith(onset.Wrong, StringComparison.Ordinal) && word.Length > onset.Wrong.Length &&
                    IsBaseVowel((decomposed ?? (decomposed = word.Normalize(NormalizationForm.FormD)))[onset.Wrong.Length]))
                    Consider(onset.Right + word.Substring(onset.Wrong.Length));

            if (best < VietnameseLexicon.FirstId)
                return null;
            string replacement = lexicon.Word(best);
            return char.IsUpper(original[0]) ? char.ToUpperInvariant(replacement[0]) + replacement.Substring(1) : replacement;

            void Consider(string candidate)
            {
                if (best < 0)
                    return;
                string key = VietnameseCanonical.Key(candidate);
                int id = lexicon.Lookup(key);
                if (id >= VietnameseLexicon.FirstId && id != best &&
                    !VietnameseSyllable.IsSuspect(key, false) && ParseSyllable(key, out _, out _, out _, out _, out _))
                    best = best == VietnameseLexicon.Unknown ? id : -1;
            }
        }

        internal void ObserveNames(string paragraph)
        {
            for (var word = VietnameseRules.Word.Match(paragraph); word.Success; word = word.NextMatch())
                if (char.IsUpper(paragraph[word.Index]) && VietnameseRules.HasLowerTail(paragraph, word, true) &&
                    !VietnameseRules.IsSentenceStart(paragraph, word.Index) && !VietnameseRules.IsJoinedToken(paragraph, word))
                    properNames.Add(VietnameseCanonical.Key(word.Value));
        }

        internal IEnumerable<TypoMatch> Find(string paragraph, IReadOnlyList<TypoMatch> occupied)
        {
            if (string.IsNullOrEmpty(paragraph))
                yield break;

            int length = paragraph.Length;
            int pos = 0;
            int occIndex = 0;
            var clauseTokens = new List<ClauseToken>();

            while (pos < length)
            {
                while (pos < length && IsClauseBoundary(paragraph[pos]))
                    ++pos;
                int clauseStart = pos;
                while (pos < length && !IsClauseBoundary(paragraph[pos]))
                    ++pos;
                int clauseEnd = pos;
                if (clauseEnd <= clauseStart)
                    continue;

                clauseTokens.Clear();
                TokenizeClause(paragraph, clauseStart, clauseEnd, occupied, ref occIndex, clauseTokens);
                if (clauseTokens.Count < 2)
                    continue;

                foreach (TypoMatch match in EvaluateClause(paragraph, clauseTokens))
                    yield return match;
            }
        }

        private void TokenizeClause(
            string paragraph,
            int clauseStart,
            int clauseEnd,
            IReadOnlyList<TypoMatch> occupied,
            ref int occIndex,
            List<ClauseToken> output)
        {
            // Collect non-whitespace raw spans within the clause.
            var rawSpans = new List<(int Start, int End)>();
            int i = clauseStart;
            while (i < clauseEnd)
            {
                while (i < clauseEnd && char.IsWhiteSpace(paragraph[i]))
                    ++i;
                int s = i;
                while (i < clauseEnd && !char.IsWhiteSpace(paragraph[i]))
                    ++i;
                int e = i;
                // Trim outer single quotes / guillemets without disturbing internal apostrophes.
                while (s < e && IsWrapperQuote(paragraph[s]))
                    ++s;
                while (e > s && IsWrapperQuote(paragraph[e - 1]))
                    --e;
                if (e > s)
                    rawSpans.Add((s, e));
            }

            if (rawSpans.Count == 0)
                return;

            // Pre-check leading capital for clause-initial multi-word proper names.
            var startsUpper = new bool[rawSpans.Count];
            for (int k = 0; k < rawSpans.Count; ++k)
                startsUpper[k] = char.IsUpper(paragraph[rawSpans[k].Start]);

            for (int k = 0; k < rawSpans.Count; ++k)
            {
                int s = rawSpans[k].Start;
                int e = rawSpans[k].End;
                while (occIndex < occupied.Count && occupied[occIndex].End <= s)
                    ++occIndex;
                bool isOccupied = occIndex < occupied.Count && occupied[occIndex].Start < e;

                string raw = paragraph.Substring(s, e - s);
                if (IsPureSymbolOrEmoji(raw))
                    continue;

                if (IsNumericToken(raw))
                {
                    output.Add(new ClauseToken(s, e, VietnameseLexicon.Number, false, false, false, null));
                    continue;
                }

                if (isOccupied)
                {
                    // Mask higher-priority finding with UNK so neighbors are not distorted by an already-flagged typo.
                    output.Add(new ClauseToken(s, e, VietnameseLexicon.Unknown, false, false, false, null));
                    continue;
                }

                if (!IsPlainWord(raw) || IsJoinedSpan(paragraph, s, e))
                {
                    output.Add(new ClauseToken(s, e, VietnameseLexicon.Unknown, false, false, false, null));
                    continue;
                }

                bool hasUpperTail = false;
                for (int c = 1; c < raw.Length; ++c)
                {
                    if (char.IsUpper(raw[c]))
                    {
                        hasUpperTail = true;
                        break;
                    }
                }

                if (hasUpperTail)
                {
                    output.Add(new ClauseToken(s, e, VietnameseLexicon.Capital, false, false, false, null));
                    continue;
                }

                bool capital = startsUpper[k];
                if (capital && (k > 0 || !VietnameseRules.IsSentenceStart(paragraph, s) ||
                    (k + 1 < rawSpans.Count && startsUpper[k + 1])))
                {
                    output.Add(new ClauseToken(s, e, VietnameseLexicon.Capital, false, false, false, null));
                    continue;
                }

                string key = VietnameseCanonical.Key(raw);
                int id = lexicon.Lookup(key);
                if (id >= VietnameseLexicon.FirstId)
                {
                    bool native = ParseSyllable(key, out _, out _, out _, out _, out bool hasDiacritic);
                    // Preserve real syllable ID in seq so Title Case headings do not break neighboring n-gram context.
                    bool eligible = native && !properNames.Contains(key);
                    output.Add(new ClauseToken(s, e, id, eligible, hasDiacritic, capital, key, false));
                }
                else if (IsAscii(raw))
                {
                    // Keep English sentinel in seq so adjacent English spans remain protected for all neighbors.
                    bool native = ParseSyllable(key, out _, out _, out _, out _, out bool hasDiacritic);
                    bool eligible = (native && !hasDiacritic || IsDoubledAsciiTail(key)) && !properNames.Contains(key);
                    output.Add(new ClauseToken(s, e, VietnameseLexicon.English, eligible, false, capital, key, true));
                }
                else
                {
                    bool native = ParseSyllable(key, out _, out _, out _, out _, out bool hasDiacritic);
                    bool eligible = native && hasDiacritic && !properNames.Contains(key);
                    output.Add(new ClauseToken(s, e, VietnameseLexicon.Unknown, eligible, hasDiacritic, capital, key, true));
                }
            }
        }

        private IEnumerable<TypoMatch> EvaluateClause(string paragraph, List<ClauseToken> tokens)
        {
            int n = tokens.Count;
            bool clauseHasVietDiacritic = false;
            for (int i = 0; i < n; ++i)
            {
                if (tokens[i].HasDiacritic)
                {
                    clauseHasVietDiacritic = true;
                    break;
                }
            }

            var seq = new int[n + 2];
            seq[0] = VietnameseLexicon.Bos;
            for (int i = 0; i < n; ++i)
                seq[i + 1] = tokens[i].Id;
            seq[n + 1] = VietnameseLexicon.Eos;

            var candidates = clauseHasVietDiacritic && ngram != null ? new Dictionary<int, float>() : null;
            int lastFlaggedIndex = -2;

            for (int i = 0; i < n; ++i)
            {
                ClauseToken tok = tokens[i];
                // Avoid cascading overlapping edits on immediately adjacent words unless independent.
                if (i == lastFlaggedIndex + 1)
                    continue;

                int idx = i + 1;
                int leftId = seq[idx - 1];
                int rightId = seq[idx + 1];

                if (i > 0 && !tok.Capital && leftId == tok.Id && tok.Id >= VietnameseLexicon.FirstId &&
                    !tokens[i - 1].Capital && DuplicateFunctionWords.Contains(tok.Key) &&
                    VietnameseRules.HasSpaceBetween(paragraph, tokens[i - 1].End, tok.Start) &&
                    (seq[idx - 2] < VietnameseLexicon.FirstId || !lexicon.HasPair(seq[idx - 2], tok.Id)))
                {
                    lastFlaggedIndex = i;
                    yield return new TypoMatch(tok.Start, tok.End, null, $"Lặp từ: {tok.Key} {tok.Key} → {tok.Key}");
                    continue;
                }

                if (!clauseHasVietDiacritic)
                    continue;

                if (tok.IsOov)
                {
                    if (tok.Id == VietnameseLexicon.English && !tok.Capital && !properNames.Contains(tok.Key) &&
                        TryEvaluateTelex(tok, leftId, rightId, out TypoMatch telex))
                    {
                        lastFlaggedIndex = i;
                        yield return telex;
                        continue;
                    }
                    if (!tok.Eligible || ngram == null)
                        continue;
                    if (tok.HasDiacritic)
                    {
                        // Q1: Diacritic OOV via N-gram (Spelling channel, runs regardless of includeContext).
                        if (TryEvaluateDiacriticOov(paragraph, tokens, seq, i, idx, leftId, rightId, candidates, out TypoMatch oovMatch))
                        {
                            lastFlaggedIndex = i;
                            yield return oovMatch;
                        }
                    }
                    else if (includeContext)
                    {
                        // Q2: Scoped ASCII OOV via N-gram (Context channel, requires includeContext == true).
                        if (TryEvaluateAsciiOov(paragraph, tokens, seq, i, idx, leftId, rightId, candidates, out TypoMatch asciiMatch))
                        {
                            lastFlaggedIndex = i;
                            yield return asciiMatch;
                        }
                    }
                    continue;
                }
                if (!tok.Eligible || !includeContext || tok.Id < VietnameseLexicon.FirstId)
                    continue;

                // Require at least one real Vietnamese neighbor in the clause.
                if (leftId < VietnameseLexicon.FirstId && rightId < VietnameseLexicon.FirstId)
                    continue;

                // Protect ASCII syllables inside English spans (e.g. "no error", "data center").
                if (!tok.HasDiacritic)
                {
                    if (leftId == VietnameseLexicon.English || rightId == VietnameseLexicon.English)
                        continue;
                    bool hasMarkedNeighbor = (i > 0 && tokens[i - 1].HasDiacritic) ||
                                             (i + 1 < n && tokens[i + 1].HasDiacritic);
                    if (!hasMarkedNeighbor)
                        continue;
                }

                // A centered original trigram is conclusive; one-sided support can be rebutted.
                if (ngram.TrigramSupport(leftId, tok.Id, rightId) >= VetoTrigramCount)
                    continue;
                bool originalSideTrigram = HasOriginalSideTrigramSupport(seq, idx);

                int origLeft = 0, origRight = 0;
                float origLeftLp = float.NegativeInfinity, origRightLp = float.NegativeInfinity;
                bool origLeftAttested = leftId >= VietnameseLexicon.FirstId &&
                    ngram.TryGetBigram(leftId, tok.Id, out origLeft, out origLeftLp);
                if (!origLeftAttested)
                {
                    origLeft = 0;
                    origLeftLp = float.NegativeInfinity;
                }
                bool origRightAttested = rightId >= VietnameseLexicon.FirstId &&
                    ngram.TryGetBigram(tok.Id, rightId, out origRight, out origRightLp);
                if (!origRightAttested)
                {
                    origRight = 0;
                    origRightLp = float.NegativeInfinity;
                }

                float origLeftPmi = origLeftAttested ? origLeftLp - ngram.UnigramLogP(tok.Id) : float.NegativeInfinity;
                float origRightPmi = origRightAttested ? origRightLp - ngram.UnigramLogP(rightId) : float.NegativeInfinity;

                if ((leftId >= VietnameseLexicon.FirstId && lexicon.HasPair(leftId, tok.Id) && origLeft >= VetoLexiconBigramCount) ||
                    (rightId >= VietnameseLexicon.FirstId && lexicon.HasPair(tok.Id, rightId) && origRight >= VetoLexiconBigramCount))
                    continue;

                if (HasOriginalLexiconTriple(seq, idx))
                    continue;

                candidates.Clear();
                GenerateCandidates(tok.Key, tok.Id, candidates, includeShapeAndTone: true);
                if (candidates.Count == 0)
                    continue;

                float origScore = ngram.ScoreWindow(seq, idx, tok.Id);
                int bestId = -1;
                float bestGain = float.NegativeInfinity;
                float secondGain = 0.0f;

                foreach (var kv in candidates)
                {
                    int candId = kv.Key;
                    float cost = kv.Value;

                    // Gate 3B: Per-candidate support, PMI collocation strength, and clean-bigram preservation.
                    int candLeft = 0, candRight = 0;
                    float candLeftLp = float.NegativeInfinity, candRightLp = float.NegativeInfinity;
                    bool candLeftAttested = leftId >= VietnameseLexicon.FirstId &&
                        ngram.TryGetBigram(leftId, candId, out candLeft, out candLeftLp);
                    if (!candLeftAttested) { candLeft = 0; candLeftLp = float.NegativeInfinity; }

                    bool candRightAttested = rightId >= VietnameseLexicon.FirstId &&
                        ngram.TryGetBigram(candId, rightId, out candRight, out candRightLp);
                    if (!candRightAttested) { candRight = 0; candRightLp = float.NegativeInfinity; }

                    bool leftInLex = leftId >= VietnameseLexicon.FirstId && lexicon.HasPair(leftId, candId);
                    bool rightInLex = rightId >= VietnameseLexicon.FirstId && lexicon.HasPair(candId, rightId);

                    float leftPmi = candLeftAttested ? candLeftLp - ngram.UnigramLogP(candId) : float.NegativeInfinity;
                    float rightPmi = candRightAttested ? candRightLp - ngram.UnigramLogP(rightId) : float.NegativeInfinity;

                    bool origCompletelyUnattested = origLeft == 0 && origRight == 0;
                    int candTriMid = ngram.TrigramSupport(leftId, candId, rightId);
                    if (originalSideTrigram &&
                        !(candTriMid >= 15 && ((leftInLex && origLeft == 0) ||
                            (rightInLex && origRight == 0) || (candTriMid >= 50 && (leftInLex || rightInLex)))))
                        continue;

                    if (cost == ShapeAndToneCost &&
                        !QualifiesShapeAndTone(leftInLex, origLeft, candLeft, leftPmi, origCompletelyUnattested) &&
                        !QualifiesShapeAndTone(rightInLex, origRight, candRight, rightPmi, origCompletelyUnattested))
                        continue;

                    bool leftQualified = SideQualified(leftInLex, candLeft, leftPmi, origCompletelyUnattested, candTriMid,
                        idx >= 2 ? ngram.TrigramSupport(seq[idx - 2], leftId, candId) : 0);
                    bool rightQualified = SideQualified(rightInLex, candRight, rightPmi, origCompletelyUnattested, candTriMid,
                        idx + 2 < seq.Length ? ngram.TrigramSupport(candId, rightId, seq[idx + 2]) : 0);
                    if (!leftQualified && !rightQualified)
                        continue;

                    // Asymmetric clean-bigram veto: preserve attested semantic collocations (by count and PMI)
                    // on both sides, allowing override only when a lexicon compound vastly dominates a rare corpus typo.
                    if (IsCleanBigramVetoed(origLeft, origLeftLp, origLeftPmi, candLeft, candLeftLp, leftPmi, leftInLex,
                            rightQualified, rightInLex, rightPmi, cost, candTriMid))
                        continue;
                    if (IsCleanBigramVetoed(origRight, origRightLp, origRightPmi, candRight, candRightLp, rightPmi, rightInLex,
                            leftQualified, leftInLex, leftPmi, cost, candTriMid))
                        continue;

                    float candScore = ngram.ScoreWindow(seq, idx, candId);
                    float gain = (candScore - origScore) - Lambda * cost;

                    if (gain > bestGain)
                    {
                        if (bestGain > secondGain)
                            secondGain = bestGain;
                        bestGain = gain;
                        bestId = candId;
                    }
                    else if (gain > secondGain)
                    {
                        secondGain = gain;
                    }
                }

                // Gate 1 (Winning Margin) & Gate 2 (Ambiguity Silence).
                if (bestId < VietnameseLexicon.FirstId ||
                    bestGain <= WinningMarginDelta ||
                    bestGain - secondGain <= AmbiguityMarginDelta)
                    continue;

                string replacement = lexicon.Word(bestId);
                if (tok.Capital)
                    replacement = char.ToUpperInvariant(replacement[0]) + replacement.Substring(1);

                string context = BuildPhraseContext(paragraph, tokens, seq, i, bestId, replacement);
                lastFlaggedIndex = i;
                yield return new TypoMatch(tok.Start, tok.End, replacement, context, FindingChannel.Context);
            }
        }

        private bool TryEvaluateTelex(ClauseToken token, int leftId, int rightId, out TypoMatch match)
        {
            match = default(TypoMatch);
            if (leftId == VietnameseLexicon.English || rightId == VietnameseLexicon.English ||
                (leftId < VietnameseLexicon.FirstId && rightId < VietnameseLexicon.FirstId))
                return false;

            string key = token.Key;
            bool crossedD = key.Length > 2 && key[0] == 'd' && key[1] == 'd';
            bool signature = crossedD && IsBaseVowel(key[2]) ||
                key.Contains("uw") || key.Contains("uow") || key.Contains("aa") ||
                (key.Length >= 4 && key.Contains("j"));
            if (!signature)
                foreach (string cluster in TelexClusters)
                    if (key.Contains(cluster))
                    {
                        signature = true;
                        break;
                    }
            if (!signature)
                return false;

            // Decode shape keys first, allowing one tone keystroke after the nucleus starts
            // (e.g. hojc). All possible tone positions must agree on one canonical lexicon ID.
            var stem = new StringBuilder(key.Length);
            if (crossedD)
                stem.Append('đ');
            bool hasVowel = false;
            char tone = '\0';
            for (int i = crossedD ? 2 : 0; i < key.Length; ++i)
            {
                char c = key[i];
                if (hasVowel)
                {
                    const string toneKeys = "fsxrj";
                    int toneIndex = toneKeys.IndexOf(c);
                    if (toneIndex >= 0)
                    {
                        if (tone != '\0')
                            return false;
                        tone = AllTones[toneIndex + 1];
                        continue;
                    }
                }
                hasVowel |= IsBaseVowel(c);
                char next = i + 1 < key.Length ? key[i + 1] : '\0';
                if (c == 'u' && next == 'o' && i + 2 < key.Length && key[i + 2] == 'w')
                {
                    stem.Append("ươ");
                    i += 2;
                    continue;
                }
                char shaped = c == next ? (c == 'a' ? 'â' : c == 'e' ? 'ê' : c == 'o' ? 'ô' : '\0')
                    : next == 'w' ? (c == 'a' ? 'ă' : c == 'o' ? 'ơ' : c == 'u' ? 'ư' : '\0') : '\0';
                stem.Append(shaped == '\0' ? c : shaped);
                if (shaped != '\0')
                    ++i;
            }

            string decoded = stem.ToString();
            if (!ParseSyllable(decoded, out _, out string nucleus, out string coda, out _, out _))
                return false;
            int candidate = VietnameseLexicon.Unknown;
            if (tone == '\0')
                candidate = lexicon.Lookup(VietnameseCanonical.Key(decoded));
            else
            {
                int end = decoded.Length - coda.Length;
                int start = end - nucleus.Normalize(NormalizationForm.FormC).Length;
                string toneText = tone.ToString();
                for (int i = start; i < end; ++i)
                {
                    string toned = VietnameseCanonical.Key(decoded.Insert(i + 1, toneText));
                    int id = lexicon.Lookup(toned);
                    if (id < VietnameseLexicon.FirstId)
                        continue;
                    if (candidate != VietnameseLexicon.Unknown && candidate != id)
                        return false;
                    candidate = id;
                }
            }
            if (candidate < VietnameseLexicon.FirstId ||
                !(leftId >= VietnameseLexicon.FirstId &&
                    (lexicon.HasPair(leftId, candidate) || ngram?.BigramSupport(leftId, candidate) >= 5) ||
                  rightId >= VietnameseLexicon.FirstId &&
                    (lexicon.HasPair(candidate, rightId) || ngram?.BigramSupport(candidate, rightId) >= 5)))
                return false;
            string replacement = lexicon.Word(candidate);
            if (VietnameseSyllable.IsSuspect(replacement, false))
                return false;
            match = new TypoMatch(token.Start, token.End, replacement, $"Chưa chuyển dấu Telex: {key} → {replacement}");
            return true;
        }

        private bool TryEvaluateDiacriticOov(
            string paragraph,
            List<ClauseToken> tokens,
            int[] seq,
            int tokenIndex,
            int idx,
            int leftId,
            int rightId,
            Dictionary<int, float> candidates,
            out TypoMatch match)
        {
            match = default(TypoMatch);
            if (leftId < VietnameseLexicon.FirstId && rightId < VietnameseLexicon.FirstId)
                return false;

            ClauseToken tok = tokens[tokenIndex];
            candidates.Clear();
            GenerateCandidates(tok.Key, VietnameseLexicon.Unknown, candidates);
            if (candidates.Count == 0)
                return false;

            // Score candidates directly without subtracting origScore(UNK) because UNK unigram prob is artificially high.
            int bestId = -1;
            float bestCost = float.PositiveInfinity;
            float bestScore = float.NegativeInfinity;
            float secondScore = float.NegativeInfinity;
            foreach (var kv in candidates)
            {
                float score = ngram.ScoreWindow(seq, idx, kv.Key) - Lambda * kv.Value;
                if (score > bestScore)
                {
                    secondScore = bestScore;
                    bestScore = score;
                    bestId = kv.Key;
                    bestCost = kv.Value;
                }
                else if (score > secondScore)
                {
                    secondScore = score;
                }
            }
            if (bestId < VietnameseLexicon.FirstId)
                return false;

            float margin = float.IsNegativeInfinity(secondScore) ? float.PositiveInfinity : bestScore - secondScore;

            int candLeft = 0, candRight = 0;
            float candLeftLp = float.NegativeInfinity, candRightLp = float.NegativeInfinity;
            bool leftAttested = leftId >= VietnameseLexicon.FirstId &&
                ngram.TryGetBigram(leftId, bestId, out candLeft, out candLeftLp);
            if (!leftAttested) { candLeft = 0; candLeftLp = float.NegativeInfinity; }

            bool rightAttested = rightId >= VietnameseLexicon.FirstId &&
                ngram.TryGetBigram(bestId, rightId, out candRight, out candRightLp);
            if (!rightAttested) { candRight = 0; candRightLp = float.NegativeInfinity; }

            bool leftInLex = leftId >= VietnameseLexicon.FirstId && lexicon.HasPair(leftId, bestId);
            bool rightInLex = rightId >= VietnameseLexicon.FirstId && lexicon.HasPair(bestId, rightId);
            float leftPmi = leftAttested ? candLeftLp - ngram.UnigramLogP(bestId) : float.NegativeInfinity;
            float rightPmi = rightAttested ? candRightLp - ngram.UnigramLogP(rightId) : float.NegativeInfinity;

            int triLeft = idx >= 2 ? ngram.TrigramSupport(seq[idx - 2], seq[idx - 1], bestId) : 0;
            int triMid = ngram.TrigramSupport(seq[idx - 1], bestId, seq[idx + 1]);
            int triRight = idx + 2 < seq.Length ? ngram.TrigramSupport(bestId, seq[idx + 1], seq[idx + 2]) : 0;
            int maxTri = Math.Max(triLeft, Math.Max(triMid, triRight));

            bool ruleA = margin >= OovMarginStrong &&
                ((leftInLex && candLeft >= OovLexMinSupport && leftPmi >= OovLexMinPmi) ||
                 (rightInLex && candRight >= OovLexMinSupport && rightPmi >= OovLexMinPmi) ||
                 (candLeft >= OovCorpusMinSupport && leftPmi >= OovCorpusMinPmi) ||
                 (candRight >= OovCorpusMinSupport && rightPmi >= OovCorpusMinPmi));
            bool ruleB = margin >= OovMarginStrong && maxTri >= OovTrigramMinSupport &&
                (candLeft + candRight) >= OovTrigramMinBigramSum;
            bool ruleC = bestCost == 0f && margin >= OovMarginStrict &&
                ((candLeft >= OovFunctionMinSupport && leftPmi >= OovFunctionMinPmi) ||
                 (candRight >= OovFunctionMinSupport && rightPmi >= OovFunctionMinPmi));

            if (!ruleA && !ruleB && !ruleC)
                return false;

            string replacement = lexicon.Word(bestId);
            if (tok.Capital)
                replacement = char.ToUpperInvariant(replacement[0]) + replacement.Substring(1);
            string context = BuildPhraseContext(paragraph, tokens, seq, tokenIndex, bestId, replacement);
            match = new TypoMatch(tok.Start, tok.End, replacement, context, FindingChannel.Spelling);
            return true;
        }

        private bool TryEvaluateAsciiOov(
            string paragraph,
            List<ClauseToken> tokens,
            int[] seq,
            int tokenIndex,
            int idx,
            int leftId,
            int rightId,
            Dictionary<int, float> candidates,
            out TypoMatch match)
        {
            match = default(TypoMatch);
            if (leftId == VietnameseLexicon.English || rightId == VietnameseLexicon.English)
                return false;

            bool leftMarkedViet = tokenIndex > 0 && tokens[tokenIndex - 1].HasDiacritic && leftId >= VietnameseLexicon.FirstId;
            bool rightMarkedViet = tokenIndex + 1 < tokens.Count && tokens[tokenIndex + 1].HasDiacritic && rightId >= VietnameseLexicon.FirstId;
            if (!leftMarkedViet && !rightMarkedViet)
                return false;

            ClauseToken tok = tokens[tokenIndex];
            candidates.Clear();
            GenerateCandidates(tok.Key, VietnameseLexicon.Unknown, candidates);
            int orthographicId = VietnameseLexicon.Unknown;
            string orthographic = CorrectAsciiOnset(tok.Key);
            if (orthographic != null)
            {
                orthographicId = lexicon.Lookup(orthographic);
                if (orthographicId >= VietnameseLexicon.FirstId)
                    candidates[orthographicId] = Tier1BCost;
            }
            int tailId = VietnameseLexicon.Unknown;
            if (leftMarkedViet && rightMarkedViet && IsDoubledAsciiTail(tok.Key))
            {
                tailId = lexicon.Lookup(tok.Key.Substring(0, tok.Key.Length - 1));
                if (tailId >= VietnameseLexicon.FirstId &&
                    (!candidates.TryGetValue(tailId, out float existingCost) || existingCost > Tier1BCost))
                    candidates[tailId] = Tier1BCost;
            }
            if (candidates.Count == 0)
                return false;

            // Score all Tier 1A + 1B candidates so secondScore enforces ambiguity silence.
            int bestId = -1;
            float bestScore = float.NegativeInfinity;
            float secondScore = float.NegativeInfinity;
            foreach (var kv in candidates)
            {
                float score = ngram.ScoreWindow(seq, idx, kv.Key) - Lambda * kv.Value;
                if (score > bestScore)
                {
                    secondScore = bestScore;
                    bestScore = score;
                    bestId = kv.Key;
                }
                else if (score > secondScore)
                {
                    secondScore = score;
                }
            }
            if (bestId < VietnameseLexicon.FirstId)
                return false;

            float margin = float.IsNegativeInfinity(secondScore) ? float.PositiveInfinity : bestScore - secondScore;
            if (margin < OovMarginStrict)
                return false;

            string bestWord = lexicon.Word(bestId);
            bool doubledTail = bestId == tailId;
            if (!doubledTail && bestId != orthographicId && !IsPureTier1AOnsetSwap(tok.Key, bestWord))
                return false;

            int candLeft = 0, candRight = 0;
            float candLeftLp = float.NegativeInfinity, candRightLp = float.NegativeInfinity;
            bool leftAttested = leftMarkedViet && ngram.TryGetBigram(leftId, bestId, out candLeft, out candLeftLp);
            bool rightAttested = rightMarkedViet && ngram.TryGetBigram(bestId, rightId, out candRight, out candRightLp);
            float leftPmi = leftAttested ? candLeftLp - ngram.UnigramLogP(bestId) : float.NegativeInfinity;
            float rightPmi = rightAttested ? candRightLp - ngram.UnigramLogP(rightId) : float.NegativeInfinity;

            if (doubledTail)
            {
                if (candLeft + candRight < 30 ||
                    (ngram.TrigramSupport(leftId, bestId, rightId) < 4 &&
                     ngram.TrigramSupport(seq[idx - 2], leftId, bestId) < 4 &&
                     ngram.TrigramSupport(bestId, rightId, seq[idx + 2]) < 4))
                    return false;
            }
            else if (!(leftAttested && candLeft >= AsciiOovMinSupport && leftPmi >= AsciiOovMinPmi) &&
                     !(rightAttested && candRight >= AsciiOovMinSupport && rightPmi >= AsciiOovMinPmi))
            {
                return false;
            }

            string replacement = tok.Capital
                ? char.ToUpperInvariant(bestWord[0]) + bestWord.Substring(1)
                : bestWord;
            string context = BuildPhraseContext(paragraph, tokens, seq, tokenIndex, bestId, replacement);
            match = new TypoMatch(tok.Start, tok.End, replacement, context, FindingChannel.Context);
            return true;
        }

        private static bool IsDoubledAsciiTail(string key)
        {
            if (key.Length < 3 || key[key.Length - 1] != key[key.Length - 2])
                return false;
            char tail = key[key.Length - 1];
            return tail >= 'a' && tail <= 'z' && "lseoftdpnrg".IndexOf(tail) < 0;
        }

        private static string CorrectAsciiOnset(string key)
        {
            if (key.Length < 2)
                return null;
            if ((key[1] == 'e' || key[1] == 'i') && key[0] == 'c')
                return "k" + key.Substring(1);
            if ((key[1] == 'e' || key[1] == 'i') && key[0] == 'g')
                return "gh" + key.Substring(1);
            if (key.Length >= 3 && (key[2] == 'e' || key[2] == 'i') && key.StartsWith("ng", StringComparison.Ordinal))
                return "ngh" + key.Substring(2);
            return null;
        }

        internal static bool IsPureTier1AOnsetSwap(string origKey, string candKey)
        {
            if (!ParseSyllable(origKey, out string oOnset, out string oNuc, out string oCoda, out char oTone, out bool oMarked) ||
                !ParseSyllable(candKey, out string cOnset, out string cNuc, out string cCoda, out char cTone, out bool cMarked))
                return false;
            if (oMarked || cMarked || oTone != '\0' || cTone != '\0')
                return false;
            if (!string.Equals(oNuc, cNuc, StringComparison.Ordinal) ||
                !string.Equals(oCoda, cCoda, StringComparison.Ordinal) ||
                string.Equals(oOnset, cOnset, StringComparison.Ordinal))
                return false;
            return Tier1AOnsetGroup(oOnset) != 0 && Tier1AOnsetGroup(oOnset) == Tier1AOnsetGroup(cOnset);
        }

        private static int Tier1AOnsetGroup(string onset)
        {
            switch (onset)
            {
                case "d": case "r": case "gi": return 1;
                case "l": case "n": return 2;
                case "tr": case "ch": return 3;
                case "s": case "x": return 4;
                default: return 0;
            }
        }

        private static bool SideQualified(bool inLexicon, int count, float pmi, bool unattested, int triMid, int triSide) =>
            (inLexicon && count >= TargetMinSupportLexicon && pmi >= MinCollocationPmiLexicon) ||
            (count >= TargetMinSupportCorpus && pmi >= MinCollocationPmiCorpus) ||
            (unattested && count >= TargetMinSupportHighPmi && pmi >= MinCollocationPmiRare) ||
            (inLexicon && count >= 150 && pmi >= 1.0f && Math.Max(triSide, triMid) >= 6) ||
            (unattested && count >= 40 && pmi >= 0.8f && triSide >= 8 && triMid >= 15);

        private static bool QualifiesShapeAndTone(bool inLexicon, int original, int count, float pmi, bool unattested) =>
            (inLexicon && original == 0 && count >= 50 && pmi >= 3.5f) ||
            (unattested && count >= 200 && pmi >= 4.5f);

        private static bool IsCleanBigramVetoed(
            int origCount,
            float origLogP,
            float origPmi,
            int candCount,
            float candLogP,
            float candPmi,
            bool candSideInLexicon,
            bool otherSideQualified,
            bool otherSideInLexicon,
            float otherSidePmi,
            float cost,
            int candTriMid)
        {
            // Never destroy an attested original semantic collocation (e.g. "bàn gỗ", "sổ cái").
            if (origCount >= VetoLexiconBigramCount && origPmi >= VetoPreservePmi)
            {
                bool candDominates = candSideInLexicon && origCount < VetoBigramHard &&
                                     candCount >= VetoOverrideRatio * origCount && candPmi > origPmi;
                if (!candDominates && (candCount == 0 || candPmi < origPmi - 1.0f))
                    return true;
            }
            if (cost == Tier1ACost && candCount < VetoBigramSoft && origPmi < 1.5f && otherSideInLexicon && otherSidePmi >= 8.0f)
                return false;
            if (candSideInLexicon && origPmi < 0.0f && candCount >= 20L * origCount && candPmi >= 3.5f)
                return false;
            if (origCount < VetoBigramSoft)
            {
                return origCount >= VetoLexiconBigramCount && candCount == 0 && !otherSideQualified;
            }
            // If the candidate is strictly stronger on this side by a huge margin (typical corpus typo ratio), allow.
            if (candSideInLexicon && origCount < VetoBigramHard && candCount >= VetoOverrideRatio * origCount)
                return false;
            if (otherSideQualified)
            {
                bool comparable = candCount >= origCount / 2 && candCount >= VetoBigramSoft && candLogP >= origLogP - 1.8f;
                if (cost == Tier1ACost && comparable ||
                    cost > Tier1ACost && origPmi < 1.0f && (comparable || (candCount >= 10 && candPmi >= origPmi && candTriMid >= 4)))
                    return false;
            }
            return true;
        }

        private bool HasOriginalSideTrigramSupport(int[] seq, int idx)
        {
            if (idx >= 2 && ngram.TrigramSupport(seq[idx - 2], seq[idx - 1], seq[idx]) >= VetoTrigramCount)
                return true;
            if (idx + 2 < seq.Length && ngram.TrigramSupport(seq[idx], seq[idx + 1], seq[idx + 2]) >= VetoTrigramCount)
                return true;
            return false;
        }

        private bool HasOriginalLexiconTriple(int[] seq, int idx)
        {
            if (idx >= 2 && seq[idx - 2] >= VietnameseLexicon.FirstId && seq[idx - 1] >= VietnameseLexicon.FirstId &&
                lexicon.HasTriple(seq[idx - 2], seq[idx - 1], seq[idx]))
                return true;
            if (seq[idx - 1] >= VietnameseLexicon.FirstId && seq[idx + 1] >= VietnameseLexicon.FirstId &&
                lexicon.HasTriple(seq[idx - 1], seq[idx], seq[idx + 1]))
                return true;
            if (idx + 2 < seq.Length && seq[idx + 1] >= VietnameseLexicon.FirstId && seq[idx + 2] >= VietnameseLexicon.FirstId &&
                lexicon.HasTriple(seq[idx], seq[idx + 1], seq[idx + 2]))
                return true;
            return false;
        }

        private string BuildPhraseContext(
            string paragraph,
            List<ClauseToken> tokens,
            int[] seq,
            int tokenIndex,
            int candId,
            string replacement)
        {
            int idx = tokenIndex + 1;
            int leftId = seq[idx - 1];
            int rightId = seq[idx + 1];
            bool hasLeftWord = tokenIndex > 0 && leftId >= VietnameseLexicon.FirstId;
            bool hasRightWord = tokenIndex + 1 < tokens.Count && rightId >= VietnameseLexicon.FirstId;

            int leftSupport = hasLeftWord ? ngram.BigramSupport(leftId, candId) : 0;
            int rightSupport = hasRightWord ? ngram.BigramSupport(candId, rightId) : 0;
            int triSupport = hasLeftWord && hasRightWord ? ngram.TrigramSupport(leftId, candId, rightId) : 0;

            int lo = tokenIndex;
            int hi = tokenIndex;
            if (triSupport > 0)
            {
                lo = tokenIndex - 1;
                hi = tokenIndex + 1;
            }
            else if (hasLeftWord && hasRightWord)
            {
                if (leftSupport >= rightSupport * 4 && leftSupport > 0)
                    lo = tokenIndex - 1;
                else if (rightSupport >= leftSupport * 4 && rightSupport > 0)
                    hi = tokenIndex + 1;
                else
                {
                    lo = tokenIndex - 1;
                    hi = tokenIndex + 1;
                }
            }
            else if (hasLeftWord)
            {
                lo = tokenIndex - 1;
            }
            else if (hasRightWord)
            {
                hi = tokenIndex + 1;
            }

            int spanStart = tokens[lo].Start;
            int spanEnd = tokens[hi].End;
            ClauseToken tok = tokens[tokenIndex];
            string before = paragraph.Substring(spanStart, tok.Start - spanStart);
            string after = paragraph.Substring(tok.End, spanEnd - tok.End);
            return paragraph.Substring(spanStart, spanEnd - spanStart) + " → " + before + replacement + after;
        }

        private void GenerateCandidates(string key, int origId, Dictionary<int, float> output, bool includeShapeAndTone = false)
        {
            if (!ParseSyllable(key, out string onset, out string nucleus, out string coda, out char tone, out _))
                return;

            void AddVariants(string o, string nuc, string c, char t, float cost)
            {
                // Try placing tone on each vowel in nucleus so canonical NFC spelling in lexicon is always found.
                if (t == '\0')
                {
                    TryAdd(o + nuc + c, cost);
                    return;
                }
                for (int i = 0; i < nuc.Length; ++i)
                {
                    if (!IsBaseVowel(nuc[i]))
                        continue;
                    int insertPos = i + 1;
                    while (insertPos < nuc.Length && VietnameseCanonical.IsShape(nuc[insertPos]))
                        ++insertPos;
                    string combined = o + nuc.Substring(0, insertPos) + t + nuc.Substring(insertPos) + c;
                    TryAdd(combined, cost);
                }
            }

            void TryAdd(string rawNfd, float cost)
            {
                string candKey = VietnameseCanonical.Key(rawNfd);
                if (ParallelVariants.TryGetValue(key, out string parallel) &&
                    string.Equals(parallel, candKey, StringComparison.Ordinal))
                    return;
                int id = lexicon.Lookup(candKey);
                if (id < VietnameseLexicon.FirstId || id == origId)
                    return;
                if (!output.TryGetValue(id, out float existing) || cost < existing)
                    output[id] = cost;
            }

            // Tier 1A: Onset confusions (d/gi/r, l/n, tr/ch, s/x).
            switch (onset)
            {
                case "d":
                    AddVariants("r", nucleus, coda, tone, Tier1ACost);
                    AddGiVariant(nucleus, coda, tone, Tier1ACost);
                    AddVariants("đ", nucleus, coda, tone, Tier1BCost);
                    break;
                case "r":
                    AddVariants("d", nucleus, coda, tone, Tier1ACost);
                    AddGiVariant(nucleus, coda, tone, Tier1ACost);
                    break;
                case "gi":
                    AddFromGi("d", nucleus, coda, tone, Tier1ACost);
                    AddFromGi("r", nucleus, coda, tone, Tier1ACost);
                    break;
                case "đ":
                    AddVariants("d", nucleus, coda, tone, Tier1BCost);
                    break;
                case "l":
                    AddVariants("n", nucleus, coda, tone, Tier1ACost);
                    break;
                case "n":
                    AddVariants("l", nucleus, coda, tone, Tier1ACost);
                    break;
                case "tr":
                    AddVariants("ch", nucleus, coda, tone, Tier1ACost);
                    break;
                case "ch":
                    AddVariants("tr", nucleus, coda, tone, Tier1ACost);
                    break;
                case "s":
                    AddVariants("x", nucleus, coda, tone, Tier1ACost);
                    break;
                case "x":
                    AddVariants("s", nucleus, coda, tone, Tier1ACost);
                    break;
                case "c":
                    AddVariants("k", nucleus, coda, tone, Tier1BCost);
                    break;
                case "k":
                    AddVariants("c", nucleus, coda, tone, Tier1BCost);
                    break;
                case "g":
                    AddVariants("gh", nucleus, coda, tone, Tier1BCost);
                    break;
                case "gh":
                    AddVariants("g", nucleus, coda, tone, Tier1BCost);
                    break;
                case "ng":
                    AddVariants("ngh", nucleus, coda, tone, Tier1BCost);
                    break;
                case "ngh":
                    AddVariants("ng", nucleus, coda, tone, Tier1BCost);
                    break;
            }

            // Tier 1A: Hỏi / Ngã confusion; Tier 1B: Other tone marks.
            foreach (char altTone in AllTones)
            {
                if (altTone == tone)
                    continue;
                bool isHoiNga = (tone == '\u0309' && altTone == '\u0303') ||
                                (tone == '\u0303' && altTone == '\u0309');
                AddVariants(onset, nucleus, coda, altTone, isHoiNga ? Tier1ACost : Tier1BCost);
            }

            // Tier 1A: Coda confusions (n/ng, c/t, ch/nh, nh/ng).
            switch (coda)
            {
                case "n":
                    AddVariants(onset, nucleus, "ng", tone, Tier1ACost);
                    break;
                case "ng":
                    AddVariants(onset, nucleus, "n", tone, Tier1ACost);
                    AddVariants(onset, nucleus, "nh", tone, Tier1ACost);
                    break;
                case "c":
                    AddVariants(onset, nucleus, "t", tone, Tier1ACost);
                    break;
                case "t":
                    AddVariants(onset, nucleus, "c", tone, Tier1ACost);
                    break;
                case "ch":
                    AddVariants(onset, nucleus, "nh", tone, Tier1ACost);
                    break;
                case "nh":
                    AddVariants(onset, nucleus, "ch", tone, Tier1ACost);
                    AddVariants(onset, nucleus, "ng", tone, Tier1ACost);
                    break;
            }

            // Tier 1B: Single vowel-shape confusions (a/ă/â, e/ê, o/ô/ơ, u/ư) and i/y.
            for (int i = 0; i < nucleus.Length; ++i)
            {
                char v = nucleus[i];
                if (!IsBaseVowel(v))
                    continue;
                int shapeEnd = i + 1;
                char curShape = '\0';
                if (shapeEnd < nucleus.Length && VietnameseCanonical.IsShape(nucleus[shapeEnd]))
                {
                    curShape = nucleus[shapeEnd];
                    ++shapeEnd;
                }
                string prefix = nucleus.Substring(0, i);
                string suffix = nucleus.Substring(shapeEnd);

                if (v == 'a')
                {
                    AddShapeAlternatives(v, curShape, prefix, suffix, '\u0306', '\u0302');
                }
                else if (v == 'e')
                {
                    AddShapeAlternatives(v, curShape, prefix, suffix, '\u0302', '\0');
                }
                else if (v == 'o')
                {
                    AddShapeAlternatives(v, curShape, prefix, suffix, '\u0302', '\u031b');
                }
                else if (v == 'u')
                {
                    AddShapeAlternatives(v, curShape, prefix, suffix, '\u031b', '\0');
                }
                else if (v == 'i')
                {
                    AddVariants(onset, prefix + 'y' + suffix, coda, tone, Tier1BCost);
                }
                else if (v == 'y')
                {
                    AddVariants(onset, prefix + 'i' + suffix, coda, tone, Tier1BCost);
                }
            }

            void AddShapeAlternatives(char vowel, char current, string prefix, string suffix, char first, char second)
            {
                if (current != '\0')
                    AddShape(prefix + vowel + suffix);
                if (current != first)
                    AddShape(prefix + vowel + first + suffix);
                if (second != '\0' && current != second)
                    AddShape(prefix + vowel + second + suffix);
            }

            void AddShape(string altered)
            {
                AddVariants(onset, altered, coda, tone, Tier1BCost);
                if (includeShapeAndTone)
                    foreach (char altTone in AllTones)
                        if (altTone != tone)
                            AddVariants(onset, altered, coda, altTone, ShapeAndToneCost);
            }

            void AddGiVariant(string nuc, string c, char t, float cost)
            {
                if (nuc == "i")
                {
                    // dì -> gì (gi absorbs single i)
                    AddVariants("g", "i", c, t, cost);
                }
                else if (nuc.Length > 1 && nuc[0] == 'i')
                {
                    // diệt -> giệt (gi absorbs leading i before ê)
                    AddVariants("gi", nuc.Substring(1), c, t, cost);
                }
                else
                {
                    AddVariants("gi", nuc, c, t, cost);
                }
            }

            void AddFromGi(string altOnset, string nuc, string c, char t, float cost)
            {
                AddVariants(altOnset, nuc, c, t, cost);
                if (nuc.Length > 0 && nuc[0] == 'e')
                    AddVariants(altOnset, "i" + nuc, c, t, cost);
            }
        }

        internal static bool ParseSyllable(
            string key,
            out string onset,
            out string nucleus,
            out string coda,
            out char tone,
            out bool hasDiacritic)
        {
            onset = nucleus = coda = null;
            tone = '\0';
            hasDiacritic = false;
            if (string.IsNullOrEmpty(key))
                return false;

            string nfd = key.Normalize(NormalizationForm.FormD);
            var stemBuilder = new StringBuilder(nfd.Length);
            for (int i = 0; i < nfd.Length; ++i)
            {
                char ch = nfd[i];
                if (VietnameseCanonical.IsTone(ch))
                {
                    if (tone != '\0')
                        return false;
                    tone = ch;
                    hasDiacritic = true;
                }
                else if (VietnameseCanonical.IsShape(ch))
                {
                    hasDiacritic = true;
                    stemBuilder.Append(ch);
                }
                else if ((ch >= 'a' && ch <= 'z' && ch != 'f' && ch != 'j' && ch != 'w' && ch != 'z') || ch == 'đ')
                {
                    if (ch == 'đ')
                        hasDiacritic = true;
                    stemBuilder.Append(ch);
                }
                else
                {
                    return false;
                }
            }

            string stem = stemBuilder.ToString();
            if (stem.Length == 0)
                return false;

            int onsetLen = 0;
            if (stem.StartsWith("gi", StringComparison.Ordinal))
            {
                if (stem.Length == 2 || !IsBaseVowel(stem[2]))
                {
                    // gì, gìn, gỉ -> onset="gi", nucleus="i", coda=rest
                    onset = "gi";
                    int restStart = 2;
                    string rest = stem.Substring(restStart);
                    if (!ValidCodas.Contains(rest))
                        return false;
                    nucleus = "i";
                    coda = rest;
                    return true;
                }
                onsetLen = 2;
            }
            else if (stem.StartsWith("qu", StringComparison.Ordinal) && stem.Length > 2 && IsBaseVowel(stem[2]))
            {
                onsetLen = 2;
            }
            else
            {
                foreach (string candidate in ValidOnsets)
                {
                    if (candidate != "gi" && candidate != "qu" && stem.StartsWith(candidate, StringComparison.Ordinal))
                    {
                        onsetLen = candidate.Length;
                        break;
                    }
                }
            }

            onset = stem.Substring(0, onsetLen);
            int pos = onsetLen;
            int vowelCount = 0;
            while (pos < stem.Length)
            {
                char ch = stem[pos];
                if (IsBaseVowel(ch))
                {
                    ++vowelCount;
                    ++pos;
                    if (pos < stem.Length && VietnameseCanonical.IsShape(stem[pos]))
                        ++pos;
                }
                else
                {
                    break;
                }
            }

            if (vowelCount < 1 || vowelCount > 3)
                return false;

            nucleus = stem.Substring(onsetLen, pos - onsetLen);
            coda = stem.Substring(pos);
            return ValidCodas.Contains(coda);
        }

        private static bool IsBaseVowel(char c) =>
            c == 'a' || c == 'e' || c == 'i' || c == 'o' || c == 'u' || c == 'y';

        private static bool IsClauseBoundary(char c) =>
            c == '.' || c == '!' || c == '?' || c == '\u2026' ||
            c == ',' || c == ';' || c == ':' ||
            c == '(' || c == ')' || c == '[' || c == ']' || c == '{' || c == '}' ||
            c == '\u201c' || c == '\u201d' || c == '"' ||
            c == '\u2014' || c == '\u2013' ||
            c == '\r' || c == '\n' || c == '\t' || c == '\u0007' || c == '\u000b';

        private static bool IsWrapperQuote(char c) =>
            c == '\u2018' || c == '\u2019' || c == '\'' || c == '\u00ab' || c == '\u00bb';

        private static bool IsPlainWord(string token)
        {
            if (token.Length == 0 || !char.IsLetter(token[0]))
                return false;
            for (int i = 1; i < token.Length; ++i)
            {
                char c = token[i];
                if (char.IsLetter(c))
                    continue;
                var cat = char.GetUnicodeCategory(c);
                if (cat != UnicodeCategory.NonSpacingMark && cat != UnicodeCategory.SpacingCombiningMark)
                    return false;
            }
            return true;
        }

        private static bool IsJoinedSpan(string text, int start, int end)
        {
            bool IsConnector(char c) => c == '-' || c == '\u2011' || c == '/' || c == '\\' ||
                c == '.' || c == '@' || c == '\'' || c == '\u2019' || c == '_';
            return (start > 1 && IsConnector(text[start - 1]) &&
                    (char.IsLetterOrDigit(text[start - 2]) || (text[start - 1] == '/' && text[start - 2] == '/'))) ||
                   (end + 1 < text.Length && IsConnector(text[end]) && char.IsLetterOrDigit(text[end + 1]));
        }

        private static bool IsNumericToken(string token)
        {
            bool hasDigit = false;
            for (int i = 0; i < token.Length; ++i)
            {
                char c = token[i];
                if (char.IsDigit(c))
                {
                    hasDigit = true;
                }
                else if (c == '%' && i == token.Length - 1)
                {
                    continue;
                }
                else if ((c == '.' || c == ',' || c == ':' || c == '/' || c == '-') && i > 0 && i + 1 < token.Length)
                {
                    continue;
                }
                else
                {
                    return false;
                }
            }
            return hasDigit;
        }

        private static bool IsPureSymbolOrEmoji(string token)
        {
            for (int i = 0; i < token.Length; ++i)
                if (char.IsLetterOrDigit(token[i]))
                    return false;
            return true;
        }

        private static bool IsAscii(string token)
        {
            for (int i = 0; i < token.Length; ++i)
                if (token[i] > 127)
                    return false;
            return true;
        }

        private readonly struct ClauseToken
        {
            internal readonly int Start, End, Id;
            internal readonly bool Eligible, HasDiacritic, Capital, IsOov;
            internal readonly string Key;

            internal ClauseToken(int start, int end, int id, bool eligible, bool hasDiacritic, bool capital, string key, bool isOov = false)
            {
                Start = start;
                End = end;
                Id = id;
                Eligible = eligible;
                HasDiacritic = hasDiacritic;
                Capital = capital;
                Key = key;
                IsOov = isOov;
            }
        }
    }
}
