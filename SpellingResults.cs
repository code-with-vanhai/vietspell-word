using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Word = Microsoft.Office.Interop.Word;

namespace VietSpell.Probe
{
    internal sealed class SpellingResults
    {
        private readonly string body;
        private readonly int bodyStart;
        private readonly int bodyEnd;
        private readonly Exclusions exclusions;
        private readonly int fieldCount;
        private readonly int controlCount;

        private SpellingResults(string body, int start, int end, List<Issue> issues, int excluded, int unmapped,
            bool usesLexicon, bool usesNgram, Exclusions exclusions, int fieldCount, int controlCount, string rulesWarning)
        {
            this.body = body;
            bodyStart = start;
            bodyEnd = end;
            this.exclusions = exclusions;
            this.fieldCount = fieldCount;
            this.controlCount = controlCount;
            Issues = issues;
            ExcludedParagraphs = excluded;
            UnmappedFindings = unmapped;
            UsesLexicon = usesLexicon;
            UsesNgram = usesNgram;
            RulesWarning = rulesWarning;
        }

        internal IReadOnlyList<Issue> Issues { get; }
        internal int ExcludedParagraphs { get; }
        internal int UnmappedFindings { get; }
        internal bool UsesLexicon { get; }
        internal bool UsesNgram { get; }
        internal string RulesWarning { get; }

        internal static string ProtectedViewRejection(Word.Application application, Word.Window expected)
        {
            try
            {
                return application.ProtectedViewWindows.Count != 0 && application.ActiveProtectedViewWindow != null
                    ? Reject("ProtectedView", "Không kiểm tra tài liệu đang ở Chế độ xem được bảo vệ (Protected View).")
                    : null;
            }
            catch (Exception error) when (error is COMException || error is InvalidComObjectException)
            {
                try
                {
                    // ActiveDocument cannot access the document in an active Protected View window.
                    // Recover only if Word independently confirms the expected normal window and document.
                    if (expected != null && application.Windows.Count != 0 &&
                        ComIdentity.Same(expected, application.ActiveWindow) &&
                        ComIdentity.Same(application.ActiveDocument, expected.Document))
                    {
                        Trace.WriteLine($"VietSpell: confirmed active document; HRESULT=0x{error.HResult:X8}");
                        return null;
                    }
                }
                catch (Exception confirmationError) when (confirmationError is COMException ||
                                                          confirmationError is InvalidComObjectException)
                {
                    Trace.WriteLine($"VietSpell: active document not confirmed; HRESULT=0x{confirmationError.HResult:X8}");
                }

                return Reject($"ProtectedView; HRESULT=0x{error.HResult:X8}",
                    "Không xác minh được Chế độ xem được bảo vệ. VietSpell không đọc nội dung. Bấm Kiểm tra hoặc Quét lại để thử lại.");
            }
        }

        internal static bool CanRead(Word.Document document, out string rejection)
        {
            rejection = ReadRejection(document);
            return rejection == null;
        }

