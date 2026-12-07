using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using VietSpell.Probe;

internal static class EditorialChecks
{
    private const string Hint = "“Yếu điểm” nghĩa gốc là điểm quan trọng; nếu ý là nhược điểm, cân nhắc dùng “điểm yếu”.";
    private static readonly (string Text, (string Wrong, string Right)[] Gold)[] Prose =
    {
        ("Hội đồng sẽ sát nhập hai phòng vào cuối năm.", Pairs(("sát nhập", "sáp nhập"))),
        ("Đoàn trường thăm quan nhà máy vào sáng thứ Sáu.", Pairs(("thăm quan", "tham quan"))),
        ("Theo bản thảo, đây là yếu điểm cần lưu ý trong kế hoạch.", Pairs(("yếu điểm", null))),
        ("Anh coi việc tốt nghiệp là cứu cánh duy nhất của ba năm học.", Pairs(("cứu cánh", null))),
        ("Họ nổ lực để giảm sai xót trong bản thảo.", Pairs(("nổ lực", "nỗ lực"), ("sai xót", "sai sót"))),
        ("Sát nhập công ty xong, họ bổ xung thêm nhân sự.", Pairs(("Sát nhập", "Sáp nhập"), ("xung", "sung"))),
        ("Vô hình chung, quyết định ấy làm thay đổi nhịp sống của làng.", Pairs(("Vô hình chung", "Vô hình trung"))),
        ("Họ đã gửi bản nháp cho nhóm biên tập.", Pairs(("bản nháp", "bản thảo"))),
        ("Vận động viên chọn điểm suất phát ở cuối con dốc.", Pairs(("suất phát", "xuất phát"))),
        ("Đội trực được hướng dẫn sử trí vụ việc tại chỗ.", Pairs(("sử trí", "xử trí"))),
        ("Bài toán hỏi sắc xuất đồng xu rơi ngửa.", Pairs(("sắc xuất", "xác suất"))),
        ("Xác xuất ở đây phụ thuộc vào loại vật liệu.", Pairs(("Xác xuất", "Xác suất"))),
        ("Trường đặt hai trăm xuất ăn bán trú mỗi ngày.", Pairs(("xuất ăn", "suất ăn"))),
        ("Các điều kiện đã chín mùi để mở tuyến mới.", Pairs(("chín mùi", "chín muồi"))),
        ("Gia đình dần có cuộc sống dư giả hơn trước.", Pairs(("dư giả", "dư dả"))),
        ("Tựu chung, các bên vẫn chọn phương án ban đầu.", Pairs(("Tựu chung", "Tựu trung"))),
        ("Đây là dịp để đội trẻ cọ sát quốc tế.", Pairs(("cọ sát", "cọ xát"))),
        ("Các em có thể hướng tới một tương lai sáng lạng.", Pairs(("sáng lạng", "xán lạn"))),
        ("Đơn vị thừa nhận một sơ xuất trong quy trình tiếp nhận.", Pairs(("sơ xuất", "sơ suất"))),
        ("Thanh tra sẽ sử phạt đơn vị vi phạm quy định.", Pairs(("sử phạt", "xử phạt"))),
        ("Họ cho rằng thời cơ chính mùi để mở tuyến mới.", Pairs(("thời cơ chính mùi", "thời cơ chín muồi"))),
        ("Gia đình nộp đơn bãi lại tại cơ quan có thẩm quyền.", Pairs(("đơn bãi lại", "đơn bãi nại"))),
        ("Cuốn sách được suất bản lần đầu vào năm ngoái.", Pairs(("suất bản", "xuất bản"))),
        ("Doanh nghiệp dự định suất khẩu gạo sang Nhật.", Pairs(("suất khẩu", "xuất khẩu"))),
        ("Hai đội dành giật từng điểm trong trận chung kết.", Pairs(("dành giật", "giành giật"))),
        ("Ban tổ chức cho phép xử dụng thẻ điện tử.", Pairs(("xử dụng", "sử dụng"))),
        ("Người đi đường tỏ ra bàng quang trước lời kêu cứu.", Pairs(("bàng quang", null))),
        ("Tác giả nghe phong phanh tin dự án sẽ dời lịch.", Pairs(("phong phanh", null))),
        ("Vị quan tìm cách khuynh loát triều đình.", Pairs(("khuynh loát", null))),
        ("Bà được mời chắp bút cho bản tuyên bố.", Pairs(("chắp bút", null))),
        ("Bài báo ví tay đua phóng xe bạc mạng trên đường.", Pairs(("bạc mạng", null))),
        ("Cú đánh trí mạng đã làm đối phương gục ngã.", Pairs(("trí mạng", null))),
        ("Anh đến đường đột mà không báo trước.", Pairs(("đường đột", null))),
        ("Cầu thủ tập chung với đội trẻ ba buổi mỗi tuần.", Pairs()),
        ("Đầu bếp thử chín mùi vị trong thực đơn mới.", Pairs()),
        ("Đoàn đến thăm quan chức địa phương vào sáng Chủ nhật.", Pairs()),
        ("Bộ phận giám sát nhập khẩu theo dõi các lô hàng đến cảng.", Pairs()),
        ("Đội trinh sát nhập vai để theo dõi nghi phạm.", Pairs()),
        ("Cảnh sát nhập cư đã công bố số liệu mới.", Pairs()),
        ("Nhóm khảo sát nhập liệu sau khi kết thúc phỏng vấn.", Pairs()),
        ("Nạn nhân vụ truy sát nhập viện trong tình trạng nguy kịch.", Pairs()),
        ("Công suất phát điện giảm khi bảo dưỡng tổ máy.", Pairs()),
        ("Tác giả nghiên cứu lịch sử trí tuệ thời cận đại.", Pairs()),
        ("Nhiều màu sắc xuất hiện khi ánh sáng thay đổi.", Pairs()),
        ("Việc sản xuất ăn khớp với kế hoạch giao hàng.", Pairs()),
        ("Báo cáo cho thấy năng suất bản thân từng công nhân đã tăng.", Pairs()),
        ("Khi tăng lãi suất khẩu vị rủi ro của nhà đầu tư giảm.", Pairs()),
        ("Đó là thành tựu chung của nhóm, còn hồ sơ xuất cảnh vẫn chờ duyệt.", Pairs()),
        ("Họ đánh giá số dư giả định rồi so sánh kết quả chính xác xuất phát từ phép đo.", Pairs()),
        ("Cây cọ sát bờ rào; siêu âm bàng quang là nội dung ở tài liệu khác.", Pairs()),
        ("Ban biên tập rà lại chú thích ảnh và kiểm tra số liệu trước khi xuất bản.", Pairs()),
        ("Người tự sát nhập viện trong đêm.", Pairs()),
        ("Bác sĩ điều trị sỏi bàng quang và khám ung thư bàng quang.", Pairs()),
        ("Bàng quang tăng hoạt có thể khiến người bệnh tiểu gấp.", Pairs()),
        ("Sau phẫu thuật bàng quang, bác sĩ kiểm tra chức năng bàng quang.", Pairs()),
        ("Bàng quang chứa nước tiểu trước khi cơ thể bài tiết.", Pairs()),
        ("Họ thăm quan tòa địa phương vào sáng thứ Ba.", Pairs()),
        ("Họ đến thăm quan toà và hỏi về lịch xét xử.", Pairs()),
        ("Buổi sáng lạng lách trên đường rất nguy hiểm.", Pairs()),
        ("Một phép đo chính xác xuất hiện trong phụ lục.", Pairs()),
        ("Chính mùi hương ấy gợi cho chị nhớ lại tuổi thơ.", Pairs()),
        ("Đoàn đến thăm quan khách dự lễ.", Pairs()),
        ("Khối u đã xâm lấn bàng quang.", Pairs()),
        ("Xe đi sát nhập làn khi đủ khoảng trống.", Pairs()),
        ("Xe cọ sát vào tường khi lùi trong bãi hẹp.", Pairs())
    };

