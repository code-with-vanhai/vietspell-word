using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VietSpell.Probe;

internal static class RulesChecks
{
    private static void Check(string text, params (string original, string suggestion)[] expected)
    {
        var matches = VietnameseRules.Local.Value.Find(text).ToArray();
        var result = matches.Select(m => (text.Substring(m.Start, m.End - m.Start), m.Suggestion));
        if (!result.SequenceEqual(expected))
            throw new InvalidOperationException($"Unexpected result for: {text} -- {string.Join(", ", result)}");
        for (int i = 1; i < matches.Length; ++i)
            if (matches[i - 1].End > matches[i].Start)
                throw new InvalidOperationException("Overlapping or out-of-order findings.");
    }

    private static void CheckEditorialHintToggle()
    {
        const string text = "Bổ xung hồ sơ rồi sát nhập hai phòng; yếu điểm và bản nháp cần rà lại.";
        var baseline = VietnameseRules.Local.Value.Find(text).ToArray();
        var personal = new PhraseRules(new[] { new PhraseRule("bản nháp", null) });
        var editorial = PhraseRules.Local.Value;
        var enabled = PhraseRules.Merge(text, baseline, personal, editorial).ToArray();
        var disabled = PhraseRules.Merge(text, baseline, personal, editorial, includeEditorialHints: false).ToArray();
        var editorialHint = enabled.Single(m => m.Channel == FindingChannel.Editorial && m.IsHint);
        if (text.Substring(editorialHint.Start, editorialHint.End - editorialHint.Start) != "yếu điểm" ||
            !disabled.SequenceEqual(enabled.Where(m => m.Channel != FindingChannel.Editorial || !m.IsHint)) ||
            !disabled.Any(m => m.Channel == FindingChannel.Editorial && m.Suggestion == "sáp nhập") ||
            !disabled.Any(m => m.Channel == FindingChannel.Personal && m.IsHint) ||
            !disabled.Any(m => m.Channel == FindingChannel.Spelling && m.Suggestion == "sung"))
            throw new InvalidOperationException("The editorial hint toggle changed a correction, personal reminder, or v5 result.");
    }

    private static void Main(string[] args)
    {
        if (args.Length == 4 && args[0] == "--scan")
        {
            ScanCorpus(args[1], args[2], args[3]);
            return;
        }
        if (args.Length == 5 && args[0] == "--scan-phase2")
        {
            ScanCorpusPhase2(args[1], args[2], args[3], args[4]);
            return;
        }
        if (args.Length > 0 && args[0] == "--benchmark-editorial")
        {
            EditorialChecks.Benchmark(args);
            return;
        }
        EditorialChecks.Run();
        CheckEditorialHintToggle();
        Check("phát triểnn, ngầâm, mó\u0300n.", ("triểnn", null), ("ngầâm", null), ("mó\u0300n", null));
        Check("🙂 tiến độ chậmm; nghầm tiếng nhỏ; viết đẽp.", ("chậmm", null), ("nghầm", null), ("đẽp", null));
        Check("Bổ xung phụ lục rồi bổ xung danh mục.", ("xung", "sung"), ("xung", "sung"));
        string nfd = "chậmm".Normalize(NormalizationForm.FormD);
        var nfdText = "🙂 chậmm / " + nfd;
        Check(nfdText, ("chậmm", null), (nfd, null));
        var offsets = VietnameseRules.Local.Value.Find(nfdText).Select(m => m.Start);
        if (!offsets.SequenceEqual(new[] {3, 11}))
            throw new InvalidOperationException("UTF-16 offsets do not identify the two occurrences.");
        Check("Xuất xắc, xữ lý tài liêu.", ("xắc", "sắc"), ("xữ", "xử"), ("liêu", "liệu"));
        Check("Nguyễn Minh An dùng Microsoft Word, café, database. Bổ sung, xử lý, quốc ngữ, giếng, chuối, cứu, luyện, ảnh, xuýt, khuỷu, khuya, nứt, chứa, hòa, hoà, lí, lý.");
        Check("BỔ XUNG; Bổ Xung; bổ\txung; bổ\rxung; bổ\u0007xung; bổ-xung; bỏ dấu ascii; 12chậmm chậmm_2.");
        Check("");
        Check("Khépp cửa. “Gọnn lại!”", ("Khépp", null), ("Gọnn", null));
        Check("Nhóm cần hổ trợ, lưu trử và thực thii kế hoạch.",
            ("hổ", "hỗ"), ("trử", "trữ"), ("thii", "thi"));
        Check("Chưc năng xem lịch đã bật.", ("Chưc", null));
        Check("Yêu cầu đièu kiên phù hợp.", ("đièu kiên", "điều kiện"));
        Check("Gọnn Nam trao đổi với bà Khépp. KHÉPP là mã mẫu. Tuyến rơ-moóc qua vùng đắk lắk, krông và xe goòng.");
        Check("Quà tặng gồm xoong, bánh giầy. Trích très bien; mã VN-khépp-01; https://chậmm.vn và chậmm@example.net.");
        Check("Họ gởi gắm niềm tin, thực hiện sát nhập theo trích dẫn và bàn về nguyên tắc dùng bàn bạt ngoài trời.");
        Check("Chọn lịch trình bay; tính chính xác nhân với hệ số; đảm bảo quan điểm về đôi chiếu cói và hướng dân sinh.");
        Check("Bảo quản thùng đúng cách, giữ an toàn trong chương trình bay thử và dẫn người dân qua hai đầu cầu.");
        string repeatNfd = "phưương".Normalize(NormalizationForm.FormD);
        Check("Lỗi khhó, phưương, " + repeatNfd + ", nghhiêm và bảoo.", ("khhó", null), ("phưương", null),
            (repeatNfd, null), ("nghhiêm", null), ("bảoo", null));
        string nfdFirst = "xữ".Normalize(NormalizationForm.FormD);
        Check("🙂 " + nfdFirst + " lý rồi xữ lý.", (nfdFirst, "xử"), ("xữ", "xử"));
        if (VietnameseRules.Local.Value.Find("🙂 " + nfdFirst + " lý").Single().Start != 3)
            throw new InvalidOperationException("A narrowed NFD span lost its original UTF-16 offset.");
        Check("thân iêu", ("iêu", null));
        Check("Iêu nhé; iên, iết, iêm, iêng, iếc, iếp.", ("Iêu", null), ("iên", null), ("iết", null),
            ("iêm", null), ("iêng", null), ("iếc", null), ("iếp", null));
        Check("cé, cí, ngề, ngí, gế, gẻ, bă, câ, tiê, yê, phươ, muô.",
            ("cé", null), ("cí", null), ("ngề", null), ("ngí", null), ("gế", null), ("gẻ", null),
            ("bă", null), ("câ", null), ("tiê", null), ("yê", null), ("phươ", null), ("muô", null));
        var strict = new[] { "iêu", "iết", "ngề", "gế", "bă", "câ", "tiê", "yê", "phươ", "muô" };
        var strictNfd = strict.Select(token => token.Normalize(NormalizationForm.FormD)).ToArray();
        Check(string.Join(" / ", strictNfd), strictNfd.Select(token => (token, (string)null)).ToArray());
        const string mixedIe = "🙂 thân iêu / thân ie\u0302u";
        Check(mixedIe, ("iêu", null), ("ie\u0302u", null));
        if (!VietnameseRules.Local.Value.Find(mixedIe).Select(m => (m.Start, m.End))
            .SequenceEqual(new[] { (8, 11), (19, 23) }))
            throw new InvalidOperationException("Mixed NFC/NFD onsetless iê lost its original UTF-16 span.");
        Check("Giếng, giá, gió, giầy, yêu, yên, yết, yểu, tiêu, kiêu, nhiều, chiều, khuyên, khuya, phương, muôn, cắm, cân.");
        Check("Café và très bien; café, cité, center, city, ngi. Chữ cê, ă và â; goòng và xoong.");
        Check("Iên Phạm gặp ông Gế. IÊU và NGỀ là mã. Tên phiên âm Giê-su.");
        Check("dực rỡ, líu no, trò truyện, trân chọng, thân iêu.", ("iêu", null));
        CheckOov();
        CheckPhase2();
        CheckOovViaNgramSynthetic();
        CheckTierAContext();
        CheckCompactUpgrades();
        CheckRealCorpusQ1Q2();
        CheckSnippets();
        // Prove structural detections do not depend on any mapped correction pair.
        var withoutPairs = new VietnameseRules(new StringReader(string.Empty));
        var unlisted = withoutPairs.Find("chậmm thàh đẽp").ToArray();
        if (unlisted.Length != 3 || unlisted.Any(m => m.Suggestion != null))
            throw new InvalidOperationException("Independent syllable checks lost coverage or invented a suggestion.");
        Console.WriteLine("Rule, OOV, Phase 2, and Q1/Q2 checks passed: fallback, vocab-hash, bidirectional 3-gram, Q1/Q2 OOV-via-ngram, includeContext toggle, ASCII/English, variants, veto, ambiguity, precedence, and UTF-16 spans.");
    }