        private static string ReadRejection(Word.Document document)
        {
            string property = nameof(Word.Document.ProtectionType);
            try
            {
                var protection = document.ProtectionType;
                if (protection != Word.WdProtectionType.wdNoProtection)
                    return Reject($"ProtectionType={(int)protection}", "Không kiểm tra tài liệu đang bật hạn chế chỉnh sửa.");

                property = nameof(Word.Document.Final);
                if (document.Final)
                    return Reject("Final=true", "Không kiểm tra tài liệu được đánh dấu là bản cuối (Mark as Final).");

                property = "Permission.Enabled";
                if (document.Permission.Enabled)
                    return Reject("Permission.Enabled=true", "Không kiểm tra tài liệu đang bật quản lý quyền truy cập (IRM).");

                property = nameof(Word.Document.Path);
                bool unsaved = string.IsNullOrEmpty(document.Path);
                property = nameof(Word.Document.Name);
                string name = document.Name ?? string.Empty;
                bool docxName = name.EndsWith(".docx", StringComparison.OrdinalIgnoreCase);
                if (!docxName && !(unsaved && name.Length != 0 && name.IndexOf('.') < 0))
                    return Reject($"NameNotDocx; Unsaved={unsaved}", "Chỉ hỗ trợ DOCX hoặc tài liệu Word mới chưa có phần mở rộng.");

                // A .docx name alone, including a ShellNew placeholder, cannot override Word's format.
                property = nameof(Word.Document.SaveFormat);
                var format = (Word.WdSaveFormat)document.SaveFormat;
                if (format != Word.WdSaveFormat.wdFormatXMLDocument &&
                    format != Word.WdSaveFormat.wdFormatDocumentDefault &&
                    format != Word.WdSaveFormat.wdFormatStrictOpenXMLDocument)
                    return Reject($"SaveFormat={(int)format}; Unsaved={unsaved}; DocxName={docxName}",
                        docxName
                            ? "Word không xác nhận đây là DOCX không macro. Nếu là tệp mới tạo, hãy chọn Lưu dưới dạng (.docx), rồi bấm Kiểm tra lại."
                            : "Word không xác nhận đây là DOCX không macro. VietSpell không kiểm tra định dạng này.");

                property = nameof(Word.Document.HasVBProject);
                if (unsaved && document.HasVBProject)
                    return Reject("HasVBProject=true; Unsaved=true", "Không kiểm tra tài liệu chưa lưu có dự án VBA.");

                return null;
            }
            catch (Exception error) when (error is COMException || error is InvalidComObjectException)
            {
                return Reject($"{property}; HRESULT=0x{error.HResult:X8}",
                    "Không xác minh được chế độ bảo vệ hoặc định dạng tài liệu trong Word. VietSpell không đọc nội dung.");
            }
        }

        private static string Reject(string diagnostic, string message)
        {
            Trace.WriteLine("VietSpell: scan rejected; " + diagnostic);
            return message;
        }