    internal static void Run()
    {
        TestTableAndMatching();
        TestPrecedence();
        TestPresentation();
        using var temp = new Temp();
        TestStore(temp.Path);
        Console.WriteLine("Editorial checks passed: rule data, Unicode/protected spans, v5 precedence, personal store, clipboard and Narrator labels.");
    }

    private static void TestTableAndMatching()
    {
        var table = PhraseRules.Local.Value;
        Check(table != null, "JournalismRules.tsv failed to load.");
        using var stream = typeof(PhraseRules).Assembly.GetManifestResourceStream("VietSpell.JournalismRules.tsv");
        using var reader = new StreamReader(stream);
        var rules = new List<PhraseRule>();
        for (string line; (line = reader.ReadLine()) != null;)
        {
            if (line.Length == 0 || line.StartsWith("#")) continue;
            Check(PhraseRule.TryParse(line, out var rule, journalism: true) && rule.Note?.Length is > 0 and <= 110, "Invalid row: " + line);
            var hit = table.Find("«" + rule.Wrong + "»", FindingChannel.Editorial).Single();
            Check(hit.Start == 1 && hit.End == rule.Wrong.Length + 1 && hit.Suggestion == rule.Suggestion && hit.Note == rule.Note &&
                hit.IsHint == (hit.Suggestion == null), "Unexpected output for table row: " + line);
            rules.Add(rule);
        }
        Check(table.Find("yếu điểm", FindingChannel.Editorial).Single().Note == Hint, "The original meaning of yếu điểm is reversed.");
        foreach (string text in new[] { "SÁT NHẬP", "sát\u00a0nhập", "sát  nhập", "sát nhập".Normalize(NormalizationForm.FormD) })
        {
            var hit = table.Find("😊 " + text, FindingChannel.Editorial).Single();
            Check(hit.Start == 3 && hit.End == 3 + text.Length &&
                string.Equals(hit.Suggestion, "sáp nhập", StringComparison.OrdinalIgnoreCase),
                "Incorrect NFC, casing or UTF-16 offset: " + text);
        }
        foreach (string clean in new[] { "x@sát nhập", "https://example.com/sát-nhập", "sát nhập.file", "2sát nhập", "sát nhậpx",
                      "mã_sát nhập", "sát nhập\U00010400", "sát\tnhập", "sát\nnhập", "sát, nhập", "`sát nhập`",
                      "``sát` nhập rồi yếu điểm", "\u0013sát nhập\u0015", "sát nhập\ufffc",
                      "GIÁM\u00a0sát nhập khẩu", "Họ thăm quan CHỨC địa phương." }
                  .Concat(Prose.Where(p => p.Gold.Length == 0).Select(p => p.Text)))
            Check(!table.Find(clean, FindingChannel.Editorial).Any(), "False positive: " + clean);
        Check(table.Find("`mã` sát nhập công ty", FindingChannel.Editorial).Single().Start == 5, "A code span swallowed following prose.");
        Check(table.Find("Sau khi giám, sát nhập hai phòng.", FindingChannel.Editorial).Single().Suggestion == "sáp nhập" &&
            table.Find("Họ thăm quan, chức năng này được giữ lại.", FindingChannel.Editorial).Single().Suggestion == "tham quan",
            "An exception crossed punctuation.");
        const string guardedRow = "a b\tx y\tghi";
        Check(!PhraseRule.TryParse(guardedRow + "\t!L:từ", out _), "The personal store accepted journalism-only columns.");
        foreach (string bad in new[] { "", "x\ty", "x\ty\t", "x\ty\tghi\nX\tz\ttrùng", "x\ty\t" + new string('x', 111),
                      guardedRow + "\t!X:từ", guardedRow + "\t!L:", guardedRow + "\t!L:cả từ", guardedRow + "\t!R:từ,",
                      guardedRow + "\t!R:từ,TỪ", guardedRow + "\t!L:từ\t!L:khác" })
        {
            try { PhraseRules.Read(new StringReader(bad)); }
            catch (FormatException) { continue; }
            throw new InvalidOperationException("Invalid journalism table loaded: " + bad);
        }
        VerifyIncrementalCoverage(table, rules);
    }

