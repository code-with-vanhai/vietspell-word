using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;

namespace VietSpell.Probe
{
    internal sealed class VietnameseNgram
    {
        private const uint Magic = 0x474E5356; // "VSNG"
        private const uint SupportedVersion = 1;
        private const float MaxNegLogP = 16.0f;
        private const float BigramLogScale = MaxNegLogP / 65535.0f;
        private const float TrigramLogScale = MaxNegLogP / 255.0f;
        private const uint MaxBigrams = 5_000_000;
        private const uint MaxTrigrams = 10_000_000;

        internal static readonly Lazy<VietnameseNgram> Local = new Lazy<VietnameseNgram>(() =>
        {
            VietnameseLexicon lexicon = VietnameseLexicon.Local.Value;
            if (lexicon == null)
                return null;
            Assembly assembly = typeof(VietnameseNgram).Assembly;
            return LoadOptional(NgramFile(assembly.Location, VietnameseLexicon.SafeCodeBase(assembly), AppDomain.CurrentDomain.BaseDirectory), lexicon);
        });

        private readonly int vocabSize;
        private readonly float logAlpha;
        private readonly uint[] unigramCount;
        private readonly float[] unigramLogP;
        // Sorted by upper 32 bits ((w1 << 16) | w2); lower 32 bits hold (cappedCount << 16) | qLogP.
        private readonly ulong[] bigrams;
        // Sorted by upper 48 bits ((w1 << 32) | (w2 << 16) | w3); lower 16 bits hold (qLogP << 8) | cappedCount.
        private readonly ulong[] trigrams;

        private VietnameseNgram(int vocabSize, float logAlpha, uint[] unigramCount, float[] unigramLogP,
            ulong[] bigrams, ulong[] trigrams)
        {
            this.vocabSize = vocabSize;
            this.logAlpha = logAlpha;
            this.unigramCount = unigramCount;
            this.unigramLogP = unigramLogP;
            this.bigrams = bigrams;
            this.trigrams = trigrams;
        }

        // Exact retained flat value-type array bytes, excluding CLR headers and references.
        internal long PayloadBytes =>
            4L * unigramCount.Length + 4L * unigramLogP.Length + 8L * bigrams.Length + 8L * trigrams.Length;

        internal int BigramCount => bigrams.Length;
        internal int TrigramCount => trigrams.Length;

        internal static string NgramFile(string assemblyLocation) =>
            VietnameseLexicon.DataFile("ngram-vi.bin", assemblyLocation, null, AppDomain.CurrentDomain.BaseDirectory);

        internal static string NgramFile(string assemblyLocation, string assemblyCodeBase, string appBaseDirectory) =>
            VietnameseLexicon.DataFile("ngram-vi.bin", assemblyLocation, assemblyCodeBase, appBaseDirectory);

        internal static VietnameseNgram LoadOptional(string path, VietnameseLexicon lexicon)
        {
            if (lexicon == null || string.IsNullOrEmpty(path))
                return null;
            try
            {
                return Load(path, lexicon);
            }
            catch (FileNotFoundException)
            {
                Trace.WriteLine("VietSpell: optional ngram model not found.");
                return null;
            }
            catch (DirectoryNotFoundException)
            {
                Trace.WriteLine("VietSpell: optional ngram directory not found.");
                return null;
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException)
            {
                Trace.WriteLine($"VietSpell: cannot load optional ngram model; HRESULT=0x{error.HResult:X8}");
                return null;
            }
        }