        internal static SpellingResults Read(Word.Document document, UserRulesStore userRules, bool includeEditorialHints)
        {
            Word.Range main = document.Content;
            int start = main.Start;
            int end = main.End;
            string body = ReadText(main);
            int fieldCount = document.Fields.Count;
            int controlCount = document.ContentControls.Count;
            bool hasFields = fieldCount != 0;
            bool hasRevisions = document.Revisions.Count != 0;
            bool hasHidden = main.Font.Hidden != 0;
            var exclusions = new Exclusions(document);
            VietnameseRules rules = VietnameseRules.Local.Value;
            VietnameseLexicon lexicon = VietnameseLexicon.Local.Value;
            var oov = lexicon == null ? null : new OovCompound(lexicon);
            VietnameseNgram ngram = lexicon != null ? VietnameseNgram.Local.Value : null;
            var context = lexicon == null ? null : new RealWordContext(lexicon, ngram);
            PhraseRules editorial = PhraseRules.Local.Value;
            userRules.Reload();
            PhraseRules personal = userRules.MatchRules;
            string rulesWarning = editorial == null ? "Chưa nạp luật báo chí." : null;
            if (userRules.Error)
                rulesWarning = (rulesWarning == null ? "" : rulesWarning + " ") +
                    "Không đọc được từ hay sai cá nhân; bỏ qua lần này.";
            var paragraphs = oov == null ? null : new List<(int Start, int End, string Text)>();
            var issues = new List<Issue>();
            int excluded = 0;
            int unmapped = 0;
            // Main story Paragraphs includes cells, so a second loop over Tables would duplicate findings.
            foreach (Word.Paragraph item in main.Paragraphs)
            {
                Word.Range paragraph = item.Range;
                int paragraphStart = paragraph.Start;
                int paragraphEnd = paragraph.End;
                if (paragraph.StoryType != Word.WdStoryType.wdMainTextStory || paragraphStart < start ||
                    paragraphEnd > end || exclusions.Overlaps(paragraphStart, paragraphEnd) ||
                    !ClearParagraph(paragraph, hasFields, hasRevisions, hasHidden))
                {
                    ++excluded;
                    continue;
                }

                string text = ReadText(paragraph);
                if (text.IndexOf('\u0013') >= 0 || text.IndexOf('\u0014') >= 0 || text.IndexOf('\u0015') >= 0 ||
                    text.IndexOf('\ufffc') >= 0)
                {
                    ++excluded;
                    continue;
                }
                if (oov == null)
                    FindInParagraph(paragraphStart, paragraphEnd, text);
                else
                {
                    oov.ObserveNames(text);
                    context?.ObserveNames(text);
                    paragraphs.Add((paragraphStart, paragraphEnd, text));
                }
            }
            if (paragraphs != null)
                foreach (var paragraph in paragraphs)
                    FindInParagraph(paragraph.Start, paragraph.End, paragraph.Text);

            void FindInParagraph(int paragraphStart, int paragraphEnd, string text)
            {
                var standard = RealWordContext.FindAll(rules, oov, context, text);
                foreach (TypoMatch match in PhraseRules.Merge(text, standard, personal, editorial, includeEditorialHints))
                {
                    int from = PositionOf(document, paragraphStart, paragraphEnd, text, match.Start);
                    if (from < paragraphStart)
                    {
                        ++unmapped;
                        continue;
                    }
                    int length = match.End - match.Start;
                    string original = text.Substring(match.Start, length);
                    Word.Range target = null;
                    int to = from + length;
                    if (length <= paragraphEnd - from)
                    {
                        Word.Range fast = document.Range(from, to);
                        if (string.Equals(ReadText(fast), original, StringComparison.Ordinal))
                            target = fast;
                    }

                    if (target == null)
                    {
                        to = PositionOf(document, paragraphStart, paragraphEnd, text, match.End);
                        if (to <= from || to > paragraphEnd)
                        {
                            ++unmapped;
                            continue;
                        }
                        target = document.Range(from, to);
                        if (!string.Equals(ReadText(target), original, StringComparison.Ordinal))
                        {
                            ++unmapped;
                            continue;
                        }
                    }
                    var snippet = IssueSnippet.From(text, match.Start, match.End);
                    issues.Add(new Issue(from, to, original, match.Suggestion, match.Context, IsInTable(target),
                        snippet, match.Channel, match.IsHint, match.Note));
                }
            }
            issues.Sort((a, b) => a.Start.CompareTo(b.Start));
            for (int i = 1; i < issues.Count; ++i)
                if (issues[i - 1].End > issues[i].Start)
                    throw new InvalidOperationException("Word trả về kết quả chồng nhau. Không thể định vị an toàn.");
            // Word or another add-in might have edited the story during a COM call.
            if (!BodyUnchanged(document, body, start, end))
                throw new InvalidOperationException("Tài liệu thay đổi khi quét. Bấm Quét lại.");
            return new SpellingResults(body, start, end, issues, excluded, unmapped, lexicon != null, ngram != null,
                exclusions, fieldCount, controlCount, rulesWarning);
        }

        internal bool SameSource(SpellingResults other) =>
            other != null && other.bodyStart == bodyStart && other.bodyEnd == bodyEnd &&
            string.Equals(other.body, body, StringComparison.Ordinal);

        internal Word.Range Resolve(Word.Document document, Issue issue, out string rejection, out bool documentChanged)
        {
            documentChanged = false;
            if (!CanRead(document, out rejection))
                return null;
            documentChanged = !BodyUnchanged(document, body, bodyStart, bodyEnd);
            if (documentChanged)
                return null;
            Word.Range target = document.Range(issue.Start, issue.End);
            if (!Matches(target, issue))
                return null;
            Word.Range paragraph = target.Paragraphs[1].Range;
            if (!ClearParagraph(paragraph))
                return null;
            int currentControls = document.ContentControls.Count;
            bool sameCounts = document.Fields.Count == fieldCount && currentControls == controlCount;
            Exclusions current = sameCounts ? exclusions : new Exclusions(document);
            int start = paragraph.Start;
            int end = paragraph.End;
            if (current.Overlaps(start, end))
                return null;
            // Controls can be inserted or moved without changing the text or total count.
            if (sameCounts && currentControls != 0 && (paragraph.ContentControls.Count != 0 ||
                document.Range(start, start + 1).ParentContentControl != null ||
                document.Range(end - 1, end).ParentContentControl != null))
                return null;
            return target;
        }