    private static void TestPrecedence()
    {
        const string text = "Bổ xung phụ lục rồi quyết định sát nhập, yếu điểm và bản nháp của nhóm.";
        var standard = RealWordContext.FindAll(VietnameseRules.Local.Value, null, null, text).ToArray();
        Check(standard.Length == 1 && Span(text, standard[0]) == "xung" && standard[0].Suggestion == "sung",
            "Unexpected v5 findings: " + string.Join(", ", standard.Select(m => Span(text, m))));
        var personal = new PhraseRules(new[] { new PhraseRule("bổ xung", "khác"), new PhraseRule("sát nhập", "gộp lại"),
            new PhraseRule("bản nháp", null), new PhraseRule("bản nháp của nhóm", "bản thảo của nhóm") });
        var merged = PhraseRules.Merge(text, standard, personal, PhraseRules.Local.Value).ToArray();
        Check(merged.Select(m => (Span(text, m), m.Suggestion, m.Channel, m.IsHint)).SequenceEqual(new[]
        {
            ("xung", "sung", FindingChannel.Spelling, false), ("sát nhập", "gộp lại", FindingChannel.Personal, false),
            ("yếu điểm", null, FindingChannel.Editorial, true), ("bản nháp của nhóm", "bản thảo của nhóm", FindingChannel.Personal, false)
        }), "Findings ignored priority, longest match, channel, or document order.");
        var conflict = new[] { new TypoMatch(4, 8, "sáp", "Ngữ cảnh", FindingChannel.Context) };
        var extra = PhraseRules.Merge("sát nhập công ty", conflict, personal, PhraseRules.Local.Value).Single();
        Check(extra.Channel == FindingChannel.Context && extra.Context == "Ngữ cảnh", "Editorial or Personal displaced a v5 context hit.");
        var overlap = new PhraseRules(new[] { new PhraseRule("nhập công ty", null) });
        var winning = PhraseRules.Merge("sát nhập công ty", Array.Empty<TypoMatch>(), overlap, PhraseRules.Local.Value).Single();
        Check(winning.IsHint && winning.Channel == FindingChannel.Personal && Span("sát nhập công ty", winning) == "nhập công ty",
            "A partial overlap should favor the personal reminder over the earlier journalism hit.");
    }

