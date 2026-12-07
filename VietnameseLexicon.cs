using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace VietSpell.Probe
{
    internal sealed class VietnameseLexicon
    {
        internal const int Unknown = 0, Bos = 1, Eos = 2, Number = 3, Capital = 4, English = 5, FirstId = 16;
        internal static readonly Lazy<VietnameseLexicon> Local = new Lazy<VietnameseLexicon>(() =>
        {
            Assembly assembly = typeof(VietnameseLexicon).Assembly;
            return LoadOptional(LexiconFile(assembly.Location, SafeCodeBase(assembly), AppDomain.CurrentDomain.BaseDirectory));
        });

        private readonly uint[] offsets;
        private readonly char[] letters;
        private readonly uint[][] pairs;
        private readonly ulong[][] triples;
        private readonly byte[] vocabHash;

        private VietnameseLexicon(uint[] offsets, char[] letters, uint[][] pairs, ulong[][] triples, byte[] vocabHash)
        {
            this.offsets = offsets;
            this.letters = letters;
            this.pairs = pairs;
            this.triples = triples;
            this.vocabHash = vocabHash;
        }

        // Exact retained element bytes, excluding CLR object headers and references.
        internal int PayloadBytes => 4 * offsets.Length + 2 * letters.Length + 8 * pairs[0].Length + 24 * triples[0].Length;
        internal int WordCount => offsets.Length - 1;

        internal bool MatchesVocabHash(byte[] other)
        {
            if (other == null || other.Length != vocabHash.Length) return false;
            for (int i = 0; i < vocabHash.Length; ++i)
                if (vocabHash[i] != other[i]) return false;
            return true;
        }

        internal static string LexiconFile(string assemblyLocation) =>
            DataFile("lexicon-vi.bin", assemblyLocation, null, AppDomain.CurrentDomain.BaseDirectory);

        internal static string LexiconFile(string assemblyLocation, string assemblyCodeBase, string appBaseDirectory) =>
            DataFile("lexicon-vi.bin", assemblyLocation, assemblyCodeBase, appBaseDirectory);

        internal static string SafeCodeBase(Assembly assembly)
        {
            if (assembly == null) return null;
            try
            {
#if NET5_0_OR_GREATER
#pragma warning disable SYSLIB0012
#endif
                return assembly.CodeBase;
#if NET5_0_OR_GREATER
#pragma warning restore SYSLIB0012
#endif
            }
            catch (NotSupportedException) { return null; }
        }

        internal static string DataFile(string fileName, string assemblyLocation, string assemblyCodeBase, string appBaseDirectory)
        {
            var directories = new List<string>(3);
            AddDirectory(directories, DirectoryOfPath(assemblyLocation));
            AddDirectory(directories, DirectoryOfCodeBase(assemblyCodeBase));
            AddDirectory(directories, NormalizeDirectory(appBaseDirectory));

            string fallback = null;
            for (int i = 0; i < directories.Count; ++i)
            {
                string direct = Path.Combine(directories[i], fileName);
                if (fallback == null) fallback = direct;
                if (File.Exists(direct)) return direct;
                string nested = Path.Combine(directories[i], "data", fileName);
                if (File.Exists(nested)) return nested;
            }
            return fallback ?? fileName;
        }

        private static void AddDirectory(List<string> directories, string directory)
        {
            if (string.IsNullOrEmpty(directory))
                return;
            for (int i = 0; i < directories.Count; ++i)
                if (string.Equals(directories[i], directory, StringComparison.OrdinalIgnoreCase))
                    return;
            directories.Add(directory);
        }

        private static string DirectoryOfPath(string path)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            try { return NormalizeDirectory(Path.GetDirectoryName(path)); }
            catch (Exception error) when (error is ArgumentException || error is PathTooLongException) { return null; }
        }

        private static string DirectoryOfCodeBase(string codeBase)
        {
            if (string.IsNullOrEmpty(codeBase))
                return null;
            try
            {
                if (!Uri.TryCreate(codeBase, UriKind.Absolute, out Uri uri) || !uri.IsFile)
                    return null;
                return DirectoryOfPath(uri.LocalPath);
            }
            catch (Exception error) when (error is UriFormatException || error is ArgumentException || error is PathTooLongException)
            {
                return null;
            }
        }

        private static string NormalizeDirectory(string directory)
        {
            if (string.IsNullOrEmpty(directory))
                return null;
            string trimmed = directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (trimmed.Length == 0)
                return Path.DirectorySeparatorChar.ToString();
            if (trimmed.Length == 2 && trimmed[1] == ':')
                return trimmed + Path.DirectorySeparatorChar;
            return trimmed;
        }

        internal static VietnameseLexicon LoadOptional(string path)
        {
            try
            {
                return Load(path);
            }
            catch (FileNotFoundException)
            {
                Trace.WriteLine("VietSpell: optional lexicon not found.");
                return null;
            }
            catch (DirectoryNotFoundException)
            {
                Trace.WriteLine("VietSpell: optional lexicon directory not found.");
                return null;
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException)
            {
                Trace.WriteLine($"VietSpell: cannot load optional lexicon; HRESULT=0x{error.HResult:X8}");
                return null;
            }
        }

        internal static VietnameseLexicon Load(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var reader = new BinaryReader(stream))
            {
                if (reader.ReadUInt32() != 0x584C5356 || reader.ReadUInt32() != 1)
                    throw new InvalidDataException("Unsupported VietSpell lexicon.");
                uint words = reader.ReadUInt32(), units = reader.ReadUInt32();
                uint bigrams = reader.ReadUInt32(), trigrams = reader.ReadUInt32();
                if (words > 65536 - FirstId || units > 1000000 || bigrams > 1000000 || trigrams > 1000000 ||
                    stream.Length != 24L + 4L * (words + 1) + 2L * units + 8L * bigrams + 24L * trigrams)
                    throw new InvalidDataException("Invalid VietSpell lexicon size.");
                int offsetBytes = 4 * ((int)words + 1);
                int letterBytes = 2 * (int)units;
                byte[] vocabBytes = reader.ReadBytes(offsetBytes + letterBytes);
                if (vocabBytes.Length != offsetBytes + letterBytes)
                    throw new InvalidDataException("Truncated VietSpell lexicon vocabulary.");
                byte[] vocabHash;
                using (var sha = SHA256.Create())
                {
                    byte[] prefix = new byte[8];
                    WriteUInt32LE(prefix, 0, words);
                    WriteUInt32LE(prefix, 4, units);
                    sha.TransformBlock(prefix, 0, prefix.Length, null, 0);
                    sha.TransformFinalBlock(vocabBytes, 0, vocabBytes.Length);
                    vocabHash = sha.Hash;
                }
                var offsets = new uint[words + 1];
                for (int i = 0; i < offsets.Length; ++i)
                {
                    offsets[i] = BitConverter.ToUInt32(vocabBytes, 4 * i);
                    if (offsets[i] > units || (i == 0 ? offsets[i] != 0 : offsets[i] <= offsets[i - 1]))
                        throw new InvalidDataException("Invalid VietSpell lexicon syllable offsets.");
                }
                if (offsets[words] != units)
                    throw new InvalidDataException("Invalid VietSpell lexicon syllable length.");
                var letters = new char[units];
                for (int i = 0; i < letters.Length; ++i)
                    letters[i] = (char)BitConverter.ToUInt16(vocabBytes, offsetBytes + 2 * i);
                var pairs = new uint[2][];
                var triples = new ulong[3][];
                for (int r = 0; r < pairs.Length; ++r)
                {
                    var values = pairs[r] = new uint[bigrams];
                    for (int i = 0; i < values.Length; ++i)
                    {
                        uint value = values[i] = reader.ReadUInt32();
                        if ((i > 0 && value <= values[i - 1]) || !ValidIds(value, 2, words))
                            throw new InvalidDataException("Invalid VietSpell bigram index.");
                    }
                }
                for (int r = 0; r < triples.Length; ++r)
                {
                    var values = triples[r] = new ulong[trigrams];
                    for (int i = 0; i < values.Length; ++i)
                    {
                        ulong value = values[i] = reader.ReadUInt64();
                        if ((i > 0 && value <= values[i - 1]) || !ValidIds(value, 3, words))
                            throw new InvalidDataException("Invalid VietSpell trigram index.");
                    }
                }
                return new VietnameseLexicon(offsets, letters, pairs, triples, vocabHash);
            }
        }

        private static void WriteUInt32LE(byte[] buffer, int offset, uint value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
            buffer[offset + 2] = (byte)(value >> 16);
            buffer[offset + 3] = (byte)(value >> 24);
        }

        private static bool ValidIds(ulong value, int count, uint words)
        {
            for (int i = 0; i < count; ++i, value >>= 16)
                if ((ushort)value < FirstId || (ushort)value >= FirstId + words)
                    return false;
            return value == 0;
        }

        internal int Lookup(string canonical)
        {
            int lo = 0, hi = offsets.Length - 1;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                int start = (int)offsets[mid], length = (int)offsets[mid + 1] - start;
                int common = Math.Min(canonical.Length, length), order = 0;
                for (int i = 0; i < common && order == 0; ++i)
                    order = canonical[i] - letters[start + i];
                if (order == 0)
                    order = canonical.Length - length;
                if (order == 0)
                    return mid + FirstId;
                if (order < 0) hi = mid;
                else lo = mid + 1;
            }
            return Unknown;
        }

        internal string Word(int id)
        {
            int index = id - FirstId;
            return new string(letters, (int)offsets[index], (int)(offsets[index + 1] - offsets[index]));
        }

        internal bool HasPair(int a, int b) => Array.BinarySearch(pairs[0], ((uint)a << 16) | (uint)b) >= 0;
        internal bool HasTriple(int a, int b, int c) => Array.BinarySearch(triples[0], Key(a, b, c)) >= 0;
        private static ulong Key(int a, int b, int c) => ((ulong)a << 32) | ((ulong)b << 16) | (uint)c;

        internal IEnumerableIds PairCandidates(int other, bool missingFirst) =>
            new IEnumerableIds(pairs[missingFirst ? 1 : 0], null, (ulong)other << 16);

        internal IEnumerableIds TripleCandidates(int first, int second, int third, int missing) =>
            new IEnumerableIds(null, triples[(missing + 1) % 3],
                missing == 0 ? Key(second, third, 0) : missing == 1 ? Key(third, first, 0) : Key(first, second, 0));

        internal readonly struct IEnumerableIds
        {
            private readonly uint[] pair;
            private readonly ulong[] triple;
            private readonly ulong prefix;

            internal IEnumerableIds(uint[] pair, ulong[] triple, ulong prefix)
            {
                this.pair = pair;
                this.triple = triple;
                this.prefix = prefix;
            }

            public System.Collections.Generic.IEnumerator<int> GetEnumerator()
            {
                int i = pair != null ? Array.BinarySearch(pair, (uint)prefix) : Array.BinarySearch(triple, prefix);
                int count = pair?.Length ?? triple.Length;
                for (i = i < 0 ? ~i : i; i < count; ++i)
                {
                    ulong value = pair != null ? pair[i] : triple[i];
                    if ((value & ~0xffffUL) != prefix) yield break;
                    yield return (ushort)value;
                }
            }
        }
    }

    internal static class VietnameseCanonical
    {
        internal static bool IsTone(char c) => c == '\u0300' || c == '\u0301' || c == '\u0303' || c == '\u0309' || c == '\u0323';
        internal static bool IsShape(char c) => c == '\u0302' || c == '\u0306' || c == '\u031b';

        internal static string Key(string word)
        {
            string d = word.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            char tone = '\0';
            int toneIndex = -1;
            for (int i = 0; i < d.Length; i++)
                if (IsTone(d[i]))
                {
                    if (toneIndex >= 0) return d.Normalize(NormalizationForm.FormC);
                    tone = d[i];
                    toneIndex = i;
                }
            string stem = toneIndex < 0 ? d : d.Remove(toneIndex, 1);
            int last = stem.Length - 1;
            if (last >= 1 && (stem[last] == 'i' || stem[last] == 'y') &&
                (last == 1 && "klmthsvbdnrx".IndexOf(stem[0]) >= 0 || stem == "qui" || stem == "quy"))
                stem = stem.Substring(0, last) + 'i';
            else if (toneIndex < 0 || stem.EndsWith("quy", StringComparison.Ordinal) ||
                     stem.EndsWith("qoa", StringComparison.Ordinal) || stem.EndsWith("qoe", StringComparison.Ordinal) ||
                     !(stem.EndsWith("oa", StringComparison.Ordinal) || stem.EndsWith("oe", StringComparison.Ordinal) ||
                       stem.EndsWith("uy", StringComparison.Ordinal)))
                return d.Normalize(NormalizationForm.FormC);
            return (tone == '\0' ? stem : stem + tone).Normalize(NormalizationForm.FormC);
        }
    }
}
