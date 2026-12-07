using System;
using System.Collections.Generic;
using System.Text;

namespace VietSpell.Probe
{
    // Conservative structural checks, not a dictionary or a complete Vietnamese syllable recognizer.
    internal static class VietnameseSyllable
    {
        private static readonly HashSet<string> Onsets = new HashSet<string>(StringComparer.Ordinal)
        {
            "b", "c", "ch", "d", "đ", "g", "gh", "h", "k", "kh", "l", "m", "n", "ng", "ngh", "nh",
            "p", "ph", "q", "r", "s", "t", "th", "tr", "v", "x"
        };

        private static readonly HashSet<string> Codas = new HashSet<string>(StringComparer.Ordinal)
        {
            "c", "ch", "m", "n", "ng", "nh", "p", "t"
        };

        internal static bool IsSuspect(string token, bool allowInitialCapital, bool checkNewPhonotactics = true)
        {
            // Leave ASCII, proper names, acronyms and foreign-looking words alone.
            bool nonAscii = false;
            for (int i = 0; i < token.Length; ++i)
            {
                char c = char.ToLowerInvariant(token[i]);
                if ((char.IsUpper(token[i]) && (i != 0 || !allowInitialCapital)) ||
                    c == 'f' || c == 'j' || c == 'w' || c == 'z')
                    return false;
                nonAscii |= c > 127;
            }
            if (!nonAscii)
                return false;

            string text = (allowInitialCapital ? token.ToLowerInvariant() : token).Normalize(NormalizationForm.FormD);
            int firstVowel = -1;
            int codaStart = -1;
            char lastVowel = '\0';
            char priorVowel = '\0';
            char vowelShape = '\0';
            char priorShape = '\0';
            bool lastIsVowel = false;
            bool hasVietMark = false;
            int vowels = 0;
            bool repeatedVowels = false;
            int tones = 0;
            bool initialIe = false;
            bool mismatchedHorn = false;
            char tone = '\0';
            for (int i = 0; i < text.Length; ++i)
            {
                char c = text[i];
                if ((c >= 'a' && c <= 'z') || c == 'đ')
                {
                    lastIsVowel = IsVowel(c);
                    if (lastIsVowel)
                    {
                        ++vowels;
                        // Internal consonant clusters can be transliterations/borrowings; do not guess.
                        if (codaStart >= 0)
                            return false;
                        mismatchedHorn |= lastVowel == 'o' && priorVowel == 'u' &&
                            (priorShape == '\u031b' && vowelShape == '\0' ||
                             priorShape == '\0' && vowelShape == '\u031b' && (c == 'i' || c == 'u'));
                        repeatedVowels |= SameVowel(priorVowel, priorShape, lastVowel, vowelShape);
                        if (firstVowel < 0)
                            firstVowel = i;
                        priorVowel = lastVowel;
                        priorShape = vowelShape;
                        lastVowel = c;
                        vowelShape = '\0';
                    }
                    else if (firstVowel >= 0 && codaStart < 0)
                        codaStart = i;
                    continue;
                }

                if (!lastIsVowel)
                    return false;
                switch (c)
                {
                    case '\u0300': case '\u0301': case '\u0303': case '\u0309': case '\u0323':
                        ++tones;
                        tone = c;
                        break;
                    case '\u0302' when lastVowel == 'a' || lastVowel == 'e' || lastVowel == 'o':
                    case '\u0306' when lastVowel == 'a':
                    case '\u031b' when lastVowel == 'o' || lastVowel == 'u':
                        if (vowelShape != '\0')
                            return false;
                        vowelShape = c;
                        if (vowels == 2 && text[0] == 'i' && lastVowel == 'e' && c == '\u0302')
                            initialIe = true;
                        break;
                    default:
                        return false;
                }
                hasVietMark = true;
            }
            if (firstVowel < 0)
                return false;
            mismatchedHorn |= lastVowel == 'o' && vowelShape == '\0' &&
                priorVowel == 'u' && priorShape == '\u031b';
            if (!hasVietMark)
                return false;
            // Unsupported onset/coda is weak evidence by itself (borrowings and minority names).
            string onset = text.Substring(0, firstVowel);
            if (onset.Length != 0 && !Onsets.Contains(onset))
                return onset.Length > 2 && IsDoubledCluster(onset, Onsets);
            string coda = codaStart < 0 ? "" : text.Substring(codaStart);
            bool standardCoda = coda.Length == 0 || Codas.Contains(coda);
            if (!standardCoda)
            {
                // An unfinished -nh/-ch or a doubled legal coda is recognizably a typing pattern.
                return coda == "h" || IsDoubledCluster(coda, Codas);
            }
            // Closed syllables with doubled plain o occur in borrowed words such as goòng.
            bool borrowedOo = vowels == 2 && lastVowel == 'o' && vowelShape == '\0' && coda.Length != 0;
            repeatedVowels |= SameVowel(priorVowel, priorShape, lastVowel, vowelShape);
            if (tones > 1 || (repeatedVowels && !borrowedOo))
                return true;

            char front = text[firstVowel];
            if ((onset == "gh" || onset == "ngh") && front != 'e' && front != 'i')
                return true;
            if (onset == "q" && front != 'u')
                return true;

            // With no onset, iê is written yê, including sequences ending in u (yêu).
            if (initialIe)
                return true;

            // Skip the name of the letter C (cê); gi is a valid onset, not the g/gh alternation.
            bool letterC = onset == "c" && coda.Length == 0 && vowels == 1 &&
                front == 'e' && vowelShape == '\u0302' && tones == 0;
            if (((onset == "c" && !letterC) || onset == "ng") && (front == 'e' || front == 'i') ||
                onset == "g" && front == 'e')
                return true;

            if (checkNewPhonotactics)
            {
                if (mismatchedHorn ||
                    (front == 'y' && (onset == "c" || onset == "g" || onset == "ng")))
                    return true;
                if (coda.Length != 0)
                {
                    // In qu + ơ, u belongs to the onset (quởn), not to the nucleus.
                    if ((onset != "q" && lastVowel == 'o' && vowelShape == '\u031b' &&
                            priorVowel == 'u' && priorShape == '\0') ||
                        (lastVowel == 'a' && vowelShape == '\0' &&
                            ((priorVowel == 'u' && priorShape == '\u031b') || (priorVowel == 'i' && onset != "g"))))
                        return true;
                    if ((coda == "ch" || coda == "nh") &&
                        (lastVowel == 'o' || lastVowel == 'u' || (lastVowel == 'a' && vowelShape != '\0')))
                        return true;
                }
            }

            if (coda.Length == 0)
            {
                // An isolated ă/â may be a letter being discussed, not a syllable.
                if (lastVowel == 'a' && (vowelShape == '\u0306' || vowelShape == '\u0302') &&
                    (onset.Length != 0 || vowels > 1))
                    return true;
                if (vowels == 2 &&
                    (((priorVowel == 'i' || priorVowel == 'y') && priorShape == '\0' && lastVowel == 'e' && vowelShape == '\u0302') ||
                     (priorVowel == 'u' && priorShape == '\u031b' && lastVowel == 'o' && vowelShape == '\u031b') ||
                     (priorVowel == 'u' && priorShape == '\0' && lastVowel == 'o' && vowelShape == '\u0302')))
                    return true;
            }
            return (coda == "c" || coda == "ch" || coda == "p" || coda == "t") &&
                tone != '\u0301' && tone != '\u0323';
        }

        private static bool IsDoubledCluster(string cluster, HashSet<string> valid)
        {
            for (int i = 1; i < cluster.Length; ++i)
                if (cluster[i - 1] == cluster[i] && valid.Contains(cluster.Remove(i, 1)))
                    return true;
            return false;
        }

        private static bool SameVowel(char prior, char shape, char vowel, char vowelShape) =>
            prior != '\0' && prior == vowel && shape == vowelShape;

        private static bool IsVowel(char c) => c == 'a' || c == 'e' || c == 'i' || c == 'o' || c == 'u' || c == 'y';
    }
}