    private static void TestPresentation()
    {
        Check(FindingPresentation.BadgeLabel(FindingChannel.Personal, true) == "Cá nhân" &&
            FindingPresentation.Label(FindingChannel.Personal, true) == "Cá nhân · Nhắc nghĩa" &&
            FindingPresentation.BadgeLabel(FindingChannel.Editorial, true) == "Nhắc nghĩa",
            "Badge labels must fit without shortening the detail label.");
        Check(!new Issue(0, 5, "chậmm", null, null, false, IssueSnippet.From("chậmm", 0, 5)).IsHint, "Structural suspicion became a hint.");
        Check(FindingPresentation.CopyLine(1, "sát nhập", "sáp nhập", null, false, null) == "01. sát nhập → sáp nhập" &&
            FindingPresentation.CopyLine(2, "yếu điểm", null, null, true, Hint) == "02. yếu điểm — " + Hint &&
            FindingPresentation.CopyLine(3, "chậmm", null, null, false, null) == "03. chậmm" &&
            FindingPresentation.CopyLine(4, "và", null, "Lặp từ: và và → và", false, null) == "04. Lặp từ: và và → và",
            "Clipboard output did not distinguish hints from v5 results.");
        Check(new[] { FindingPresentation.Narrator(FindingChannel.Spelling, false), FindingPresentation.Narrator(FindingChannel.Context, false),
            FindingPresentation.Narrator(FindingChannel.Editorial, false), FindingPresentation.Narrator(FindingChannel.Editorial, true),
            FindingPresentation.Narrator(FindingChannel.Personal, false), FindingPresentation.Narrator(FindingChannel.Personal, true) }
            .SequenceEqual(new[] { "[Chính tả]", "[Ngữ cảnh]", "[Biên tập]", "[Nhắc nghĩa]", "[Cá nhân]", "[Cá nhân] [Nhắc nghĩa]" }),
            "Spoken channel labels are ambiguous.");
    }