        internal static VietnameseNgram Load(string path, VietnameseLexicon lexicon)
        {
            if (lexicon == null)
                throw new ArgumentNullException(nameof(lexicon));

            using (var stream = File.OpenRead(path))
            using (var headerReader = new BinaryReader(stream))
            {
                if (stream.Length < 56)
                    throw new InvalidDataException("Truncated VietSpell ngram header.");
                if (headerReader.ReadUInt32() != Magic || headerReader.ReadUInt32() != SupportedVersion)
                    throw new InvalidDataException("Unsupported VietSpell ngram model.");
                uint wordCount = headerReader.ReadUInt32();
                byte[] vocabHash = headerReader.ReadBytes(32);
                if (wordCount != (uint)lexicon.WordCount || !lexicon.MatchesVocabHash(vocabHash))
                    throw new InvalidDataException("VietSpell ngram model does not match lexicon vocabulary.");
                uint biCount = headerReader.ReadUInt32();
                uint triCount = headerReader.ReadUInt32();
                uint alphaMilli = headerReader.ReadUInt32();
                if (biCount > MaxBigrams || triCount > MaxTrigrams || alphaMilli == 0 || alphaMilli > 1000)
                    throw new InvalidDataException("Invalid VietSpell ngram header counts.");

                int vocabSize = VietnameseLexicon.FirstId + (int)wordCount;
                float logAlpha = (float)Math.Log(alphaMilli / 1000.0);

                using (var deflate = new DeflateStream(stream, CompressionMode.Decompress, leaveOpen: true))
                using (var buffered = new BufferedStream(deflate, 65536))
                using (var reader = new BinaryReader(buffered))
                {
                    var uniCount = new uint[vocabSize];
                    var uniLogP = new float[vocabSize];
                    for (int i = 0; i < vocabSize; ++i)
                    {
                        uniCount[i] = reader.ReadUInt32();
                        float lp = reader.ReadSingle();
                        if (float.IsNaN(lp) || float.IsInfinity(lp) || lp > 0.0f)
                            throw new InvalidDataException("Invalid VietSpell unigram probability.");
                        uniLogP[i] = lp;
                    }

                    var biArray = new ulong[biCount];
                    ulong prevBi = 0;
                    for (int i = 0; i < biArray.Length; ++i)
                    {
                        ulong delta = ReadUleb128(reader);
                        if (i > 0 && delta == 0)
                            throw new InvalidDataException("Non-monotonic VietSpell bigram key.");
                        ulong key = prevBi + delta;
                        if (key < prevBi || key > 0xFFFFFFFFUL)
                            throw new InvalidDataException("Out-of-range VietSpell bigram key.");
                        int w1 = (int)(key >> 16);
                        int w2 = (int)(key & 0xFFFFUL);
                        if (w1 == VietnameseLexicon.Unknown || w2 == VietnameseLexicon.Unknown ||
                            w1 >= vocabSize || w2 >= vocabSize)
                            throw new InvalidDataException("Invalid VietSpell bigram IDs.");
                        ushort count = reader.ReadUInt16();
                        ushort qLogP = reader.ReadUInt16();
                        biArray[i] = (key << 32) | ((ulong)count << 16) | qLogP;
                        prevBi = key;
                    }

                    var triArray = new ulong[triCount];
                    ulong prevTri = 0;
                    for (int i = 0; i < triArray.Length; ++i)
                    {
                        ulong delta = ReadUleb128(reader);
                        if (i > 0 && delta == 0)
                            throw new InvalidDataException("Non-monotonic VietSpell trigram key.");
                        ulong key = prevTri + delta;
                        if (key < prevTri || key > 0xFFFFFFFFFFFFUL)
                            throw new InvalidDataException("Out-of-range VietSpell trigram key.");
                        int w1 = (int)(key >> 32);
                        int w2 = (int)((key >> 16) & 0xFFFFUL);
                        int w3 = (int)(key & 0xFFFFUL);
                        if (w1 == VietnameseLexicon.Unknown || w2 == VietnameseLexicon.Unknown ||
                            w3 == VietnameseLexicon.Unknown ||
                            w1 >= vocabSize || w2 >= vocabSize || w3 >= vocabSize)
                            throw new InvalidDataException("Invalid VietSpell trigram IDs.");
                        byte qLogP = reader.ReadByte();
                        byte count = reader.ReadByte();
                        triArray[i] = (key << 16) | ((ulong)qLogP << 8) | count;
                        prevTri = key;
                    }

                    return new VietnameseNgram(vocabSize, logAlpha, uniCount, uniLogP, biArray, triArray);
                }
            }
        }

