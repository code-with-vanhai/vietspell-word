using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Word = Microsoft.Office.Interop.Word;

namespace VietSpell.Probe
{
    // Draw outside the document model. The pulse is optional, never activates, and is not an editing mark.
    internal sealed class WarningPulse : Form
    {
        private const int DurationMs = 8000;
        private readonly Timer timer = new Timer { Interval = 100 };
        private readonly Stopwatch age = new Stopwatch();
        private Word.Window window;
        private Word.Range range;
        private Rectangle original;
        private Func<bool> stillSelected;
        private Action<string> reportUnavailable;
        private IntPtr owner;

        internal WarningPulse()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.Magenta;
            TransparencyKey = Color.Magenta;
            timer.Tick += OnTick;
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                // WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TRANSPARENT
                parameters.ExStyle |= 0x08000000 | 0x00080000 | 0x00000020;
                return parameters;
            }
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0084) // WM_NCHITTEST
            {
                message.Result = new IntPtr(-1); // HTTRANSPARENT
                return;
            }
            base.WndProc(ref message);
        }

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern uint GetDpiForWindow(IntPtr window);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr GetWindowDpiAwarenessContext(IntPtr window);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AreDpiAwarenessContextsEqual(IntPtr left, IntPtr right);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            internal int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr window, out NativeRect bounds);

        private static bool HasMatchingScale(IntPtr word, IntPtr marker, uint dpi) =>
            dpi != 0 && GetDpiForWindow(word) == dpi && GetDpiForWindow(marker) == dpi &&
            AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(word), GetWindowDpiAwarenessContext(marker));

        private static bool CanProbeEdges(Word.Range target, string text)
        {
            // The one-code-unit edge probes cannot safely measure half of a grapheme.
            if (target.End - target.Start != text.Length)
                return false;
            foreach (char c in text)
            {
                UnicodeCategory category = char.GetUnicodeCategory(c);
                if (category == UnicodeCategory.NonSpacingMark || category == UnicodeCategory.SpacingCombiningMark ||
                    category == UnicodeCategory.EnclosingMark || category == UnicodeCategory.Surrogate ||
                    category == UnicodeCategory.Format)
                    return false;
            }
            return true;
        }

        private static Rectangle GetBounds(Word.Window window, Word.Range range)
        {
            window.GetPoint(out int x, out int y, out int width, out int height, range);
            return new Rectangle(x, y, width, height);
        }

        private static bool HitsTarget(Word.Window source, Rectangle glyph, int start, int end)
        {
            if (glyph.Width <= 0 || glyph.Height <= 0)
                return false;
            object hit = source.RangeFromPoint(glyph.Left + glyph.Width / 2, glyph.Top + glyph.Height / 2);
            return hit is Word.Range actual && actual.StoryType == Word.WdStoryType.wdMainTextStory &&
                actual.Start >= start && actual.End <= end;
        }

        private string PlaceMarker(IntPtr word, Word.Window source, Word.Range target, Rectangle measured)
        {
            IntPtr context = GetWindowDpiAwarenessContext(word);
            if (context == IntPtr.Zero)
                return "Windows không xác định được ngữ cảnh DPI của Word [DPI-WORD].";

            // An HWND keeps the creating thread's DPI context; reusing a mismatched HWND cannot fix it.
            if (IsHandleCreated && !AreDpiAwarenessContextsEqual(context, GetWindowDpiAwarenessContext(Handle)))
                DestroyHandle();

            IntPtr previous = SetThreadDpiAwarenessContext(context);
            if (previous == IntPtr.Zero)
                return "Windows từ chối ngữ cảnh DPI của Word [DPI-THREAD].";
            try
            {
                // Word does not promise how GetPoint is virtualized. Do not guess a conversion
                // if the range measures differently from the geometry validated by RangeFromPoint.
                if (GetBounds(source, target) != measured)
                    return "Tọa độ Word thay đổi giữa hai ngữ cảnh DPI [DPI-COORD].";

                Rectangle frame = Rectangle.Inflate(measured, 7, 7);
                if (!Screen.FromRectangle(measured).WorkingArea.Contains(frame))
                    return "Viền sẽ vượt vùng hiển thị của màn hình [SCREEN-EDGE].";
                Bounds = frame;
                IntPtr marker = Handle;
                uint wordDpi = GetDpiForWindow(word);
                string failure = CheckMarkerScale(context, wordDpi, marker);
                if (failure != null)
                    return failure;

                Show(new WindowOwner(word));
                if (!Visible || !IsHandleCreated)
                    return "Windows không hiển thị được viền [MARKER-HIDDEN].";
                marker = Handle;
                failure = CheckMarkerScale(context, GetDpiForWindow(word), marker);
                if (failure != null)
                    return failure;
                if (Bounds != frame || !GetWindowRect(marker, out NativeRect placed) ||
                    Rectangle.FromLTRB(placed.Left, placed.Top, placed.Right, placed.Bottom) != frame)
                    return "Windows không đặt viền đúng tọa độ đã đo [MARKER-RECT].";
                return null;
            }
            finally
            {
                if (SetThreadDpiAwarenessContext(previous) == IntPtr.Zero)
                    throw new InvalidOperationException("Could not restore the original thread DPI context.");
            }
        }

        private static string CheckMarkerScale(IntPtr wordContext, uint wordDpi, IntPtr marker)
        {
            if (!AreDpiAwarenessContextsEqual(wordContext, GetWindowDpiAwarenessContext(marker)))
                return "Ngữ cảnh DPI của cửa sổ viền khác Word [DPI-CONTEXT].";
            uint markerDpi = GetDpiForWindow(marker);
            if (wordDpi == 0 || markerDpi == 0 || wordDpi != markerDpi)
                return $"DPI hiệu dụng khác hoặc không đọc được: Word {wordDpi}, viền {markerDpi} [DPI-VALUE].";
            return null;
        }

        // Null means the marker was shown; other results explain why selection alone was used.
        internal string ShowForSelection(Word.Window source, Word.Range target, string text,
            Func<bool> selectionCheck, Action<string> report)
        {
            Dismiss();
            bool shown = false;
            try
            {
                var handle = new IntPtr(source.Hwnd);
                if (handle != GetForegroundWindow() || !selectionCheck())
                    return "Cửa sổ hoặc vùng chọn đã đổi.";
                if (!CanProbeEdges(target, text))
                    return "Cụm ký tự này chưa thể đo viền an toàn.";

                Rectangle bounds = GetBounds(source, target);
                Word.Range edge = target.Duplicate;
                int start = target.Start;
                int end = target.End;
                edge.SetRange(start, start + 1);
                Rectangle first = GetBounds(source, edge);
                edge.SetRange(end - 1, end);
                Rectangle last = GetBounds(source, edge);
                if (bounds.Width <= 0 || bounds.Height <= 0 || first.Top != last.Top)
                    return "Vùng không nằm trọn trên một dòng hiển thị.";
                if (!HitsTarget(source, first, start, end) || !HitsTarget(source, last, start, end))
                    return "Word không xác nhận tọa độ thuộc vùng chọn.";
                if (handle != GetForegroundWindow() || !selectionCheck())
                    return "Cửa sổ hoặc vùng chọn đã đổi.";

                window = source;
                range = target;
                owner = handle;
                original = bounds;
                stillSelected = selectionCheck;
                reportUnavailable = report;
                string failure = PlaceMarker(handle, source, target, bounds);
                if (failure != null)
                    return failure;
                if (!ReferenceEquals(range, target) || handle != GetForegroundWindow() ||
                    !selectionCheck() || GetBounds(source, target) != bounds)
                    return "Cửa sổ, vùng chọn hoặc trang đã dịch chuyển.";
                age.Restart();
                timer.Start();
                shown = true;
                return null;
            }
            catch (EntryPointNotFoundException)
            {
                return "Windows không có chức năng kiểm tra tỷ lệ hiển thị.";
            }
            catch (Exception error) when (error is COMException || error is InvalidComObjectException ||
                                          error is InvalidOperationException)
            {
                Trace.WriteLine($"VietSpell: cannot show page marker; HRESULT=0x{error.HResult:X8}");
                return "Word hoặc Windows không cung cấp được vị trí viền.";
            }
            finally
            {
                if (!shown)
                    Dismiss();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var frame = new Rectangle(4, 4, ClientSize.Width - 9, ClientSize.Height - 9);
            using (var edge = new Pen(Color.Black, 6))
                e.Graphics.DrawRectangle(edge, frame);
            using (var center = new Pen(Color.Orange, 4))
                e.Graphics.DrawRectangle(center, frame);
        }

        private void OnTick(object sender, EventArgs e)
        {
            Word.Range target = range;
            if (target == null || age.ElapsedMilliseconds >= DurationMs || owner != GetForegroundWindow())
            {
                Dismiss();
                return;
            }

            Word.Window source = window;
            Action<string> report = reportUnavailable;
            try
            {
                if (!stillSelected())
                {
                    if (ReferenceEquals(range, target))
                        Dismiss();
                    return;
                }
                if (Visible && Bounds == Rectangle.Inflate(original, 7, 7) &&
                    HasMatchingScale(owner, Handle, GetDpiForWindow(owner)) &&
                    GetBounds(source, target) == original)
                    return;
            }
            catch (Exception error) when (error is COMException || error is InvalidComObjectException)
            {
                Trace.WriteLine($"VietSpell: cannot verify page marker; HRESULT=0x{error.HResult:X8}");
            }
            if (!ReferenceEquals(range, target))
                return;
            Dismiss();
            report("Viền đã ẩn vì không còn xác nhận được vị trí hiển thị.");
        }

        internal void Dismiss()
        {
            timer.Stop();
            age.Stop();
            if (Visible)
                Hide();
            window = null;
            range = null;
            stillSelected = null;
            reportUnavailable = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Dismiss();
                timer.Dispose();
            }
            base.Dispose(disposing);
        }

        private sealed class WindowOwner : IWin32Window
        {
            internal WindowOwner(IntPtr handle) => Handle = handle;
            public IntPtr Handle { get; }
        }
    }
}