        internal static bool Matches(Word.Range range, Issue issue) =>
            range.StoryType == Word.WdStoryType.wdMainTextStory && range.Start == issue.Start && range.End == issue.End &&
            range.Font.Hidden == 0 && IsInTable(range) == issue.InTable &&
            string.Equals(ReadText(range), issue.Text, StringComparison.Ordinal);

        private static bool BodyUnchanged(Word.Document document, string before, int start, int end)
        {
            Word.Range current = document.Content;
            return current.Start == start && current.End == end && string.Equals(before, ReadText(current), StringComparison.Ordinal);
        }

        private static bool ClearParagraph(Word.Range paragraph, bool hasFields = true,
            bool hasRevisions = true, bool hasHidden = true) =>
            (!hasFields || paragraph.Fields.Count == 0) &&
            (!hasRevisions || paragraph.Revisions.Count == 0) &&
            (!hasHidden || paragraph.Font.Hidden == 0);

        private static bool IsInTable(Word.Range range)
        {
            object value = range.Information[Word.WdInformation.wdWithInTable];
            return (bool)value;
        }

        private static string ReadText(Word.Range range)
        {
            Word.TextRetrievalMode mode = range.TextRetrievalMode;
            mode.IncludeHiddenText = true;
            mode.IncludeFieldCodes = false;
            return range.Text ?? string.Empty;
        }

        private static int PositionOf(Word.Document document, int start, int end, string text, int offset)
        {
            if (offset == 0)
                return start;
            // A Word position may not count UTF-16 units, notably around emoji/end-of-cell.
            // Validate the entire prefix so repeated equal words cannot confirm the wrong occurrence.
            if (offset <= end - start && PrefixMatches(ReadText(document.Range(start, start + offset)), text, offset))
                return start + offset;

            int lo = start + 1;
            int hi = end;
            while (lo <= hi)
            {
                int mid = lo + (hi - lo) / 2;
                string prefix = ReadText(document.Range(start, mid));
                if (prefix.Length < offset)
                    lo = mid + 1;
                else if (prefix.Length > offset)
                    hi = mid - 1;
                else
                {
                    if (!PrefixMatches(prefix, text, offset) ||
                        ReadText(document.Range(start, mid - 1)).Length >= offset ||
                        (mid < end && ReadText(document.Range(start, mid + 1)).Length <= offset))
                        return -1;
                    return mid;
                }
            }
            return -1;
        }

        private static bool PrefixMatches(string prefix, string text, int length) =>
            prefix.Length == length && string.CompareOrdinal(prefix, 0, text, 0, length) == 0;

        private sealed class Exclusions
        {
            private readonly List<Span> spans = new List<Span>();

            internal Exclusions(Word.Document document)
            {
                // Document.Fields covers the main text story. An outer span covers nested fields too.
                foreach (Word.Field field in document.Fields)
                {
                    Word.Range code = field.Code;
                    Word.Range result = field.Result;
                    spans.Add(new Span(code.Start - 1, Math.Max(code.End, result.End) + 1));
                }
                foreach (Word.ContentControl control in document.ContentControls)
                {
                    Word.Range range = control.Range;
                    if (range.StoryType == Word.WdStoryType.wdMainTextStory)
                        spans.Add(new Span(range.Start, range.End));
                }
                spans.Sort((a, b) => a.Start.CompareTo(b.Start));
                int kept = 0;
                for (int i = 0; i < spans.Count; ++i)
                {
                    Span span = spans[i];
                    if (kept > 0 && spans[kept - 1].End >= span.Start)
                    {
                        Span prior = spans[kept - 1];
                        spans[kept - 1] = new Span(prior.Start, Math.Max(prior.End, span.End));
                    }
                    else
                        spans[kept++] = span;
                }
                spans.RemoveRange(kept, spans.Count - kept);
            }

            internal bool Overlaps(int start, int end)
            {
                int lo = 0;
                int hi = spans.Count;
                while (lo < hi)
                {
                    int mid = lo + (hi - lo) / 2;
                    if (spans[mid].End <= start)
                        lo = mid + 1;
                    else
                        hi = mid;
                }
                return lo < spans.Count && spans[lo].Start < end;
            }
        }

        private readonly struct Span
        {
            internal Span(int start, int end) { Start = start; End = end; }
            internal int Start { get; }
            internal int End { get; }
        }
    }
}