        private static ulong ReadUleb128(BinaryReader reader)
        {
            ulong value = 0;
            int shift = 0;
            while (shift < 64)
            {
                byte b = reader.ReadByte();
                value |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                    return value;
                shift += 7;
            }
            throw new InvalidDataException("Malformed varint in VietSpell ngram model.");
        }

        internal uint UnigramCount(int id) =>
            (uint)id < (uint)vocabSize ? unigramCount[id] : 0u;

        internal float UnigramLogP(int id) =>
            (uint)id < (uint)vocabSize ? unigramLogP[id] : unigramLogP[VietnameseLexicon.Unknown];

        internal bool TryGetBigram(int a, int b, out int count, out float logP)
        {
            if ((uint)a >= (uint)vocabSize || (uint)b >= (uint)vocabSize ||
                a == VietnameseLexicon.Unknown || b == VietnameseLexicon.Unknown)
            {
                count = 0;
                logP = 0f;
                return false;
            }
            ulong target = ((ulong)(uint)a << 48) | ((ulong)(uint)b << 32);
            int lo = 0, hi = bigrams.Length - 1;
            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                ulong key = bigrams[mid] & 0xFFFFFFFF00000000UL;
                if (key == target)
                {
                    ulong entry = bigrams[mid];
                    count = (int)((entry >> 16) & 0xFFFFUL);
                    logP = -(float)(entry & 0xFFFFUL) * BigramLogScale;
                    return true;
                }
                if (key < target) lo = mid + 1;
                else hi = mid - 1;
            }
            count = 0;
            logP = 0f;
            return false;
        }

        internal bool TryGetTrigram(int a, int b, int c, out int count, out float logP)
        {
            if ((uint)a >= (uint)vocabSize || (uint)b >= (uint)vocabSize || (uint)c >= (uint)vocabSize ||
                a == VietnameseLexicon.Unknown || b == VietnameseLexicon.Unknown || c == VietnameseLexicon.Unknown)
            {
                count = 0;
                logP = 0f;
                return false;
            }
            ulong target = ((ulong)(uint)a << 48) | ((ulong)(uint)b << 32) | ((ulong)(uint)c << 16);
            int lo = 0, hi = trigrams.Length - 1;
            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                ulong key = trigrams[mid] & 0xFFFFFFFFFFFF0000UL;
                if (key == target)
                {
                    ulong entry = trigrams[mid];
                    logP = -(float)((entry >> 8) & 0xFFUL) * TrigramLogScale;
                    count = (int)(entry & 0xFFUL);
                    return true;
                }
                if (key < target) lo = mid + 1;
                else hi = mid - 1;
            }
            count = 0;
            logP = 0f;
            return false;
        }

        internal float LogProb2(int a, int b)
        {
            if (TryGetBigram(a, b, out _, out float lp2))
                return lp2;
            return logAlpha + UnigramLogP(b);
        }

        internal float LogProb3(int a, int b, int c)
        {
            if (TryGetTrigram(a, b, c, out _, out float lp3))
                return lp3;
            if (TryGetBigram(b, c, out _, out float lp2))
                return logAlpha + lp2;
            return 2.0f * logAlpha + UnigramLogP(c);
        }

        internal int BigramSupport(int a, int b) => TryGetBigram(a, b, out int c, out _) ? c : 0;
        internal int TrigramSupport(int a, int b, int c) => TryGetTrigram(a, b, c, out int cnt, out _) ? cnt : 0;

        /// <summary>
        /// Bidirectional 3-gram log-likelihood contribution of placing <paramref name="wordId"/> at
        /// <paramref name="index"/> inside a clause sequence wrapped with BOS at 0 and EOS at Length - 1.
        /// </summary>
        internal float ScoreWindow(int[] seq, int index, int wordId)
        {
            float score = index >= 2
                ? LogProb3(seq[index - 2], seq[index - 1], wordId)
                : LogProb2(seq[index - 1], wordId);
            score += LogProb3(seq[index - 1], wordId, seq[index + 1]);
            if (index + 2 < seq.Length)
                score += LogProb3(wordId, seq[index + 1], seq[index + 2]);
            return score;
        }
    }
}