    private static void CheckSnippets()
    {
        const string first = "🙂 phụ lục: bổ xung danh mục.\r";
        const string second = "Bổ xung sau phần mở đầu.\u0007";
        var a = IssueSnippet.From(first, first.IndexOf("xung", StringComparison.Ordinal), first.IndexOf("xung", StringComparison.Ordinal) + 4);
        var b = IssueSnippet.From(second, 3, 7);
        if (a.Before != "🙂 phụ lục: bổ " || a.After != " danh mục." || b.Before != "Bổ " || b.After != " sau phần mở đầu.")
            throw new InvalidOperationException("Distinct findings lost their original paragraph context.");

        string tail = new string('a', 25);
        string head = new string('a', 24);
        const string error = "cha\u0323\u0302mm";
        foreach (string cluster in new[] { "🙂", "a\u0302\u0301" })
        {
            string text = cluster + head + error + tail + cluster;
            int start = cluster.Length + head.Length;
            var snippet = IssueSnippet.From(text, start, start + error.Length);
            if (snippet.Before != "…" + head || snippet.After != tail + "…")
                throw new InvalidOperationException("Clipping split a surrogate pair or an NFD character.");
        }

        const string separate = "không lấy\rchậmm\nkhông lấy";
        var bounded = IssueSnippet.From(separate, 10, 15);
        if (bounded.Before.Length != 0 || bounded.After.Length != 0)
            throw new InvalidOperationException("A snippet crossed a hard Word line boundary.");

        // Whole-word snapping: never slice mid-word like "...ã giả lập".
        const string midWord = "Chú thích dài: Mã giả lập thêm nghiệm bổ xung dữ liệu kiểm thử bổ sung dài hơn.";
        int xungPos = midWord.IndexOf("xung", StringComparison.Ordinal);
        // start - 25 lands directly on 'ã' inside "Mã" (index 16), and end + 26 lands mid-word inside "dài".
        var snapped = IssueSnippet.From(midWord, xungPos, xungPos + 4);
        if (snapped.Before != "…giả lập thêm nghiệm bổ " || snapped.After != " dữ liệu kiểm thử bổ sung…")
            throw new InvalidOperationException($"Snippet did not snap cleanly to whole words: '{snapped.Before}' | '{snapped.After}'");
    }