    private static void TestStore(string directory)
    {
        string path = Path.Combine(directory, "user-rules.tsv");
        var store = new UserRulesStore(path);
        store.Reload();
        Check(!store.Error && store.Rules.Count == 0 && !File.Exists(path), "Reading a missing store must not create it or report failure.");
        store.EnsureFile();
        Check(store.Save(-1, new PhraseRule("  " + "bộ  nghành".Normalize(NormalizationForm.FormD), "bộ ngành", "ghi chú gốc")), "First save failed.");
        Check(!File.ReadAllBytes(path).Take(3).SequenceEqual(new byte[] { 0xef, 0xbb, 0xbf }), "Rule file was saved with a BOM.");
        Check(!store.Save(-1, new PhraseRule("BỘ NGHÀNH", "khác")) && !store.Save(-1, new PhraseRule("bộ\tnghành", "bộ ngành")) &&
            !store.Save(-1, new PhraseRule("một hai ba bốn năm", null)) && !store.Save(-1, new PhraseRule(new string('a', 41), null)) &&
            !store.Save(-1, new PhraseRule("bộ ngành", "BỘ NGÀNH")), "An invalid or duplicate phrase was saved.");

        string[] original = { "# đầu", "", "bộ nghành\tbộ ngành\tghi chú gốc", "sai định dạng", "# cuối", "nhắc thôi\t\tghi" };
        File.WriteAllLines(path, original);
        Check(!store.Save(0, null), "A stale editor overwrote an external change.");
        store.Reload();
        Check(store.Rules.Count == 2 && store.InvalidCount == 1 && store.MatchRules.Find("nhắc thôi", FindingChannel.Personal).Single().IsHint,
            "External rows were not reloaded or interpreted correctly.");
        Check(store.Save(0, new PhraseRule("bộ nghành", "ngành nghề")) && store.Save(1, null), "Editing or deleting failed.");
        Check(File.ReadAllLines(path).SequenceEqual(new[] { "# đầu", "", "bộ nghành\tngành nghề\tghi chú gốc", "sai định dạng", "# cuối" }),
            "An edit or deletion discarded a malformed/comment/blank line or note.");

        DateTime stamp = File.GetLastWriteTimeUtc(path);
        File.AppendAllText(path, "mới thêm\t\tghi" + Environment.NewLine);
        File.SetLastWriteTimeUtc(path, stamp);
        store.Reload();
        Check(store.Rules.Count == 2, "A length-only external change went unnoticed.");
        var before = File.ReadAllLines(path);
        var sameLength = (string[])before.Clone();
        sameLength[2] = sameLength[2].Replace("gốc", "mới");
        long length = new FileInfo(path).Length;
        File.WriteAllLines(path, sameLength);
        File.SetLastWriteTimeUtc(path, stamp.AddSeconds(10));
        store.Reload();
        Check(new FileInfo(path).Length == length && store.Rules[0].Note == "ghi chú mới", "A timestamp-only external change went unnoticed.");
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Check(!store.Save(0, null) && store.Rules.Count == 2, "A locked write did not roll back.");
            var locked = new UserRulesStore(path);
            locked.Reload();
            Check(locked.Error && locked.MatchRules == null, "A locked read did not report failure.");
        }
        Check(File.ReadAllLines(path).SequenceEqual(sameLength), "A failed write changed the file.");
        File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
        try { Check(!store.Save(0, null) && store.Rules.Count == 2, "A read-only file was overwritten."); }
        finally { File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly); }
        Check(store.Save(0, null), "The editor did not recover after unlocking the file.");

        File.WriteAllLines(path, Enumerable.Range(0, 500).Select(i => "mục " + (char)('a' + i / 26) + (char)('a' + i % 26) + "\t\t"));
        store.Reload();
        Check(store.Rules.Count == 500 && !store.Save(-1, new PhraseRule("quá giới hạn", null)) && store.Save(0, null) &&
            store.Save(-1, new PhraseRule("trong giới hạn", null)) && store.Rules.Count == 500, "The 500-rule limit was not enforced or released on delete.");
        File.WriteAllBytes(path, new byte[] { 0xff, 0xfe, 0x81 });
        store.Reload();
        Check(store.Error && store.MatchRules == null && !store.Save(-1, new PhraseRule("hợp lệ", null)), "Invalid UTF-8 allowed stale rules or writes.");
    }

    // Pass existing JSON corpora explicitly; normal checks never depend on a sibling workspace.
    internal static void Benchmark(string[] args)
    {
        var lexicon = VietnameseLexicon.Load(Path.GetFullPath("data/lexicon-vi.bin"));
        var ngram = VietnameseNgram.Load(Path.GetFullPath("data/ngram-vi.bin"), lexicon);
        var editorial = PhraseRules.Local.Value;
        var personal = new PhraseRules(new[] { new PhraseRule("bản nháp", "bản thảo") });
        foreach (string path in args.Skip(1))
        {
            using var file = JsonDocument.Parse(File.ReadAllText(path));
            var cases = file.RootElement.GetProperty("cases").EnumerateArray().ToArray();
            bool hasCleanGroup = cases.Any(c => c.GetProperty("group").GetString() == "clean_control");
            var clean = cases.Where(c => !hasCleanGroup || c.GetProperty("group").GetString() == "clean_control")
                .Select(c => (c.GetProperty("text").GetString(), Pairs())).ToArray();
            Evaluate(Path.GetFileName(path), clean);
        }
        Evaluate("Mẫu báo chí/văn xuôi tự soạn (không phải tập mù)", Prose);

        void Evaluate(string corpus, (string Text, (string Wrong, string Right)[] Gold)[] cases)
        {
            int words = 0, standardHits = 0, editorialHits = 0, standardFp = 0, editorialFp = 0, standardTp = 0, editorialTp = 0;
            int expected = 0, hints = 0, personalHits = 0, addedCorrections = 0, cleanWords = 0, cleanStandardFp = 0, cleanEditorialFp = 0;
            foreach (var (text, gold) in cases)
            {
                var oov = new OovCompound(lexicon);
                var context = new RealWordContext(lexicon, ngram);
                var paragraphs = text.Split('\n');
                foreach (string p in paragraphs) { oov.ObserveNames(p); context.ObserveNames(p); }
                var baseline = new List<TypoMatch>();
                var upgraded = new List<TypoMatch>();
                int offset = 0;
                int wordCount = VietnameseRules.Word.Matches(text).Count;
                words += wordCount;
                foreach (string p in paragraphs)
                {
                    var v5 = RealWordContext.FindAll(VietnameseRules.Local.Value, oov, context, p).ToArray();
                    var v6 = PhraseRules.Merge(p, v5, personal, editorial).ToArray();
                    Check(v6.Where(m => m.Channel == FindingChannel.Spelling || m.Channel == FindingChannel.Context).SequenceEqual(v5),
                        "A baseline result changed in " + corpus);
                    baseline.AddRange(v5.Select(Shift));
                    upgraded.AddRange(v6.Select(Shift));
                    hints += v6.Count(m => m.IsHint);
                    personalHits += v6.Count(m => m.Channel == FindingChannel.Personal);
                    addedCorrections += v6.Count(m => m.Channel == FindingChannel.Editorial && !m.IsHint);
                    offset += p.Length + 1;
                }
                int b = Score(text, gold, baseline), e = Score(text, gold, upgraded);
                standardHits += baseline.Count; editorialHits += upgraded.Count; expected += gold.Length;
                standardTp += b; editorialTp += e; standardFp += baseline.Count - b; editorialFp += upgraded.Count - e;
                if (gold.Length == 0) { cleanWords += wordCount; cleanStandardFp += baseline.Count; cleanEditorialFp += upgraded.Count; }

                TypoMatch Shift(TypoMatch m) => offset == 0 ? m :
                    new TypoMatch(offset + m.Start, offset + m.End, m.Suggestion, m.Context, m.Channel, m.IsHint, m.Note);
            }
            Console.WriteLine($"{corpus}: {cases.Length} cases, {words} words | gold {expected}; v5 {standardTp} TP, {standardFp} FP ({standardHits} hits); " +
                $"v6 {editorialTp} TP, {editorialFp} FP ({editorialHits} hits); added {addedCorrections} editorial corrections, {hints} hints, {personalHits} personal; " +
                $"clean {cleanWords} words, {1000d * cleanStandardFp / Math.Max(1, cleanWords):F3} → {1000d * cleanEditorialFp / Math.Max(1, cleanWords):F3} FP/1k.");
        }
    }

    // A v5 one-token fix and a v6 phrase fix earn the same credit if they produce identical text.
    private static int Score(string text, (string Wrong, string Right)[] labels, List<TypoMatch> hits)
    {
        int correct = 0;
        foreach (var (wrong, replacement) in labels)
        {
            int start = text.IndexOf(wrong, StringComparison.Ordinal), end = start + wrong.Length;
            Check(start >= 0, "Gold phrase missing: " + wrong);
            foreach (TypoMatch hit in hits)
            {
                if (hit.End <= start || hit.Start >= end) continue;
                if (replacement == null ? hit.IsHint && hit.Start == start && hit.End == end : Equivalent(hit))
                {
                    ++correct;
                    break;
                }
            }

            bool Equivalent(TypoMatch hit)
            {
                if (hit.Suggestion == null) return false;
                int left = Math.Min(start, hit.Start), right = Math.Max(end, hit.End);
                return text[left..start] + replacement + text[end..right] ==
                    text[left..hit.Start] + hit.Suggestion + text[hit.End..right];
            }
        }
        return correct;
    }

    private static void VerifyIncrementalCoverage(PhraseRules table, List<PhraseRule> rules)
    {
        const string lexPath = "data/lexicon-vi.bin", ngramPath = "data/ngram-vi.bin";
        if (!File.Exists(lexPath) || !File.Exists(ngramPath))
        {
            Console.WriteLine("Skipped real-model rule gain check: build lexicon-vi.bin and ngram-vi.bin first.");
            return;
        }

        var lexicon = VietnameseLexicon.Load(lexPath);
        var ngram = VietnameseNgram.Load(ngramPath, lexicon);
        var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (text, gold) in Prose)
        {
            var oov = new OovCompound(lexicon);
            var context = new RealWordContext(lexicon, ngram);
            oov.ObserveNames(text);
            context.ObserveNames(text);
            var standard = RealWordContext.FindAll(VietnameseRules.Local.Value, oov, context, text).ToArray();
            var combined = PhraseRules.Merge(text, standard, null, table).ToArray();
            Check(combined.Where(m => m.Channel != FindingChannel.Editorial).SequenceEqual(standard), "Editorial changed v5: " + text);
            foreach (TypoMatch match in combined.Where(m => m.Channel == FindingChannel.Editorial))
            {
                string wrong = Span(text, match);
                Check(gold.Contains((wrong, match.Suggestion)), "Unexpected editorial finding '" + wrong + "' in " + text);
                covered.Add(wrong);
            }
        }
        string[] uncovered = rules.Select(rule => rule.Wrong).Where(wrong => !covered.Contains(wrong)).ToArray();
        Check(uncovered.Length == 0, "Rules with no incremental hit on the labeled prose: " + string.Join(", ", uncovered));
        Console.WriteLine($"Incremental coverage verified: {rules.Count} journalism rules on labeled prose with the release v5 models.");
    }

    private static (string Wrong, string Right)[] Pairs(params (string Wrong, string Right)[] pairs) => pairs;
    private static string Span(string text, TypoMatch match) => text.Substring(match.Start, match.End - match.Start);
    private static void Check(bool condition, string failure) { if (!condition) throw new InvalidOperationException(failure); }

    private sealed class Temp : IDisposable
    {
        internal string Path { get; } = Directory.CreateTempSubdirectory("vietspell-editorial-").FullName;
        public void Dispose() => Directory.Delete(Path, true);
    }
}