    private static void CheckOov()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".bin");
        try
        {
            var rules = VietnameseRules.Local.Value;
            foreach (string location in new[] { null, "", "VietSpell.Probe.dll" })
                if (VietnameseLexicon.LexiconFile(location) != Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lexicon-vi.bin"))
                    throw new InvalidOperationException("An assembly without a directory did not fall back to the application directory.");
            if (VietnameseLexicon.LexiconFile(Path.Combine(Path.GetTempPath(), "VietSpell.Probe.dll")) !=
                Path.Combine(Path.GetTempPath(), "lexicon-vi.bin"))
                throw new InvalidOperationException("The lexicon was not resolved beside the assembly.");
            if (VietnameseLexicon.LoadOptional(path) != null ||
                OovCompound.FindAll(rules, null, "bổ xung, thân iêu, trân chọng").Count() != 2)
                throw new InvalidOperationException("A missing index did not preserve Tier 1.");
            File.WriteAllBytes(path, new byte[] { 0x56 });
            if (VietnameseLexicon.LoadOptional(path) != null)
                throw new InvalidOperationException("An incomplete index was loaded.");
            WriteTestIndex(path, new[] { "trân trọng", "cẩm nang", "nghiên trân", "khảo sát", "khạo sát",
                "bình hoà", "thuý kiều", "khoẻ mạnh", "lí luận", "kĩ thuật", "mĩ thuật", "tỉ lệ", "qui định",
                "giữ bình an", "gìn giữ sức" });
            var lexicon = VietnameseLexicon.Load(path);
            using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            foreach (string pair in new[] { "hòa hoà", "thúy thuý", "khỏe khoẻ", "lí lý", "kĩ kỹ", "mĩ mỹ", "tỉ tỷ", "qui quy" })
            {
                string[] forms = pair.Split(' ');
                int first = lexicon.Lookup(VietnameseCanonical.Key(forms[0]));
                int second = lexicon.Lookup(VietnameseCanonical.Key(forms[1].Normalize(NormalizationForm.FormD)));
                if (first < VietnameseLexicon.FirstId || first != second)
                    throw new InvalidOperationException($"Variants did not resolve to the same non-sentinel ID: {pair}");
            }
            var oov = new OovCompound(lexicon);
            string nfd = "chọng".Normalize(NormalizationForm.FormD);
            Assert("🙂 trân " + nfd + "; cẫm nang; trân chọng, trân chọng, trân chọng.",
                (nfd, "trọng"), ("cẫm", "cẩm"), ("chọng", "trọng"), ("chọng", "trọng"), ("chọng", "trọng"));
            var hit = OovCompound.FindAll(rules, oov, "🙂 trân " + nfd).Single();
            if (hit.Start != 8 || hit.End != 8 + nfd.Length || hit.Context != "trân " + nfd + " → trân trọng")
                throw new InvalidOperationException("OOV lost UTF-16 offsets or original context.");
            Assert("gữ bình an; giữ bỉnh an; gìn giữ sứt.", ("gữ", "giữ"), ("bỉnh", "bình"), ("sứt", "sức"));
            Assert("khẫo sát; nghiên trân chọng; bình hòa; trân chong; café.");
            foreach (string mark in new[] { ",", ".", ";", ":", "(", ")", "“", "”", "—", "\t", "\r" })
                Assert("trân" + mark + " chọng");
            Assert("trân-chọng; trân CHỌNG; chọng@example.com; Chọng Nguyễn.");
            Assert("bổ xung; thân iêu; trân chọng.", ("xung", "sung"), ("iêu", null), ("chọng", "trọng"));
            var testRules = new VietnameseRules(new StringReader("trân chọng\ttrân trọng\nthân iêu\tthân yêu"));
            var precedence = OovCompound.FindAll(testRules, oov, "trân chọng; thân iêu").ToArray();
            if (precedence.Length != 2 || !precedence.Select(m => m.Suggestion).SequenceEqual(new[] { "trọng", "yêu" }) ||
                precedence.Any(m => m.Context != null))
                throw new InvalidOperationException("Tier 1 TSV did not win over lower-priority findings.");
            oov = new OovCompound(lexicon);
            oov.ObserveNames("Báo Cáo Trân Trọng");
            Assert("Em luôn trân chọng những khoảnh khắc.", ("chọng", "trọng"));
            oov = new OovCompound(lexicon);
            oov.ObserveNames("Gặp bác Chọng.");
            Assert("Em luôn trân chọng.");
            oov.ObserveNames("Gặp bác Cho\u0323ng ở sân.");
            Assert("trân chọng");
            Assert("Em luôn trân " + nfd + ".");
            Assert("cẫm nang", ("cẫm", "cẩm"));
            var ignored = new DocumentIgnoredWords();
            ignored.Add(nfd);
            if (!ignored.Contains("Chọng") || ignored.Contains("trọng") || new DocumentIgnoredWords().Contains("chọng"))
                throw new InvalidOperationException("The ignore leaked across documents or did not match Unicode equivalents.");

            void Assert(string text, params (string Word, string Suggestion)[] expected)
            {
                var matches = OovCompound.FindAll(rules, oov, text).ToArray();
                var actual = matches.Select(m => (text.Substring(m.Start, m.End - m.Start), m.Suggestion));
                if (!actual.SequenceEqual(expected) || matches.Zip(matches.Skip(1), (a, b) => a.End > b.Start).Any(x => x))
                    throw new InvalidOperationException($"Unexpected combined findings for {text}: {string.Join(", ", actual)}");
            }
        }
        finally { File.Delete(path); }
    }

    private static void CheckPhase2()
    {
        string lexPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".lex.bin");
        string lexAltPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".lex2.bin");
        string ngramPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".ng.bin");
        try
        {
            var rules = VietnameseRules.Local.Value;
            foreach (string location in new[] { null, "", "VietSpell.Probe.dll" })
                if (VietnameseNgram.NgramFile(location) != Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ngram-vi.bin"))
                    throw new InvalidOperationException("An assembly without a directory did not fall back to the application directory for ngram-vi.bin.");
            if (VietnameseNgram.NgramFile(Path.Combine(Path.GetTempPath(), "VietSpell.Probe.dll")) !=
                Path.Combine(Path.GetTempPath(), "ngram-vi.bin"))
                throw new InvalidOperationException("The ngram model was not resolved beside the assembly.");

            // Build test lexicon containing both real-word pairs, OOV compounds, and canonical variants.
            var compounds = new[]
            {
                "rực rỡ", "líu lo", "trò chuyện", "trân trọng", "mua bán", "bình hoà",
                "lí luận", "kĩ thuật", "mĩ thuật", "tỉ lệ", "qui định", "chân thành", "chân thảnh",
                "xảy ra", "gửi đi"
            };
            var extraWords = new[]
            {
                "thật", "dực", "no", "hót", "khiến", "vui", "vẻ", "truyện", "trước",
                "đi", "bàn", "gỗ", "dùng", "đã", "rất", "một", "bức", "tranh", "thân",
                "tiếng", "chim", "tôi", "anh", "chân", "thành", "thảnh", "thạnh",
                "chơi", "dân", "gian", "các", "bạn", "học", "sinh", "khi", "vào", "lớp",
                "hôm", "qua", "ràng", "bước", "số", "tài", "liệu", "cũ", "vẫn", "từ",
                "xẩy", "hoặc", "gởi", "ra"
            };
            WriteTestIndex(lexPath, compounds, extraWords);
            WriteTestIndex(lexAltPath, compounds.Concat(new[] { "mới tinh" }).ToArray(), extraWords);

            var lexicon = VietnameseLexicon.Load(lexPath);
            var altLexicon = VietnameseLexicon.Load(lexAltPath);

            // Missing and corrupt ngram fallback.
            if (VietnameseNgram.LoadOptional(ngramPath, lexicon) != null)
                throw new InvalidOperationException("A missing ngram file was loaded.");
            File.WriteAllBytes(ngramPath, new byte[] { 0x56, 0x53, 0x4E, 0x47, 1, 0, 0, 0 });
            if (VietnameseNgram.LoadOptional(ngramPath, lexicon) != null)
                throw new InvalidOperationException("A truncated ngram file was loaded.");

            // Build synthetic VSNG v1 corpus pinned to lexPath.
            var corpus = new List<string>();
            for (int i = 0; i < 60; ++i)
            {
                corpus.Add("một bức tranh thật rực rỡ");
                corpus.Add("tiếng chim hót líu lo khiến tôi vui vẻ");
                corpus.Add("vui vẻ trò chuyện trước");
                corpus.Add("đi mua bán rất nhiều");
                corpus.Add("bình hoà lí luận kĩ thuật mĩ thuật tỉ lệ qui định");
                corpus.Add("một số tài liệu cũ vẫn dùng từ xảy ra hoặc gửi đi");
            }
            for (int i = 0; i < 12; ++i)
            {
                corpus.Add("đi mua bàn gỗ");
                corpus.Add("tôi rất thích bàn gỗ");
            }
            // Add filler clauses so unigram background mass is realistic (giving strong PMI for real collocations).
            for (int i = 0; i < 150; ++i)
            {
                corpus.Add("tôi dùng rất một bức tranh vui vẻ trước");
                corpus.Add("anh đã đi trước một bức tranh gỗ");
                corpus.Add("tiếng chim vui vẻ thật đẹp");
            }
            // Ambiguous pair: "chân thành" and "chân thảnh" both strongly and equally attested -> "chân thạnh" must stay silent.
            for (int i = 0; i < 40; ++i)
            {
                corpus.Add("tôi rất chân thành trước");
                corpus.Add("tôi rất chân thảnh trước");
            }
            // Add some background frequency for dực, no, truyện, thạnh so they are real words.
            for (int i = 0; i < 10; ++i)
            {
                corpus.Add("một dực trước");
                corpus.Add("rất no trước");
                corpus.Add("một truyện vui");
                corpus.Add("rất thạnh trước");
            }

            WriteTestNgram(ngramPath, lexPath, lexicon, corpus);

            // Vocabulary-hash mismatch must safely reject via LoadOptional.
            if (VietnameseNgram.LoadOptional(ngramPath, altLexicon) != null)
                throw new InvalidOperationException("An ngram model with mismatched lexicon vocabulary hash was loaded.");

            var ngram = VietnameseNgram.Load(ngramPath, lexicon);
            // File handle must be closed immediately after load.
            using (File.Open(ngramPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }

            var oov = new OovCompound(lexicon);
            var ctx = new RealWordContext(lexicon, ngram);

            // 1. Bidirectional 3-gram scoring: left-edge (dực rỡ -> rực) & right-edge (líu no -> lo, trò truyện -> chuyện).
            AssertAll("một bức tranh thật dực rỡ.",
                ("dực", "rực", FindingChannel.Context));
            AssertAll("tiếng chim hót líu no khiến tôi vui vẻ.",
                ("no", "lo", FindingChannel.Context));
            AssertAll("vui vẻ trò truyện trước.",
                ("truyện", "chuyện", FindingChannel.Context));

            // 2. Vietnamese ASCII syllable (no -> lo) works without breaking English words.
            AssertAll("Microsoft database center no error found.");
            AssertAll("tôi dùng database Microsoft center vui vẻ.");

            // 3. Canonical variants never flagged.
            AssertAll("bình hòa bình hoà lí luận lý luận kĩ thuật kỹ thuật mĩ thuật mỹ thuật tỉ lệ tỷ lệ qui định quy định.");

            // 4. Clean-bigram veto preserves attested "bàn gỗ".
            AssertAll("đi mua bàn gỗ.");

            // 5. Ambiguity silence when two confusion candidates tie.
            AssertAll("tôi rất chân thạnh trước.");

            // 6. Strict span precedence: Tier 1 TSV > Tier 1 Cấu trúc > Phase 1 OOV > Phase 2 Real-word.
            AssertAll("bổ xung, thân iêu, trân chọng, thật dực rỡ.",
                ("xung", "sung", FindingChannel.Spelling),
                ("iêu", null, FindingChannel.Spelling),
                ("chọng", "trọng", FindingChannel.Spelling),
                ("dực", "rực", FindingChannel.Context));

            // TSV rule overrides Phase 2 on the same span.
            var overrideRules = new VietnameseRules(new StringReader("dực rỡ\trực rỡ"));
            var overrideHits = RealWordContext.FindAll(overrideRules, oov, ctx, "thật dực rỡ.").ToArray();
            if (overrideHits.Length != 1 || overrideHits[0].Channel != FindingChannel.Spelling || overrideHits[0].Suggestion != "rực")
                throw new InvalidOperationException("Tier 1 TSV did not take precedence over Phase 2 Context.");

            // 7. NFD + emoji UTF-16 offsets exact.
            string nfdDuc = "dực".Normalize(NormalizationForm.FormD);
            string emojiNfd = "🙂 thật " + nfdDuc + " rỡ.";
            var emojiHit = RealWordContext.FindAll(rules, oov, ctx, emojiNfd).Single();
            int expectedStart = "🙂 thật ".Length;
            if (emojiHit.Start != expectedStart || emojiHit.End != expectedStart + nfdDuc.Length ||
                emojiHit.Suggestion != "rực" || emojiHit.Channel != FindingChannel.Context)
                throw new InvalidOperationException($"Phase 2 lost exact UTF-16 NFD/emoji span: {emojiHit.Start}..{emojiHit.End}");

            // 8. Mid-sentence proper name protection & Title Case heading context preservation (MAJOR-1).
            var namedCtx = new RealWordContext(lexicon, ngram);
            namedCtx.ObserveNames("Gặp anh Dực ở sân.");
            if (RealWordContext.FindAll(rules, oov, namedCtx, "thật dực rỡ.").Any())
                throw new InvalidOperationException("Observed proper name was not protected by Phase 2.");

            var headingOov = new OovCompound(lexicon);
            var headingCtx = new RealWordContext(lexicon, ngram);
            headingOov.ObserveNames("Chơi Trò Dân Gian");
            headingCtx.ObserveNames("Chơi Trò Dân Gian");
            var headingHits = RealWordContext.FindAll(rules, headingOov, headingCtx,
                "Các bạn học sinh vui vẻ trò truyện trước khi vào lớp.").ToArray();
            if (headingHits.Length != 1 || headingHits[0].Suggestion != "chuyện" ||
                headingHits[0].Channel != FindingChannel.Context)
                throw new InvalidOperationException("Title Case heading broke neighboring n-gram context for 'trò truyện'.");

            // 9. Post-comma single-syllable proper name must be tagged as <CAP> (MAJOR-2).
            AssertAll("Hôm qua, Dực rỡ ràng bước vào lớp.");

            // 10. Valid parallel regional/historical spelling variants must not be flagged (MINOR-3).
            AssertAll("Một số tài liệu cũ vẫn dùng từ xẩy ra hoặc gởi đi.");

            // 11. VSTO shadow-copy path resolution (CodeBase, BaseDirectory, data/ fallback, malformed CodeBase).
            CheckShadowCopyResolution(lexPath, ngramPath);

            void AssertAll(string text, params (string Word, string Suggestion, FindingChannel Channel)[] expected)
            {
                var matches = RealWordContext.FindAll(rules, oov, ctx, text).ToArray();
                var actual = matches.Select(m => (text.Substring(m.Start, m.End - m.Start), m.Suggestion, m.Channel));
                if (!actual.SequenceEqual(expected) || matches.Zip(matches.Skip(1), (a, b) => a.End > b.Start).Any(x => x))
                    throw new InvalidOperationException($"Unexpected Phase 2 findings for '{text}': {string.Join(", ", actual)}");
            }
        }
        finally
        {
            if (File.Exists(lexPath)) File.Delete(lexPath);
            if (File.Exists(lexAltPath)) File.Delete(lexAltPath);
            if (File.Exists(ngramPath)) File.Delete(ngramPath);
        }
    }

    private static void CheckShadowCopyResolution(string sourceLexPath, string sourceNgramPath)
    {
        string root = Path.Combine(Path.GetTempPath(), "vietspell-shadow-" + Guid.NewGuid().ToString("N"));
        string shadowDir = Path.Combine(root, "dl3-shadow");
        string installDir = Path.Combine(root, "install");
        string emptyBase = Path.Combine(root, "empty-base");
        Directory.CreateDirectory(shadowDir);
        Directory.CreateDirectory(installDir);
        Directory.CreateDirectory(emptyBase);
        try
        {
            string shadowDll = Path.Combine(shadowDir, "VietSpell.Probe.dll");
            string installDll = Path.Combine(installDir, "VietSpell.Probe.dll");
            string installLex = Path.Combine(installDir, "lexicon-vi.bin");
            string installNgram = Path.Combine(installDir, "ngram-vi.bin");
            File.Copy(sourceLexPath, installLex);
            File.Copy(sourceNgramPath, installNgram);
            string codeBase = new Uri(installDll).AbsoluteUri;

            // Shadow-copy Location has no .bin -> must resolve via CodeBase and load both files.
            string resolvedLex = VietnameseLexicon.LexiconFile(shadowDll, codeBase, emptyBase);
            string resolvedNgram = VietnameseNgram.NgramFile(shadowDll, codeBase, emptyBase);
            if (!string.Equals(resolvedLex, installLex, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(resolvedNgram, installNgram, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Shadow-copy CodeBase resolution failed: '{resolvedLex}', '{resolvedNgram}'");
            var loadedLex = VietnameseLexicon.LoadOptional(resolvedLex);
            var loadedNgram = VietnameseNgram.LoadOptional(resolvedNgram, loadedLex);
            if (loadedLex == null || loadedNgram == null)
                throw new InvalidOperationException("Shadow-copy resolved lexicon/ngram failed to load.");

            // Malformed or non-file CodeBase must never throw and must fall back cleanly to AppDomain BaseDirectory.
            foreach (string badCodeBase in new[] { null, "", ":::bad-uri", "not a uri", "https://example.com/VietSpell.Probe.dll" })
            {
                string lexByBase = VietnameseLexicon.LexiconFile(shadowDll, badCodeBase, installDir);
                string ngramByBase = VietnameseNgram.NgramFile(shadowDll, badCodeBase, installDir);
                if (!string.Equals(lexByBase, installLex, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(ngramByBase, installNgram, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"BaseDirectory fallback failed for CodeBase '{badCodeBase}': '{lexByBase}', '{ngramByBase}'");
            }

            // Subdirectory data/ fallback when .bin files live under data/.
            string nestedDir = Path.Combine(installDir, "data");
            Directory.CreateDirectory(nestedDir);
            string nestedLex = Path.Combine(nestedDir, "lexicon-vi.bin");
            string nestedNgram = Path.Combine(nestedDir, "ngram-vi.bin");
            File.Move(installLex, nestedLex);
            File.Move(installNgram, nestedNgram);
            string resolvedNestedLex = VietnameseLexicon.LexiconFile(shadowDll, codeBase, emptyBase);
            string resolvedNestedNgram = VietnameseNgram.NgramFile(shadowDll, codeBase, emptyBase);
            if (!string.Equals(resolvedNestedLex, nestedLex, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(resolvedNestedNgram, nestedNgram, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Nested data/ fallback failed: '{resolvedNestedLex}', '{resolvedNestedNgram}'");
            if (VietnameseNgram.LoadOptional(resolvedNestedNgram, VietnameseLexicon.LoadOptional(resolvedNestedLex)) == null)
                throw new InvalidOperationException("Nested data/ lexicon/ngram failed to load.");
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    private static void CheckOovViaNgramSynthetic()
    {
        // Unit-test IsPureTier1AOnsetSwap helper directly.
        foreach (var pair in new[] { ("dau", "rau"), ("xai", "sai"), ("xau", "sau"), ("no", "lo"), ("trung", "chung") })
            if (!RealWordContext.IsPureTier1AOnsetSwap(pair.Item1, pair.Item2))
                throw new InvalidOperationException($"Expected pure Tier-1A onset swap: {pair.Item1} -> {pair.Item2}");
        foreach (var pair in new[] { ("net", "nét"), ("bot", "bọt"), ("net", "nec"), ("xai", "xài"), ("dau", "đau"), ("ram", "ram") })
            if (RealWordContext.IsPureTier1AOnsetSwap(pair.Item1, pair.Item2))
                throw new InvalidOperationException($"Unexpected Tier-1A onset swap match: {pair.Item1} -> {pair.Item2}");

        string lexPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".q12.lex.bin");
        string ngramPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".q12.ng.bin");
        try
        {
            var compounds = new[]
            {
                "sớm mai", "thủ tục", "phục vụ", "nguồn vốn", "rau củ", "sai lầm", "hôm sau", "xảy ra"
            };
            var extraWords = new[]
            {
                "em", "dậy", "để", "đi", "học", "làm", "hành", "chính", "khách", "hàng",
                "dài", "hạn", "mua", "thêm", "tươi", "những", "đã", "qua", "nhóm", "sẽ", "họp",
                "đường", "rất", "nhanh", "chạy", "này", "lỗi", "lớn", "gói", "của", "từ", "cũ",
                "sớm", "tục", "vụ", "vốn", "rau", "sai", "sau", "nét", "bọt", "xẩy",
                "một", "hai", "ba", "bốn", "năm", "sáu", "bảy", "tám", "chín", "mười",
                "trời", "đất", "nước", "gió", "mây", "cây", "hoa", "lá", "nhà", "cửa",
                "sách", "vở", "bút", "bàn", "ghế", "đèn", "điện", "máy", "tính", "mạng",
                "công", "việc", "kế", "hoạch", "báo", "cáo", "tài", "liệu", "dữ", "án",
                "người", "dân", "thành", "phố", "tỉnh", "huyện", "xã", "phường", "quận", "làng",
                "ngày", "tháng", "tuần", "giờ", "phút", "giây", "buổi", "sáng", "trưa", "chiều",
                "tối", "đêm", "mùa", "xuân", "hạ", "thu", "đông", "nắng", "mưa", "lạnh",
                "nóng", "ấm", "mát", "đẹp", "xấu", "tốt", "cao", "thấp", "rộng", "hẹp",
                "trước", "trong", "ngoài", "trên", "dưới", "giữa", "bên", "cạnh", "gần", "xa",
                "nghi", "ngờ", "ghen", "ghét", "vì", "chớ", "ki", "thi", "mới", "sat"
            };
            WriteTestIndex(lexPath, compounds, extraWords);
            var lexicon = VietnameseLexicon.Load(lexPath);

            // Build a synthetic corpus with large unigram mass so high-PMI thresholds (>= 5.0) are realistic.
            var corpus = new List<string>();
            for (int i = 0; i < 65; ++i)
            {
                corpus.Add("em dậy sớm để đi học");
                corpus.Add("làm thủ tục hành chính");
                corpus.Add("phục vụ khách hàng tốt");
                corpus.Add("nguồn vốn dài hạn tốt");
                corpus.Add("mua thêm rau củ tươi");
                corpus.Add("những sai lầm đã qua");
                corpus.Add("hôm sau nhóm sẽ họp");
                corpus.Add("từ cũ vẫn xảy ra");
                corpus.Add("vì nghi ngờ");
                corpus.Add("chớ ghen ghét");
                corpus.Add("mới ki thi");
                corpus.Add("những hôm sau nhóm sẽ họp");
                corpus.Add("hôm sat nhóm");
            }
            // Add heavy diverse filler to bring corpus size > 300k tokens so PMI(rau, củ) > 5.0.
            string[] filler =
            {
                "một hai ba bốn năm sáu bảy tám chín mười trời đất nước gió mây cây hoa lá nhà cửa",
                "sách vở bút bàn ghế đèn điện máy tính mạng công việc kế hoạch báo cáo tài liệu dữ án",
                "người dân thành phố tỉnh huyện xã phường quận làng ngày tháng tuần giờ phút giây buổi sáng trưa chiều",
                "tối đêm mùa xuân hạ thu đông nắng mưa lạnh nóng ấm mát đẹp xấu tốt cao thấp rộng hẹp",
                "trước trong ngoài trên dưới giữa bên cạnh gần xa đường rất nhanh chạy này lỗi lớn gói của cũ"
            };
            for (int i = 0; i < 400; ++i)
                foreach (string line in filler)
                    corpus.Add(line);
            // Inject many UNK tokens to verify Q1 does NOT subtract origScore(UNK) (which would suppress Q1).
            for (int i = 0; i < 500; ++i)
                corpus.Add("zzz1 zzz2 zzz3 zzz4 zzz5 zzz6 zzz7 zzz8");

            WriteTestNgram(ngramPath, lexPath, lexicon, corpus);
            var ngram = VietnameseNgram.Load(ngramPath, lexicon);
            var rules = VietnameseRules.Local.Value;
            var oov = new OovCompound(lexicon);
            var ctxOn = new RealWordContext(lexicon, ngram, includeContext: true);
            var ctxOff = new RealWordContext(lexicon, ngram, includeContext: false);

            // Q1 works as FindingChannel.Spelling under BOTH includeContext = true and includeContext = false.
            foreach (var c in new[] { ctxOn, ctxOff })
            {
                AssertMatches(c, "em dậy xớm để đi học.", ("xớm", "sớm", FindingChannel.Spelling));
                AssertMatches(c, "làm thủ tực hành chính.", ("tực", "tục", FindingChannel.Spelling));
                AssertMatches(c, "phục vự khách hàng.", ("vự", "vụ", FindingChannel.Spelling));
                AssertMatches(c, "nguồn vớn dài hạn.", ("vớn", "vốn", FindingChannel.Spelling));
                // OOV slang & parallel variants stay silent.
                AssertMatches(c, "từ cũ vẫn xẩy ra.");
                AssertMatches(c, "quán rất xịn xò và đông.");
            }

            // Q2 emits FindingChannel.Context ONLY when includeContext = true, and stays silent when false.
            AssertMatches(ctxOn, "mua thêm dau củ tươi.", ("dau", "rau", FindingChannel.Context));
            AssertMatches(ctxOn, "những xai lầm đã qua.", ("xai", "sai", FindingChannel.Context));
            AssertMatches(ctxOn, "hôm xau nhóm sẽ họp.", ("xau", "sau", FindingChannel.Context));
            AssertMatches(ctxOff, "mua thêm dau củ tươi.");
            AssertMatches(ctxOff, "những xai lầm đã qua.");
            AssertMatches(ctxOff, "hôm xau nhóm sẽ họp.");

            AssertMatches(ctxOn, "vì ngi ngờ.", ("ngi", "nghi", FindingChannel.Context));
            AssertMatches(ctxOn, "chớ gen ghét.", ("gen", "ghen", FindingChannel.Context));
            AssertMatches(ctxOn, "mới ci thi.", ("ci", "ki", FindingChannel.Context));
            AssertMatches(ctxOn, "hôm sauu nhóm sẽ họp.", ("sauu", "sau", FindingChannel.Context));
            AssertMatches(ctxOff, "vì ngi ngờ. hôm sauu nhóm sẽ họp.");
            AssertMatches(ctxOn, "database ngi ngờ. hôm sauu. hôm sauu software. hôm satt nhóm.");

            // Bilingual / English / tech terms stay 0 FP even with includeContext = true.
            AssertMatches(ctxOn, "đường net rất nhanh; chạy bot này; lỗi bug rất lớn; gói vip của; file doc của.");

            void AssertMatches(RealWordContext detector, string text, params (string Word, string Suggestion, FindingChannel Channel)[] expected)
            {
                var matches = RealWordContext.FindAll(rules, oov, detector, text).ToArray();
                var actual = matches.Select(m => (text.Substring(m.Start, m.End - m.Start), m.Suggestion, m.Channel));
                if (!actual.SequenceEqual(expected) || matches.Zip(matches.Skip(1), (a, b) => a.End > b.Start).Any(x => x))
                    throw new InvalidOperationException($"Unexpected Q1/Q2 synthetic findings for '{text}': {string.Join(", ", actual)}");
            }
        }
        finally
        {
            if (File.Exists(lexPath)) File.Delete(lexPath);
            if (File.Exists(ngramPath)) File.Delete(ngramPath);
        }
    }

    private static void CheckTierAContext()
    {
        string directory = Directory.CreateTempSubdirectory("vietspell-tiera-").FullName;
        try
        {
            string lexPath = Path.Combine(directory, "lexicon.bin");
            string modelPath = Path.Combine(directory, "ngram.bin");
            string[] pairs = { "cố gắng", "xao xuyến", "chính thức", "giảng dạy", "hiện hữu", "kịp thời", "líu lo" };
            string[] clauses =
            {
                "họ cố gắng", "họ cổ xưa", "họ xưa", "đồ cổ xưa", "qua phút sao lại", "xao xuyến tới",
                "ban chính thực ra", "chính thức", "cây thực ra", "em giản đồ", "em giảng dạy",
                "chị giản dạy", "đã hiện hữu rồi", "nay hiện nhiều", "cây hữu hạn", "họ kịp thời tới",
                "chim líu lo", "mấy phút trước", "vì sao vậy", "một hai ba bốn năm sáu bảy tám chín mười cây nhà nước trời đất"
            };
            int[] frequencies = { 60, 10, 300, 1800, 10, 10, 30, 900, 4000, 3, 51, 3, 155, 750, 2800, 100, 100, 800, 800, 2500 };
            WriteTestIndex(lexPath, pairs, clauses.SelectMany(c => c.Split(' '))
                .Concat(new[] { "hửu", "thôi", "lí" }).ToArray());
            var lexicon = VietnameseLexicon.Load(lexPath);
            WriteTestNgram(modelPath, lexPath, lexicon, clauses.SelectMany((c, i) => Enumerable.Repeat(c, frequencies[i])));
            var ngram = VietnameseNgram.Load(modelPath, lexicon);

            CheckFinding("họ cổ gắng", "cổ", "cố");          // 1a
            CheckFinding("phút sao xuyến tới", "sao", "xao"); // 1b
            CheckFinding("chính thực", "thực", "thức");      // 1c
            CheckFinding("em giản dạy", "giản", "giảng");   // 1d
            CheckFinding("chị giản dạy");                   // centered original veto
            CheckFinding("đã hiện hửu rồi", "hửu", "hữu");  // 1e
            CheckFinding("họ kịp thôi tới", "thôi", "thời"); // 1i
            CheckFinding("cây hữu hạn");
            CheckFinding("chim líu lo");

            void CheckFinding(string text, string original = null, string suggestion = null)
            {
                var matches = new RealWordContext(lexicon, ngram).Find(text, Array.Empty<TypoMatch>()).ToArray();
                if (original == null ? matches.Length != 0 :
                    matches.Length != 1 || text.Substring(matches[0].Start, matches[0].End - matches[0].Start) != original ||
                    matches[0].Suggestion != suggestion || matches[0].Channel != FindingChannel.Context)
                    throw new InvalidOperationException($"Tier A synthetic findings for '{text}': " +
                        string.Join(", ", matches.Select(m => m.Context)));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static readonly string[] EnglishTelexNegatives =
        ("been room roof beer beef loops roots low cow own tax max bar gif def add odd book good code mode user tool " +
         "root loop pool cool zoom free tree green screen speed sleep keep week meet sheet asset access budget review " +
         "report finance target market system server client docker python github maj raj json java jira jwt ajax object " +
         "project subject inject reject aardvark aardwolf bazaar").Split(' ');

    private static void CheckCompactUpgrades()
    {
        var bad = "ngưòi đưọc trưòng nưóc phưong ngưòiu đuợc truờng nguời nuớc phuơng thuờng nguơu " +
            "cônh bôch khônh mưnh tưch cânh bănh nưác đưạc tiáng miạn cỷ cỹ ngỹ gỷ";
        var typos = bad.Split(' ');
        Check(string.Join(", ", typos), typos.Select(t => (t, (string)null)).ToArray());
        Check("huơ, quơ, thuở, giảm, giảng, giáp, giàn, giác, bẹch, kẹch, cạnh, kênh, kính, huých.");

        var telex = new[]
        {
            ("ddang", "đang"), ("ddax", "đã"), ("ddi", "đi"), ("ddeef", "đề"), ("ddeens", "đến"),
            ("dduwowcj", "được"), ("nguwowif", "người"), ("nhuwngx", "những"), ("truwowngf", "trường"),
            ("thuwcj", "thực"), ("nuowcs", "nước"), ("phuowng", "phương"), ("duwx", "dữ"),
            ("ngaan", "ngân"), ("nhaan", "nhân"), ("taapj", "tập"), ("nhaats", "nhất"),
            ("caaps", "cấp"), ("caafn", "cần"), ("vaanf", "vần"),
            ("vieetj", "việt"), ("hieenj", "hiện"), ("mootj", "một"), ("howpj", "hợp"), ("vieecj", "việc"),
            ("lieeuj", "liệu"), ("nghieepj", "nghiệp"), ("hojc", "học"),
            ("khoong", "không"), ("tieengs", "tiếng"), ("bieets", "biết"), ("kieemr", "kiểm"), ("vieen", "viên"),
            ("quyeets", "quyết"), ("quyeenf", "quyền"), ("nguyeen", "nguyên"), ("toongr", "tổng"),
            ("coong", "công"), ("nhieefu", "nhiều"), ("queenh", "quênh"), ("oong", "ông"),
            ("eech", "êch"), ("ooch", "ôch"), ("chiee", "chiê")
        };
        // These decodes fail Vietnamese closed/open syllable structure even if listed in the lexicon.
        const int invalidTail = 3;
        const string duplicateWords = "của và các những đang sẽ cũng vẫn nhưng hoặc tuy nếu thì vì bởi rằng mỗi để";
        string[] compounds = { "tiền của", "nội các", "đảm đang", "sạch sẽ", "nghi hoặc", "triệt để" };
        var repairs = new[]
        {
            ("chậmm", "chậm"), ("khhó", "khó"), ("phưương", "phương"),
            ("triểnn", "triển"), ("iêu", "yêu"), ("Iêu", "Yêu"), ("ngề", "nghề"), ("gế", "ghế"),
            ("đưọc", "được"), ("truờng", "trường"), ("ngưòi", "người"), ("nưóc", "nước"), ("phưong", "phương"),
            ("cé", "ké"), ("ghá", "gá"), ("nghá", "ngá"), ("ngầâm", (string)null)
        };
        string directory = Directory.CreateTempSubdirectory("vietspell-compact-").FullName;
        try
        {
            string lexPath = Path.Combine(directory, "lexicon.bin");
            string modelPath = Path.Combine(directory, "ngram.bin");
            WriteTestIndex(lexPath, compounds.Concat(telex.Select(t => "từ " + t.Item2))
                    .Concat(new[] { "từ ngoại", "học quả" }).ToArray(),
                duplicateWords.Split(' ').Concat(repairs.Select(r => r.Item2?.ToLowerInvariant()).Where(w => w != null))
                    .Concat(new[] { "ngọai", "dạy", "tốt", "nhanh", "khi" }).ToArray());
            var lexicon = VietnameseLexicon.Load(lexPath);
            WriteTestNgram(modelPath, lexPath, lexicon, Enumerable.Repeat("dạy học", 5)
                .Concat(Enumerable.Repeat("tốt học", 4)));
            var ngram = VietnameseNgram.Load(modelPath, lexicon);
            var context = new RealWordContext(lexicon, ngram, includeContext: false);
            var lexicalOnly = new RealWordContext(lexicon, null);
            var rules = VietnameseRules.Local.Value;

            foreach (var item in telex.Take(telex.Length - invalidTail))
            {
                AssertFinding(context, "từ " + item.Item1, item.Item1, item.Item2);
                AssertFinding(lexicalOnly, "từ " + item.Item1, item.Item1, item.Item2);
            }
            foreach (var item in telex.Skip(telex.Length - invalidTail))
                AssertFinding(context, "từ " + item.Item1);
            foreach (string english in EnglishTelexNegatives)
                AssertFinding(context, "từ " + english + " khi");
            AssertFinding(context, "dạy hojc", "hojc", "học");   // corpus count == 5
            AssertFinding(context, "tốt hojc");                 // corpus count == 4
            AssertFinding(context, "hojc khi");                 // no diacritic in the clause
            AssertFinding(new RealWordContext(lexicon, ngram), "hojc quả", "hojc", "học");
            AssertFinding(context, "từ hojc report");
            AssertFinding(context, "từ Hojc");
            AssertFinding(context, "từ hojc-thử");
            AssertFinding(context, "từ hojc khi", occupied: new[] { new TypoMatch(3, 7, "học") });
            AssertFinding(context, "từ ngoaji");               // two lexicon IDs; one attested pair cannot break the tie
            context.ObserveNames("tên Hojc");
            AssertFinding(context, "từ hojc");

            foreach (string word in duplicateWords.Split(' '))
                AssertFinding(lexicalOnly, $"{word} {word}", word, null, $"Lặp từ: {word} {word} → {word}", start: word.Length + 1);
            foreach (string compound in compounds)
                AssertFinding(context, compound + compound.Substring(compound.IndexOf(' ')));
            foreach (string text in new[] { "nhanh nhanh", "Và và", "và Và", "và, và", "và 😊 và", "và ‘và’", "và\tvà" })
                AssertFinding(context, text);
            AssertFinding(context, "và và", occupied: new[] { new TypoMatch(0, 2, "và") });
            AssertFinding(context, "và và", occupied: new[] { new TypoMatch(3, 5, "và") });
            foreach (var repair in repairs)
            {
                var match = RealWordContext.FindAll(rules, new OovCompound(lexicon), null, repair.Item1).Single();
                if (match.Suggestion != repair.Item2 || match.End - match.Start != repair.Item1.Length)
                    throw new InvalidOperationException($"Structural repair mismatch: '{repair.Item1}' → '{match.Suggestion}'.");
                Check(repair.Item1, (repair.Item1, null));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }

        void AssertFinding(RealWordContext context, string text, string original = null, string suggestion = null,
            string explanation = null, int? start = null, TypoMatch[] occupied = null)
        {
            var matches = context.Find(text, occupied ?? Array.Empty<TypoMatch>()).ToArray();
            if (original == null ? matches.Length != 0 :
                matches.Length != 1 || text.Substring(matches[0].Start, matches[0].End - matches[0].Start) != original ||
                matches[0].Suggestion != suggestion || matches[0].Channel != FindingChannel.Spelling ||
                explanation != null && matches[0].Context != explanation ||
                start.HasValue && matches[0].Start != start.Value)
                throw new InvalidOperationException($"Compact findings for '{text}': [{string.Join(", ", matches.Select(m => m.Context))}]");
        }
    }

    private static void CheckRealCorpusQ1Q2()
    {
        // Auto-discover data/lexicon-vi.bin and data/ngram-vi.bin relative to repo root if present.
        string dir = Directory.GetCurrentDirectory();
        string lexPath = null, ngramPath = null;
        for (int depth = 0; depth < 6 && dir != null; ++depth)
        {
            string l = Path.Combine(dir, "data", "lexicon-vi.bin");
            string n = Path.Combine(dir, "data", "ngram-vi.bin");
            if (File.Exists(l) && File.Exists(n))
            {
                lexPath = l;
                ngramPath = n;
                break;
            }
            dir = Path.GetDirectoryName(dir);
        }
        if (lexPath == null)
            return;

        var lexicon = VietnameseLexicon.Load(lexPath);
        var ngram = VietnameseNgram.Load(ngramPath, lexicon);
        var rules = VietnameseRules.Local.Value;

        void AssertFull(bool includeCtx, string text, params (string Word, string Suggestion, FindingChannel Channel)[] expected)
        {
            var oov = new OovCompound(lexicon);
            var ctx = new RealWordContext(lexicon, ngram, includeCtx);
            oov.ObserveNames(text);
            ctx.ObserveNames(text);
            var matches = RealWordContext.FindAll(rules, oov, ctx, text).ToArray();
            var actual = matches.Select(m => (text.Substring(m.Start, m.End - m.Start), m.Suggestion, m.Channel));
            if (!actual.SequenceEqual(expected) || matches.Zip(matches.Skip(1), (a, b) => a.End > b.Start).Any(x => x))
                throw new InvalidOperationException($"Real-corpus mismatch (includeContext={includeCtx}) for '{text}': got [{string.Join(", ", actual)}]");
        }

        foreach (string english in EnglishTelexNegatives)
            AssertFull(false, $"từ {english} này.");
        foreach (string text in new[] { "tiền của của gia đình", "nội các các nước", "đảm đang đang làm",
            "sạch sẽ sẽ đẹp", "nghi hoặc hoặc từ chối", "triệt để để giải quyết", "nhanh nhanh" })
            AssertFull(false, text);
        AssertFull(false, "đi hojc", ("hojc", "học", FindingChannel.Spelling));
        foreach (int id in Enumerable.Range(VietnameseLexicon.FirstId, lexicon.WordCount))
        {
            string word = lexicon.Word(id);
            if (!VietnameseSyllable.IsSuspect(word, false, checkNewPhonotactics: false))
                AssertFull(false, word);
        }

        // 1. Q1 positives: Spelling channel under BOTH includeContext = true and false.
        var q1Positives = new[]
        {
            ("Sáng nay em dậy xớm để đi học.", "xớm", "sớm"),
            ("Cần hoàn thiện thủ tực hành chính trong tuần này.", "tực", "tục"),
            ("Nhân viên luôn tận tình phục vự khách hàng.", "vự", "vụ"),
            ("Doanh nghiệp cần huy động nguồn vớn dài hạn.", "vớn", "vốn"),
            ("Tác giả đã hoàn thiện bãn thảo chương cuối trước thời hạn nộp bài.", "bãn", "bản"),
            ("Ban tỗ chức dự kiến mời ba diễn giả quốc tế tham gia hội nghị.", "tỗ", "tổ")
        };
        foreach (var item in q1Positives)
        {
            AssertFull(true, item.Item1, (item.Item2, item.Item3, FindingChannel.Spelling));
            AssertFull(false, item.Item1, (item.Item2, item.Item3, FindingChannel.Spelling));
        }

        // 2. Q1 negatives: OOV slang/regional/loanwords, parallel variants, mid-sentence proper names -> 0 FP.
        foreach (string neg in new[]
        {
            "Quán cà phê mới mở rất xịn xò và đông khách.",
            "Chiếc mũi khoắm đặc trưng của nhân vật trong truyện.",
            "Trẻ em cần được tiêm vắc xin đầy đủ theo lịch.",
            "Đứa bé hay nhỏng nhẻo mỗi khi bố mẹ đi làm về.",
            "Ông ấy cứ càu nhàu lèm bèm suốt cả buổi sáng.",
            "Trời trở lạnh khiến cụ già ho khục khặc suốt đêm.",
            "Cách ăn mặc xềnh xoàng nhưng rất thoải mái.",
            "Một số tài liệu cũ vẫn dùng từ xẩy ra hoặc gởi đi.",
            "Anh gặp bạn Xớm ở cổng trường hôm qua."
        })
            AssertFull(true, neg);
        // Verify Q1 itself produces 0 FP on "tềnh toàng" (Phase 1 OovCompound handles Wiktionary DL=1 "tuềnh toàng").
        var q1OnlyCtx = new RealWordContext(lexicon, ngram, includeContext: true);
        if (q1OnlyCtx.Find("Tính tình tềnh toàng nhưng luôn giúp đỡ mọi người.", Array.Empty<TypoMatch>()).Any())
            throw new InvalidOperationException("Q1 unexpectedly flagged 'tềnh toàng'.");

        // 3. Q2 positives: Context channel when includeContext = true, suppressed when false.
        var q2Positives = new[]
        {
            ("Mẹ đi chợ mua thêm dau củ tươi về nấu canh.", "dau", "rau"),
            ("Bữa trưa nay có món dau muống xào tỏi rất ngon.", "dau", "rau"),
            ("Chúng ta cần rút kinh nghiệm từ những xai lầm đã qua.", "xai", "sai"),
            ("Hồ sơ đã được kiểm tra kỹ để tránh xai sót đáng tiếc.", "xai", "sai"),
            ("Hôm xau nhóm sẽ họp lại để thống nhất kế hoạch.", "xau", "sau")
        };
        foreach (var item in q2Positives)
        {
            AssertFull(true, item.Item1, (item.Item2, item.Item3, FindingChannel.Context));
            AssertFull(false, item.Item1);
        }

        // 4. Q2 negatives: bilingual/English/tech/finance terms -> 0 FP.
        foreach (string neg in new[]
        {
            "Chất lượng đường net rất nhanh và ổn định.",
            "Hệ thống đang chạy bot này để tự động phản hồi.",
            "Phiên bản cũ có lỗi bug rất lớn cần vá ngay.",
            "Bạn gửi lại file doc của dự án cho tôi nhé.",
            "Khách hàng đăng ký gói vip của dịch vụ mới.",
            "Sáng nào em cũng đón xe bus đến trường đúng giờ.",
            "Giá khí gas rất nhạy cảm với biến động thị trường.",
            "Thanh bộ nhớ RAM giữ dữ liệu tạm thời khi chạy.",
            "Báo cáo cho thấy tỷ lệ ROA tăng đều qua từng quý.",
            "Thiết bị có chất lượng ROM tốt và độ bền cao.",
            "Doanh nghiệp thực hiện chuyển giao công nghệ ERP toàn diện."
        })
            AssertFull(true, neg);

        // 5. Q3 preserved: high-frequency valid homophones stay unflagged.
        foreach (string q3 in new[]
        {
            "Buổi chiều em chở về nhà sau giờ tan học.",
            "Em chở về nhà một thùng sách cũ từ thư viện.",
            "Hoàng hôn buông xuống, mặt trời bắt đầu nặn sau dãy núi.",
            "Em thường giúp mẹ sách đồ mỗi khi đi chợ về.",
            "Tiếng chim hót líu do trên cành cây cao."
        })
            AssertFull(true, q3);

        // 6. User's 10-error prose paragraph: exact 6/10, 0 FP.
        const string para10 =
            "Hôm nay trời rất đẹp, buổi sáng em dậy xớm ra vườn ngắm cây cối sanh tươi " +
            "và nghe tiếng chim hót líu do trên cành. " +
            "Em giúp mẹ sách đồ đi chợ mua ít dau củ về nấu ăn rồi xắp xếp lại gian bếp gọn gàng. " +
            "Chiều đến, khi mặt trời bắt đầu nặn, em chở về nhà với niềm vui vẽ và thấy ngày hôm nay thật nhiều ý nghỉa.";
        AssertFull(true, para10,
            ("xớm", "sớm", FindingChannel.Spelling),
            ("sanh", "xanh", FindingChannel.Context),
            ("dau", "rau", FindingChannel.Context),
            ("xắp", "sắp", FindingChannel.Spelling),
            ("vẽ", "vẻ", FindingChannel.Context),
            ("nghỉa", "nghĩa", FindingChannel.Spelling));

        // 7. School-prose sample: exact 5/5, 0 FP.
        const string sampleSchoolParagraph =
            "Buổi sáng, ánh nắng mặt trời chiếu xuống sân trường, tạo nên một khung cảnh thật dực rỡ. " +
            "Những hàng cây xanh mướt đung đưa trong gió, tiếng chim hót líu no khiến không gian trở nên sinh động. " +
            "Các bạn học sinh vui vẻ trò truyện trước khi vào lớp. Ai cũng háo hức đón chào một ngày học tập mới với nhiều điều bổ ích. " +
            "Em luôn trân chọng những khoảnh khắc bình dị và mong muốn lưu giữ những kỷ niệm đẹp đẽ dưới mái trường thân iêu.";
        AssertFull(true, sampleSchoolParagraph,
            ("dực", "rực", FindingChannel.Context),
            ("no", "lo", FindingChannel.Context),
            ("truyện", "chuyện", FindingChannel.Context),
            ("chọng", "trọng", FindingChannel.Spelling),
            ("iêu", "yêu", FindingChannel.Spelling));
    }

    private static void WriteTestIndex(string path, string[] compounds, string[] extraWords = null)
    {
        var rows = compounds.Select(text => text.Split(' ')).ToArray();
        var wordList = rows.SelectMany(x => x).Select(VietnameseCanonical.Key);
        if (extraWords != null)
            wordList = wordList.Concat(extraWords.Select(VietnameseCanonical.Key));
        var words = wordList.Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write(0x584C5356);
        writer.Write(1);
        writer.Write(words.Length);
        writer.Write(words.Sum(s => s.Length));
        writer.Write(rows.Count(x => x.Length == 2));
        writer.Write(rows.Count(x => x.Length == 3));
        writer.Write(0);
        int cursor = 0;
        foreach (string word in words) writer.Write(cursor += word.Length);
        foreach (string word in words)
            foreach (char letter in word) writer.Write((ushort)letter);
        for (int size = 2; size <= 3; ++size)
            for (int rotation = 0; rotation < size; ++rotation)
                foreach (ulong packed in rows.Where(x => x.Length == size).Select(x =>
                    Enumerable.Range(0, size).Aggregate(0UL, (key, i) => key << 16 |
                        (uint)(Array.IndexOf(words, VietnameseCanonical.Key(x[(i + rotation) % size])) + VietnameseLexicon.FirstId))).OrderBy(x => x))
                    if (size == 2) writer.Write((uint)packed);
                    else writer.Write(packed);
    }

    private static void WriteTestNgram(string ngramPath, string lexPath, VietnameseLexicon lexicon, IEnumerable<string> clauses)
    {
        byte[] lexRaw = File.ReadAllBytes(lexPath);
        uint words = BitConverter.ToUInt32(lexRaw, 8);
        uint units = BitConverter.ToUInt32(lexRaw, 12);
        int vocabBytesLen = 4 * ((int)words + 1) + 2 * (int)units;
        byte[] vocabHash;
        using (var sha = SHA256.Create())
        {
            sha.TransformBlock(lexRaw, 8, 8, null, 0);
            sha.TransformFinalBlock(lexRaw, 24, vocabBytesLen);
            vocabHash = sha.Hash;
        }

        int vocabSize = VietnameseLexicon.FirstId + (int)words;
        var uni = new int[vocabSize];
        var bi = new Dictionary<uint, int>();
        var tri = new Dictionary<ulong, int>();

        foreach (string clause in clauses)
        {
            var seq = new List<int> { VietnameseLexicon.Bos };
            foreach (string rawTok in clause.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                int id = lexicon.Lookup(VietnameseCanonical.Key(rawTok));
                seq.Add(id >= VietnameseLexicon.FirstId ? id : VietnameseLexicon.Unknown);
            }
            seq.Add(VietnameseLexicon.Eos);
            foreach (int id in seq) uni[id]++;
            for (int i = 0; i + 1 < seq.Count; ++i)
            {
                int a = seq[i], b = seq[i + 1];
                if (a != 0 && b != 0 && (a >= VietnameseLexicon.FirstId || b >= VietnameseLexicon.FirstId))
                {
                    uint k = ((uint)a << 16) | (uint)b;
                    bi[k] = bi.TryGetValue(k, out int c) ? c + 1 : 1;
                }
            }
            for (int i = 0; i + 2 < seq.Count; ++i)
            {
                int a = seq[i], b = seq[i + 1], c = seq[i + 2];
                if (a != 0 && b != 0 && c != 0 &&
                    (a >= VietnameseLexicon.FirstId || b >= VietnameseLexicon.FirstId || c >= VietnameseLexicon.FirstId))
                {
                    ulong k = ((ulong)a << 32) | ((ulong)b << 16) | (uint)c;
                    tri[k] = tri.TryGetValue(k, out int cnt) ? cnt + 1 : 1;
                }
            }
        }

        var sortedBi = bi.OrderBy(kv => kv.Key).ToList();
        var sortedTri = tri.Where(kv => bi.ContainsKey((uint)(kv.Key >> 16))).OrderBy(kv => kv.Key).ToList();

        using var file = File.Create(ngramPath);
        using (var hw = new BinaryWriter(file, Encoding.UTF8, leaveOpen: true))
        {
            hw.Write(0x474E5356u); // VSNG
            hw.Write(1u);
            hw.Write(words);
            hw.Write(vocabHash);
            hw.Write((uint)sortedBi.Count);
            hw.Write((uint)sortedTri.Count);
            hw.Write(400u);
        }

        using var deflate = new DeflateStream(file, CompressionLevel.Optimal, leaveOpen: true);
        using var bw = new BinaryWriter(deflate, Encoding.UTF8, leaveOpen: true);
        double totalUni = uni.Sum() + (double)vocabSize;
        for (int i = 0; i < vocabSize; ++i)
        {
            bw.Write((uint)uni[i]);
            bw.Write((float)Math.Log((uni[i] + 1.0) / totalUni));
        }

        ulong prevBi = 0;
        foreach (var kv in sortedBi)
        {
            WriteUleb128(bw, kv.Key - prevBi);
            prevBi = kv.Key;
            int w1 = (int)(kv.Key >> 16);
            double prob = Math.Max(kv.Value - 0.75, 0.1) / Math.Max(uni[w1], kv.Value);
            ushort q = (ushort)Math.Clamp((int)Math.Round((-Math.Log(prob) / 16.0) * 65535.0), 0, 65535);
            bw.Write((ushort)Math.Min(kv.Value, 65535));
            bw.Write(q);
        }

        ulong prevTri = 0;
        foreach (var kv in sortedTri)
        {
            WriteUleb128(bw, kv.Key - prevTri);
            prevTri = kv.Key;
            uint prefix = (uint)(kv.Key >> 16);
            double prob = Math.Max(kv.Value - 0.75, 0.1) / Math.Max(bi[prefix], kv.Value);
            byte q = (byte)Math.Clamp((int)Math.Round((-Math.Log(prob) / 16.0) * 255.0), 0, 255);
            bw.Write(q);
            bw.Write((byte)Math.Min(kv.Value, 255));
        }
    }

    private static void WriteUleb128(BinaryWriter writer, ulong value)
    {
        do
        {
            byte b = (byte)(value & 0x7FUL);
            value >>= 7;
            if (value != 0) b |= 0x80;
            writer.Write(b);
        } while (value != 0);
    }

    private static void ScanCorpus(string lexiconPath, string sourcePath, string targetPath)
    {
        string[][] documents = JsonSerializer.Deserialize<string[][]>(File.ReadAllText(sourcePath));
        var timer = Stopwatch.StartNew();
        VietnameseLexicon lexicon = VietnameseLexicon.Load(lexiconPath);
        double loadMs = timer.Elapsed.TotalMilliseconds;
        var rules = VietnameseRules.Local.Value;
        // Warm the engine before measuring the small corpus. Record one result set, not 20 copies.
        Scan();
        timer.Restart();
        object result = null;
        const int repeats = 20;
        for (int i = 0; i < repeats; ++i) result = Scan();
        double scanMs = timer.Elapsed.TotalMilliseconds / repeats;
        File.WriteAllText(targetPath, JsonSerializer.Serialize(new { loadMs, scanMs, payloadBytes = lexicon.PayloadBytes, result }));

        object Scan() => documents.Select(document =>
        {
            var oov = new OovCompound(lexicon);
            foreach (string text in document) oov.ObserveNames(text);
            return document.Select(text => OovCompound.FindAll(rules, oov, text)
                .Select(m => new { m.Start, m.End, m.Suggestion, Oov = m.Context != null }).ToArray()).ToArray();
        }).ToArray();
    }

    private static void ScanCorpusPhase2(string lexiconPath, string ngramPath, string sourcePath, string targetPath)
    {
        string[][] documents = JsonSerializer.Deserialize<string[][]>(File.ReadAllText(sourcePath));
        var timer = Stopwatch.StartNew();
        VietnameseLexicon lexicon = VietnameseLexicon.Load(lexiconPath);
        double lexLoadMs = timer.Elapsed.TotalMilliseconds;
        timer.Restart();
        VietnameseNgram ngram = VietnameseNgram.Load(ngramPath, lexicon);
        double ngramLoadMs = timer.Elapsed.TotalMilliseconds;
        var rules = VietnameseRules.Local.Value;
        Scan();
        timer.Restart();
        object result = null;
        const int repeats = 20;
        for (int i = 0; i < repeats; ++i) result = Scan();
        double scanMs = timer.Elapsed.TotalMilliseconds / repeats;
        File.WriteAllText(targetPath, JsonSerializer.Serialize(new
        {
            lexLoadMs,
            ngramLoadMs,
            scanMs,
            lexiconPayloadBytes = lexicon.PayloadBytes,
            ngramPayloadBytes = ngram.PayloadBytes,
            bigrams = ngram.BigramCount,
            trigrams = ngram.TrigramCount,
            result
        }));

        object Scan() => documents.Select(document =>
        {
            var oov = new OovCompound(lexicon);
            var ctx = new RealWordContext(lexicon, ngram);
            foreach (string text in document)
            {
                oov.ObserveNames(text);
                ctx.ObserveNames(text);
            }
            return document.Select(text => RealWordContext.FindAll(rules, oov, ctx, text)
                .Select(m => new
                {
                    m.Start,
                    m.End,
                    m.Suggestion,
                    m.Context,
                    Channel = m.Channel.ToString()
                }).ToArray()).ToArray();
        }).ToArray();
    }
}
