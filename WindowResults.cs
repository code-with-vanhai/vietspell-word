using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Office.Tools;
using Office = Microsoft.Office.Core;
using Word = Microsoft.Office.Interop.Word;

namespace VietSpell.Probe
{
    internal sealed class WindowResults : UserControl
    {
        private readonly Word.Application application;
        private readonly int handle;
        private readonly Word.Document document;
        private readonly HashSet<int> skipped = new HashSet<int>();
        private readonly Font paneFont;
        private readonly Font smallFont;
        private readonly Font boldFont;
        private readonly Font headingFont;
        private readonly Label summary = PaneLabel();
        private readonly Label summaryBreakdown = PaneLabel();
        private readonly StitchBanner scanScope = new StitchBanner(false);
        private readonly Label status = PaneLabel();
        private readonly StitchBanner staleBanner = new StitchBanner(true, "Tài liệu đã đổi sau lần quét. Kết quả có thể lệch.");
        private readonly Label suggestion = PaneLabel();
        private readonly Label location = PaneLabel();
        private readonly Label detailContext = PaneLabel();
        private readonly Label detailHelp = PaneLabel("Bấm vào văn bản trong Word để tự sửa.");
        private readonly Label dataDiagnostics = PaneLabel();
        private readonly Label markerStatus = PaneLabel();
        private readonly StitchCardPanel detail = new StitchCardPanel();
        private readonly TableLayoutPanel detailHeading = Stack(2, 44, 56);
        private readonly TableLayoutPanel detailInner = Stack(3);
        private readonly TableLayoutPanel options = Stack(6);
        private DateTime scannedAt;
        private bool needsRescan;
        private readonly ListBox list = new ListBox
        {
            Dock = DockStyle.Fill, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed,
            BorderStyle = BorderStyle.None, TabIndex = 3,
            AccessibleName = "Lỗi nghi chính tả theo thứ tự tài liệu",
            AccessibleDescription = "Dùng mũi tên chọn dòng, nhấn Enter để đến lỗi trong Word."
        };
        private readonly StitchButton headerSettings = new StitchButton(StitchButtonKind.IconGear)
        {
            AccessibleName = "Tùy chọn",
            AccessibleDescription = "Mở hoặc đóng mục tùy chọn",
            TabIndex = 5
        };
        private readonly StitchButton previous = new StitchButton(StitchButtonKind.Secondary, StitchButtonGlyph.LeftArrow) { Text = "&Trước", TabIndex = 0 };
        private readonly StitchButton next = new StitchButton(StitchButtonKind.Secondary, StitchButtonGlyph.RightArrow) { Text = "Tiế&p", TabIndex = 1 };
        private readonly StitchButton skip = new StitchButton(StitchButtonKind.Ghost) { Text = "Ẩn &mục này", TabIndex = 2 };
        private readonly StitchButton skipWord = new StitchButton(StitchButtonKind.Ghost) { Text = "Ẩn &cả từ", TabIndex = 3 };
        private readonly StitchButton readAgain = new StitchButton(StitchButtonKind.Primary) { Text = "&Quét lại", Dock = DockStyle.Fill, TabIndex = 0 };
        private readonly StitchButton optionsToggle = new StitchButton(StitchButtonKind.Ghost)
        {
            Text = "Tù&y chọn ▸", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, TabIndex = 0
        };
        private readonly CheckBox includeEditorialHints = new CheckBox
        {
            Text = "Nhắc &nghĩa từ dễ dùng nhầm", AutoSize = true, Checked = true, TabIndex = 0
        };
        private readonly CheckBox useColor = new CheckBox
        {
            Text = "Dấ&u viền cam trên trang", AutoSize = true, TabIndex = 1
        };
        private readonly StitchButton manageWords = new StitchButton(StitchButtonKind.Ghost)
        {
            Text = "Quản lý từ &hay sai…", AutoSize = true, Anchor = AnchorStyles.Left, TabIndex = 2,
            AccessibleName = "Quản lý từ hay sai cá nhân",
            AccessibleDescription = "Mở hộp thoại thêm, sửa hoặc xóa từ hay sai cá nhân."
        };
        private readonly StitchButton copyFindings = new StitchButton(StitchButtonKind.Ghost)
        {
            Text = "Sao chép danh sách lỗi", AutoSize = true, TabIndex = 3
        };
        private readonly UserRulesStore userRules = new UserRulesStore();
        private bool headingStacked;
        private int detailInnerWidth = 1;
        private UserRulesDialog rulesDialog;
        private CustomTaskPane pane;
        private SpellingResults snapshot;
        private SpellingResults skipBasis;
        private WarningPulse pulse;

        internal WindowResults(Word.Application application, Word.Window window, Word.Document document, int handle,
            DocumentIgnoredWords ignoredWords)
        {
            this.application = application;
            this.document = document;
            this.handle = handle;
            Window = window;
            IgnoredWords = ignoredWords;

            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.Font;
            paneFont = new Font("Segoe UI", 9.5f);
            smallFont = new Font("Segoe UI", 8.25f);
            boldFont = new Font(paneFont, FontStyle.Bold);
            headingFont = new Font(paneFont.FontFamily, 12.5f, FontStyle.Bold);
            Font = paneFont;
            BackColor = SystemInformation.HighContrast ? SystemColors.Window : StitchPalette.Surface;
            ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : StitchPalette.Ink;
            BuildLayout();
            list.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
                    Navigate(list.IndexFromPoint(e.Location));
            };
            list.PreviewKeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                    e.IsInputKey = true;
            };
            list.KeyDown += (_, e) =>
            {
                if (e.KeyData == Keys.Enter)
                    Navigate(list.SelectedIndex);
                else if (e.KeyData == Keys.Delete && skip.Enabled)
                    SkipSelected();
                else if (e.KeyData == (Keys.Control | Keys.C) && copyFindings.Enabled)
                    CopyFindings();
                else
                    return;
                e.SuppressKeyPress = true;
            };
            list.SelectedIndexChanged += (_, __) =>
            {
                ClearMarker();
                UpdateActions();
                KeepSelectionVisible();
                if (list.SelectedItem is ResultRow row && !needsRescan)
                    ShowDetail(row.Issue);
            };
            previous.Click += (_, __) => SelectAndNavigate(list.SelectedIndex - 1);
            next.Click += (_, __) => SelectAndNavigate(list.SelectedIndex + 1);
            skip.Click += (_, __) => SkipSelected();
            skipWord.Click += (_, __) =>
            {
                if (snapshot != null && list.SelectedItem is ResultRow row)
                    IgnoredWords.Add(row.Issue.Text);
            };
            readAgain.Click += (_, __) => Scan();
            copyFindings.Click += (_, __) => CopyFindings();
            headerSettings.Click += (_, __) => ToggleOptions();
            optionsToggle.Click += (_, __) => ToggleOptions();
            includeEditorialHints.CheckedChanged += (_, __) => { if (snapshot != null) Scan(); };
            manageWords.Click += (_, __) => ManageWords();
            useColor.CheckedChanged += (_, __) =>
            {
                DismissPulse();
                markerStatus.Text = useColor.Checked ? "Viền sẽ được thử ở lần chọn tiếp theo." : "";
            };
            UpdateActions();
            IgnoredWords.Changed += RemoveIgnoredWords;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != Keys.F5)
                return base.ProcessCmdKey(ref msg, keyData);
            Scan();
            return true;
        }

        private void ToggleOptions()
        {
            bool expanded = !options.Visible;
            options.Visible = expanded;
            optionsToggle.Text = expanded ? "Tù&y chọn ▾" : "Tù&y chọn ▸";
            optionsToggle.AccessibleDescription = expanded ? "Đang mở tùy chọn" : "Đang đóng tùy chọn";
            headerSettings.AccessibleDescription = optionsToggle.AccessibleDescription;
        }

        private void ManageWords()
        {
            bool changed;
            using (var dialog = new UserRulesDialog(userRules, SelectedText()))
            {
                rulesDialog = dialog;
                try { dialog.ShowDialog(this); }
                finally { rulesDialog = null; }
                changed = dialog.Changed;
            }
            // Word may dispose this pane while the dialog is open; nothing is left to refresh then.
            if (!changed || IsDisposed)
                return;
            if (snapshot != null)
            {
                Scan();
                if (snapshot != null)
                    status.Text = Prepend("Đã cập nhật từ hay sai và quét lại.", status.Text);
            }
            else
                status.Text = "Đã lưu danh sách từ hay sai.";
        }

        // Word's selection seeds the dialog's "wrong word" box; only the text crosses over, never a COM object.
        private string SelectedText()
        {
            try { return Window.Selection.Text; }
            catch (Exception error) when (error is COMException || error is InvalidComObjectException)
            {
                Trace.WriteLine($"VietSpell: cannot read the selection for user rules; HRESULT=0x{error.HResult:X8}");
                return null;
            }
        }

        private static string Prepend(string head, string tail) => tail.Length == 0 ? head : head + " " + tail;

        private static Label PaneLabel(string text = "") =>
            new Label { Dock = DockStyle.Top, AutoSize = true, Text = text, UseMnemonic = false, Margin = new Padding(2, 2, 2, 4) };

        private static TableLayoutPanel Stack(int rows, params float[] widths)
        {
            var panel = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
                ColumnCount = Math.Max(1, widths.Length), RowCount = rows, GrowStyle = TableLayoutPanelGrowStyle.FixedSize
            };
            if (widths.Length == 0)
                panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            else
                foreach (float width in widths)
                    panel.ColumnStyles.Add(width == 0 ? new ColumnStyle(SizeType.AutoSize) : new ColumnStyle(SizeType.Percent, width));
            for (int row = 0; row < rows; ++row)
                panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            return panel;
        }

        private int ScalePixels(int pixels) => Math.Max(1, (pixels * DeviceDpi + 48) / 96);

        private void BuildLayout()
        {
            const int listRowIndex = 7;
            bool contrast = SystemInformation.HighContrast;
            var viewport = new Panel { AutoScroll = true, Dock = DockStyle.Fill, BackColor = BackColor };
            var layout = Stack(12);
            layout.Padding = new Padding(12, 10, 12, 8);
            layout.BackColor = BackColor;
            var listRow = layout.RowStyles[listRowIndex];
            listRow.SizeType = SizeType.Absolute;
            list.BackColor = BackColor;
            list.DrawItem += DrawResult;
            var listHost = new StitchRoundedHost(list) { Margin = new Padding(0, 4, 0, 6), TabIndex = 3 };

            // Header row: Blue A-check vector logo + bold VietSpell title + subtle top-right gear button.
            var header = Stack(1, 0, 100, 0);
            header.Margin = new Padding(0, 0, 0, 2);
            var logo = new StitchLogoMark { Anchor = AnchorStyles.Left, Margin = new Padding(0, 2, 6, 0) };
            var title = PaneLabel("VietSpell");
            title.Font = headingFont;
            title.Anchor = AnchorStyles.Left;
            title.Margin = new Padding(0, 1, 0, 0);
            title.ForeColor = contrast ? SystemColors.WindowText : StitchPalette.Ink;
            headerSettings.Anchor = AnchorStyles.Right;
            headerSettings.Margin = new Padding(4, 0, 0, 0);
            header.Controls.Add(logo, 0, 0);
            header.Controls.Add(title, 1, 0);
            header.Controls.Add(headerSettings, 2, 0);

            summary.ForeColor = contrast ? SystemColors.WindowText : StitchPalette.TextSecondary;
            summary.Margin = new Padding(1, 2, 1, 8);
            summaryBreakdown.Font = smallFont;
            summaryBreakdown.ForeColor = contrast ? SystemColors.WindowText : StitchPalette.TextMuted;
            summaryBreakdown.Margin = new Padding(1, 0, 1, 8);
            summaryBreakdown.Visible = false;

            scanScope.Margin = new Padding(0, 0, 0, 8);
            scanScope.Font = paneFont;
            scanScope.Visible = false;

            staleBanner.Margin = new Padding(0, 2, 0, 6);
            staleBanner.Font = boldFont;
            staleBanner.Visible = false;

            readAgain.Font = boldFont;
            readAgain.Margin = new Padding(0, 0, 0, 8);

            var actions = Stack(2, 23, 22, 28, 27);
            actions.Margin = new Padding(0, 0, 0, 6);
            actions.TabIndex = 2;
            previous.AutoSize = next.AutoSize = skip.AutoSize = skipWord.AutoSize = true;
            previous.AutoSizeMode = next.AutoSizeMode = skip.AutoSizeMode = skipWord.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            previous.Dock = next.Dock = skip.Dock = skipWord.Dock = DockStyle.Fill;
            previous.Font = next.Font = boldFont;
            skip.Font = skipWord.Font = paneFont;
            previous.Margin = new Padding(0, 2, 3, 2);
            next.Margin = new Padding(3, 2, 6, 2);
            skip.Margin = new Padding(2, 2, 2, 2);
            skipWord.Margin = new Padding(2, 2, 0, 2);
            actions.Controls.Add(previous, 0, 0);
            actions.Controls.Add(next, 1, 0);
            actions.Controls.Add(skip, 2, 0);
            actions.Controls.Add(skipWord, 3, 0);
            skip.AccessibleDescription = "Chỉ ẩn vị trí đang chọn.";
            skipWord.AccessibleDescription = "Ẩn mọi kết quả trùng chữ trong phiên tài liệu.";
            bool compactActions = false;

            // Detail card with crisp rounded border and clear visual hierarchy.
            detailHeading.BackColor = Color.Transparent;
            detailHeading.Margin = new Padding(0, 0, 0, 2);
            suggestion.Font = boldFont;
            suggestion.ForeColor = contrast ? SystemColors.WindowText : StitchPalette.Ink;
            suggestion.Margin = new Padding(0, 0, 4, 2);
            location.Font = smallFont;
            location.ForeColor = contrast ? SystemColors.WindowText : StitchPalette.TextMuted;
            location.TextAlign = ContentAlignment.TopRight;
            location.Margin = new Padding(4, 2, 0, 2);
            detailHeading.Controls.Add(suggestion, 0, 0);
            detailHeading.Controls.Add(location, 1, 0);

            detailContext.ForeColor = contrast ? SystemColors.WindowText : StitchPalette.TextSecondary;
            detailContext.Margin = new Padding(0, 2, 0, 4);
            detailHelp.Font = smallFont;
            detailHelp.ForeColor = contrast ? SystemColors.WindowText : StitchPalette.TextMuted;
            detailHelp.Margin = new Padding(0, 2, 0, 0);

            detailInner.BackColor = detail.CardFill;
            detailInner.Controls.Add(detailHeading, 0, 0);
            detailInner.Controls.Add(detailContext, 0, 1);
            detailInner.Controls.Add(detailHelp, 0, 2);

            detail.Margin = new Padding(0, 2, 0, 6);
            detail.Padding = new Padding(10, 8, 10, 8);
            detail.Controls.Add(detailInner);
            detail.SystemColorsChanged += (_, __) => detailInner.BackColor = detail.CardFill;
            detail.Visible = false;

            status.Font = smallFont;
            status.ForeColor = contrast ? SystemColors.WindowText : StitchPalette.TextSecondary;
            status.Margin = new Padding(2, 0, 2, 4);

            // Separated footer bar with top hairline.
            var footer = Stack(1, 100, 0);
            footer.TabIndex = 4;
            footer.Margin = new Padding(0, 4, 0, 0);
            footer.Padding = new Padding(2, 8, 2, 2);
            footer.BackColor = BackColor;
            footer.Resize += (_, __) => footer.Invalidate();
            footer.Paint += (_, e) =>
            {
                using (var pen = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : StitchPalette.BorderSubtle))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };
            var listHelp = PaneLabel("↑ ↓ chọn · Enter đến lỗi");
            listHelp.Font = smallFont;
            listHelp.ForeColor = contrast ? SystemColors.WindowText : StitchPalette.TextMuted;
            listHelp.Anchor = AnchorStyles.Left;
            listHelp.Margin = new Padding(0, 2, 0, 2);
            optionsToggle.Font = smallFont;
            optionsToggle.Anchor = AnchorStyles.Right;
            optionsToggle.AccessibleName = "Tùy chọn";
            optionsToggle.AccessibleDescription = "Đang đóng tùy chọn";
            footer.Controls.Add(listHelp, 0, 0);
            footer.Controls.Add(optionsToggle, 1, 0);

            options.TabIndex = 5;
            options.Margin = new Padding(2, 6, 2, 2);
            includeEditorialHints.ForeColor = useColor.ForeColor = ForeColor;
            dataDiagnostics.Font = smallFont;
            dataDiagnostics.ForeColor = contrast ? SystemColors.WindowText : StitchPalette.TextMuted;
            dataDiagnostics.Margin = new Padding(2, 0, 2, 6);
            dataDiagnostics.Visible = false;
            markerStatus.Font = smallFont;
            markerStatus.ForeColor = contrast ? SystemColors.WindowText : StitchPalette.TextMuted;
            manageWords.Font = smallFont;
            copyFindings.Font = smallFont;
            copyFindings.Anchor = AnchorStyles.Left;
            options.Controls.Add(includeEditorialHints, 0, 0);
            options.Controls.Add(useColor, 0, 1);
            options.Controls.Add(markerStatus, 0, 2);
            options.Controls.Add(manageWords, 0, 3);
            options.Controls.Add(copyFindings, 0, 4);
            options.Controls.Add(dataDiagnostics, 0, 5);
            options.Visible = false;
            markerStatus.Visible = false;
            markerStatus.TextChanged += (_, __) => markerStatus.Visible = markerStatus.Text.Length != 0;

            layout.Controls.Add(header, 0, 0);
            layout.Controls.Add(summary, 0, 1);
            layout.Controls.Add(summaryBreakdown, 0, 2);
            layout.Controls.Add(scanScope, 0, 3);
            layout.Controls.Add(readAgain, 0, 4);
            layout.Controls.Add(actions, 0, 5);
            layout.Controls.Add(staleBanner, 0, 6);
            layout.Controls.Add(listHost, 0, listRowIndex);
            layout.Controls.Add(detail, 0, 8);
            layout.Controls.Add(status, 0, 9);
            layout.Controls.Add(footer, 0, 10);
            layout.Controls.Add(options, 0, 11);
            viewport.Controls.Add(layout);
            Controls.Add(viewport);

            void FitLayout()
            {
                // Reserve the scrolling gutter to avoid width feedback when labels wrap.
                int minWidth = ScalePixels(220) + layout.Padding.Horizontal;
                if (viewport.AutoScrollMinSize.Width != minWidth)
                    viewport.AutoScrollMinSize = new Size(minWidth, 0);
                int width = Math.Max(minWidth, viewport.Width - SystemInformation.VerticalScrollBarWidth) - layout.Padding.Horizontal;
                var limit = new Size(Math.Max(1, width - status.Margin.Horizontal), 0);
                summary.MaximumSize = summaryBreakdown.MaximumSize = status.MaximumSize =
                    includeEditorialHints.MaximumSize = useColor.MaximumSize = limit;
                dataDiagnostics.MaximumSize = new Size(Math.Max(1, width - dataDiagnostics.Margin.Horizontal), 0);
                scanScope.SetTextWidth(width);
                staleBanner.SetTextWidth(width);
                int toggleWidth = optionsToggle.GetPreferredSize(Size.Empty).Width;
                optionsToggle.MinimumSize = new Size(toggleWidth, ScalePixels(26));
                listHelp.MaximumSize = new Size(Math.Max(1, limit.Width - toggleWidth - ScalePixels(12)), 0);
                detailInnerWidth = Math.Max(1, width - detail.Padding.Horizontal - detail.Margin.Horizontal);
                detailContext.MaximumSize = detailHelp.MaximumSize = markerStatus.MaximumSize = new Size(detailInnerWidth, 0);
                SetHeadingWidths();
                if (detail.Visible)
                    SetHeadingStacked(HeadingTooWide(suggestion.Text));
                int gearSide = ScalePixels(28);
                if (headerSettings.Width != gearSide || headerSettings.Height != gearSide)
                    headerSettings.Size = new Size(gearSide, gearSide);
                readAgain.MinimumSize = new Size(0, ScalePixels(36));
                previous.MinimumSize = next.MinimumSize = skip.MinimumSize = skipWord.MinimumSize = new Size(0, ScalePixels(32));
                // Use fixed 1-row margins so the 1-row <-> 2x2 threshold never oscillates across layout passes.
                int RequiredWidth(StitchButton button, int share, int oneRowMarginH)
                {
                    int cell = button.GetPreferredSize(Size.Empty).Width + oneRowMarginH;
                    return (cell * 100 + share - 1) / share;
                }
                int oneRowWidth = Math.Max(Math.Max(RequiredWidth(previous, 23, 3), RequiredWidth(next, 22, 9)),
                    Math.Max(RequiredWidth(skip, 28, 4), RequiredWidth(skipWord, 27, 2)));
                bool compact = width - actions.Margin.Horizontal < oneRowWidth;
                if (compactActions != compact)
                {
                    compactActions = compact;
                    actions.SuspendLayout();
                    actions.SetCellPosition(next, new TableLayoutPanelCellPosition(compact ? 2 : 1, 0));
                    actions.SetCellPosition(skip, new TableLayoutPanelCellPosition(compact ? 0 : 2, compact ? 1 : 0));
                    actions.SetCellPosition(skipWord, new TableLayoutPanelCellPosition(compact ? 2 : 3, compact ? 1 : 0));
                    actions.SetColumnSpan(previous, compact ? 2 : 1);
                    actions.SetColumnSpan(next, compact ? 2 : 1);
                    actions.SetColumnSpan(skip, compact ? 2 : 1);
                    actions.SetColumnSpan(skipWord, compact ? 2 : 1);
                    actions.ColumnStyles[0].Width = compact ? 25 : 23;
                    actions.ColumnStyles[1].Width = compact ? 25 : 22;
                    actions.ColumnStyles[2].Width = compact ? 25 : 28;
                    actions.ColumnStyles[3].Width = compact ? 25 : 27;
                    previous.Margin = compact ? new Padding(0, 2, 3, 2) : new Padding(0, 2, 3, 2);
                    next.Margin = compact ? new Padding(3, 2, 0, 2) : new Padding(3, 2, 6, 2);
                    skip.Margin = compact ? new Padding(0, 2, 3, 2) : new Padding(2, 2, 2, 2);
                    skipWord.Margin = compact ? new Padding(3, 2, 0, 2) : new Padding(2, 2, 0, 2);
                    actions.ResumeLayout();
                }

                int rowHeight = Math.Max(list.Font.Height + ScalePixels(22), ScalePixels(42));
                if (list.ItemHeight != rowHeight)
                    list.ItemHeight = rowHeight;
                // Leave room for the header, summary, banners, actions, selected detail card and footer.
                int rows = Math.Max(5, Math.Min(9, (viewport.Height - ScalePixels(380)) / rowHeight));
                float height = rows * rowHeight + listHost.Padding.Vertical + listHost.Margin.Vertical;
                if (listRow.Height != height)
                    listRow.Height = height;
            }

            viewport.SizeChanged += (_, __) => FitLayout();
            list.HandleCreated += (_, __) => FitLayout();
            list.FontChanged += (_, __) => FitLayout();
            list.DpiChangedAfterParent += (_, __) => FitLayout();
            list.SizeChanged += (_, __) => KeepSelectionVisible();
            FitLayout();
        }

        private void DrawResult(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= list.Items.Count || e.Bounds.Width < 3)
                return;

            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            var row = (ResultRow)list.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0 && !needsRescan;
            bool contrast = SystemInformation.HighContrast;
            FindingChannel channel = row.Issue.Channel;
            bool hasBadge = channel != FindingChannel.Spelling;
            ChannelStyle style = ChannelStyle.For(channel);

            Color surface = selected
                ? (contrast ? SystemColors.Highlight : StitchPalette.SelectedFill)
                : (contrast ? SystemColors.Window : StitchPalette.Surface);
            Color ink = needsRescan ? SystemColors.GrayText
                : selected && contrast ? SystemColors.HighlightText
                : contrast ? SystemColors.WindowText : StitchPalette.Ink;
            Color numberColor = needsRescan ? SystemColors.GrayText
                : selected ? (contrast ? SystemColors.HighlightText : StitchPalette.Primary)
                : (contrast ? SystemColors.WindowText : StitchPalette.TextMuted);

            using (var background = new SolidBrush(surface))
                g.FillRectangle(background, e.Bounds);

            if (selected)
            {
                Color accent = contrast ? SystemColors.HighlightText : StitchPalette.Primary;
                int barW = ScalePixels(3);
                using (var bar = new SolidBrush(accent))
                    g.FillRectangle(bar, e.Bounds.X, e.Bounds.Y, barW, e.Bounds.Height);
                using (var edge = new Pen(accent, 1f))
                    g.DrawRectangle(edge, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
            }
            else if (e.Index + 1 < list.Items.Count)
            {
                using (var div = new Pen(contrast ? SystemColors.ControlDark : StitchPalette.RowDivider))
                    g.DrawLine(div, e.Bounds.Left + ScalePixels(10), e.Bounds.Bottom - 1,
                        e.Bounds.Right - ScalePixels(10), e.Bounds.Bottom - 1);
            }

            int padX = ScalePixels(10);
            int gap = ScalePixels(5);
            var slot = new Rectangle(e.Bounds.X + padX, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 2 * padX), e.Bounds.Height);

            // Row index: muted regular when unselected, bold Office blue when selected (Stitch A).
            Font numFont = selected ? boldFont : paneFont;
            int numWidth = Measure("00", boldFont) + ScalePixels(8);
            DrawTextSpan(row.Caption, numFont, numWidth, numberColor, false);

            // Optional rounded Table badge with crisp vector grid icon (Stitch B). In a narrow slot it yields
            // to the channel badge drawn below, then falls back to its icon or is dropped.
            bool tableAfterBadge = row.Issue.InTable && channel >= FindingChannel.Editorial &&
                slot.Width < ScalePixels(220);
            if (row.Issue.InTable && !tableAfterBadge)
                DrawTableBadge(false);

            // Optional rounded channel badge distinguishing Ngữ cảnh / Biên tập / Nhắc nghĩa / Cá nhân rows.
            if (hasBadge)
                DrawPillBadge(FindingPresentation.BadgeLabel(channel, row.Issue.IsHint),
                    contrast || needsRescan ? surface : style.BadgeFill,
                    contrast || needsRescan ? ink : style.BadgeBorder,
                    contrast || needsRescan ? ink : style.BadgeInk);
            if (tableAfterBadge)
                DrawTableBadge(true);

            // Error word rounded chip + balanced whole-word before/after context.
            string error = row.Issue.Text;
            int chipPadX = ScalePixels(6);
            int chipWidth = Measure(error, boldFont) + 2 * chipPadX;
            string before = row.Issue.Snippet.Before;
            int contextWidth = Math.Max(0, slot.Width - chipWidth - ScalePixels(4));
            int beforeLimit = row.Issue.Snippet.After.Length == 0 ? contextWidth : (contextWidth * 48) / 100;
            if (Measure(before, paneFont) > beforeLimit)
                before = FitTailWordBoundary(before, beforeLimit);

            DrawTextSpan(before, paneFont, Measure(before, paneFont), ink, false);
            DrawErrorChip(error, chipWidth, style, row.Issue.IsHint);
            string after = row.Issue.Snippet.After;
            if (Measure(after, paneFont) > slot.Width)
                after = FitHeadWordBoundary(after, slot.Width);
            DrawTextSpan(after, paneFont, slot.Width, ink, false);

            if (selected)
                e.DrawFocusRectangle();

            int Measure(string text, Font font) => text.Length == 0 ? 0 :
                TextRenderer.MeasureText(g, text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;

            string FitHeadWordBoundary(string text, int maxWidth)
            {
                if (maxWidth < Measure("…", paneFont))
                    return "";
                // Snap trailing trim to whole word boundaries so words never clip mid-syllable.
                for (int i = text.Length - 1; i > 0; --i)
                {
                    if (!char.IsWhiteSpace(text[i]) || char.IsWhiteSpace(text[i - 1]))
                        continue;
                    string candidate = text.Substring(0, i) + "…";
                    if (Measure(candidate, paneFont) <= maxWidth)
                        return candidate;
                }
                return text;
            }

            string FitTailWordBoundary(string text, int maxWidth)
            {
                if (maxWidth < Measure("…", paneFont))
                    return "";
                // First try snapping to whole word boundaries after whitespace so words are never sliced in half.
                for (int i = 0; i < text.Length - 1; ++i)
                {
                    if (!char.IsWhiteSpace(text[i]) || char.IsWhiteSpace(text[i + 1]))
                        continue;
                    string candidate = "…" + text.Substring(i + 1);
                    if (Measure(candidate, paneFont) <= maxWidth)
                        return candidate;
                }
                // Fall back to safe grapheme cluster trimming only if a single word exceeds maxWidth.
                var elements = StringInfo.GetTextElementEnumerator(text);
                while (elements.MoveNext())
                {
                    if (elements.ElementIndex == 0)
                        continue;
                    string tail = "…" + text.Substring(elements.ElementIndex);
                    if (Measure(tail, paneFont) <= maxWidth)
                        return tail;
                }
                return "…";
            }

            void DrawTextSpan(string text, Font font, int width, Color textColor, bool center)
            {
                width = Math.Min(slot.Width, width);
                if (width <= 0 || text.Length == 0)
                    return;
                var box = new Rectangle(slot.X, slot.Y, width, slot.Height);
                TextRenderer.DrawText(g, text, font, box, textColor,
                    TextFormatFlags.VerticalCenter | (center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left) |
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                slot.X += width;
                slot.Width -= width;
            }

            void DrawErrorChip(string text, int width, ChannelStyle colors, bool hint)
            {
                width = Math.Min(slot.Width, width);
                if (width <= 0 || text.Length == 0)
                    return;
                int chipH = Math.Min(slot.Height - ScalePixels(10), boldFont.Height + ScalePixels(6));
                float chipY = slot.Y + (slot.Height - chipH) / 2f;
                var chipRect = new RectangleF(slot.X, chipY, width, chipH);
                Color chipFill = contrast || needsRescan ? surface : colors.ChipFill;
                Color chipText = contrast || needsRescan ? ink : hint ? colors.BadgeInk : colors.ChipInk;
                float r = ScalePixels(4);

                if (hint)
                {
                    // Dashed outline, no fill: "consider" next to the solid "fix" chips. Kept when stale and in High Contrast.
                    using (var dash = new Pen(chipText, 1f) { DashStyle = DashStyle.Dash })
                    using (var path = StitchGraphics.RoundedRect(chipRect, r))
                        g.DrawPath(dash, path);
                }
                else if (chipFill != surface && width > 2)
                {
                    StitchGraphics.FillRoundedRect(g, chipRect, r, chipFill);
                    if (colors.ChipBorder is Color border)
                        StitchGraphics.DrawRoundedRect(g, chipRect, r, border, 1f);
                }
                var textBox = new Rectangle(slot.X, slot.Y, width, slot.Height);
                TextRenderer.DrawText(g, text, boldFont, textBox, chipText,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                slot.X += width + ScalePixels(2);
                slot.Width = Math.Max(0, slot.Width - width - ScalePixels(2));
            }

            void DrawPillBadge(string label, Color fill, Color border, Color textColor)
            {
                int innerPad = ScalePixels(5);
                int w = Measure(label, smallFont) + 2 * innerPad;
                if (w + gap > slot.Width)
                    return;
                int h = Math.Min(slot.Height - ScalePixels(12), smallFont.Height + ScalePixels(4));
                var rect = new RectangleF(slot.X, slot.Y + (slot.Height - h) / 2f, w, h);
                float r = ScalePixels(4);
                if (fill != surface)
                    StitchGraphics.FillRoundedRect(g, rect, r, fill);
                StitchGraphics.DrawRoundedRect(g, rect, r, border, 1f);
                TextRenderer.DrawText(g, label, smallFont,
                    new Rectangle(slot.X, slot.Y, w, slot.Height), textColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                slot.X += w + gap;
                slot.Width = Math.Max(0, slot.Width - w - gap);
            }

            void DrawTableBadge(bool iconFallback)
            {
                int innerPad = ScalePixels(5);
                int iconSize = ScalePixels(10);
                int iconGap = ScalePixels(4);
                int labelW = Measure("Bảng", smallFont);
                int w = innerPad + iconSize + iconGap + labelW + innerPad;
                bool iconOnly = false;
                if (w + gap > slot.Width)
                {
                    // Yielding to the channel badge: keep the grid icon and drop the label, or drop the badge.
                    iconOnly = true;
                    w = innerPad * 2 + iconSize;
                    if (!iconFallback || w + gap > slot.Width)
                        return;
                }
                int h = Math.Min(slot.Height - ScalePixels(12), smallFont.Height + ScalePixels(4));
                var rect = new RectangleF(slot.X, slot.Y + (slot.Height - h) / 2f, w, h);
                Color fill = contrast || needsRescan ? surface : StitchPalette.TableBadgeFill;
                Color border = contrast || needsRescan ? ink : StitchPalette.TableBadgeBorder;
                Color textColor = contrast || needsRescan ? ink : StitchPalette.TableBadgeInk;
                float r = ScalePixels(4);
                if (fill != surface)
                    StitchGraphics.FillRoundedRect(g, rect, r, fill);
                StitchGraphics.DrawRoundedRect(g, rect, r, border, 1f);
                StitchGraphics.DrawTableIcon(g,
                    new RectangleF(slot.X + innerPad, slot.Y + (slot.Height - iconSize) / 2f, iconSize, iconSize),
                    textColor);
                if (!iconOnly)
                    TextRenderer.DrawText(g, "Bảng", smallFont,
                        new Rectangle(slot.X + innerPad + iconSize + iconGap, slot.Y, labelW + 2, slot.Height), textColor,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left |
                        TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                slot.X += w + gap;
                slot.Width = Math.Max(0, slot.Width - w - gap);
            }
        }

        // Per-channel colors. BadgeInk is also the ink of the card's location tag; a null chip border leaves the
        // chip filled without an outline (Spelling, as in v5).
        private readonly struct ChannelStyle
        {
            private ChannelStyle(Color badgeFill, Color badgeBorder, Color badgeInk, Color chipFill, Color? chipBorder,
                Color chipInk)
            {
                BadgeFill = badgeFill;
                BadgeBorder = badgeBorder;
                BadgeInk = badgeInk;
                ChipFill = chipFill;
                ChipBorder = chipBorder;
                ChipInk = chipInk;
            }

            internal Color BadgeFill { get; }
            internal Color BadgeBorder { get; }
            internal Color BadgeInk { get; }
            internal Color ChipFill { get; }
            internal Color? ChipBorder { get; }
            internal Color ChipInk { get; }

            internal static ChannelStyle For(FindingChannel channel)
            {
                switch (channel)
                {
                    case FindingChannel.Context:
                        return new ChannelStyle(StitchPalette.ContextBadgeFill, StitchPalette.ContextBadgeBorder,
                            StitchPalette.ContextBadgeInk, StitchPalette.ContextChipFill, StitchPalette.ContextChipBorder,
                            StitchPalette.ContextChipInk);
                    case FindingChannel.Editorial:
                        return new ChannelStyle(StitchPalette.EditorialBadgeFill, StitchPalette.EditorialBadgeBorder,
                            StitchPalette.EditorialBadgeInk, StitchPalette.EditorialChipFill, StitchPalette.EditorialChipBorder,
                            StitchPalette.EditorialChipInk);
                    case FindingChannel.Personal:
                        return new ChannelStyle(StitchPalette.PersonalBadgeFill, StitchPalette.PersonalBadgeBorder,
                            StitchPalette.PersonalBadgeInk, StitchPalette.PersonalChipFill, StitchPalette.PersonalChipBorder,
                            StitchPalette.PersonalChipInk);
                    default:
                        return new ChannelStyle(StitchPalette.Surface, StitchPalette.Surface, StitchPalette.TextMuted,
                            StitchPalette.SpellingChipFill, null, StitchPalette.SpellingChipInk);
                }
            }
        }

        private void KeepSelectionVisible()
        {
            if (!list.IsHandleCreated || list.SelectedIndex < 0)
                return;
            int selected = list.SelectedIndex;
            int top = list.TopIndex;
            int visibleRows = Math.Max(1, list.ClientSize.Height / list.ItemHeight);
            if (selected < top)
                list.TopIndex = selected;
            else if (selected - top >= visibleRows)
                list.TopIndex = selected - visibleRows + 1;
        }

        internal Word.Window Window { get; }
        private DocumentIgnoredWords IgnoredWords { get; }

        internal bool IsFor(Word.Window window) =>
            window != null && window.Hwnd == handle &&
            ComIdentity.Same(Window, window) && IsForDocument(window.Document);

        internal bool IsForDocument(Word.Document candidate) => ComIdentity.Same(document, candidate);

        internal void InvalidateForClose()
        {
            ResetResults("Word đang đóng tài liệu. Nếu vẫn mở, bấm Quét lại.");
        }

        internal void Attach(CustomTaskPaneCollection panes)
        {
            pane = panes.Add(this, "VietSpell", Window);
            pane.DockPosition = Office.MsoCTPDockPosition.msoCTPDockPositionRight;
            pane.DockPositionRestrict = Office.MsoCTPDockPositionRestrict.msoCTPDockPositionRestrictNoChange;
            pane.Width = 340;
            pane.VisibleChanged += OnPaneVisibilityChanged;
        }

        private void OnPaneVisibilityChanged(object sender, EventArgs e)
        {
            if (pane != null && !pane.Visible)
                DismissPulse();
        }

        internal void Detach(CustomTaskPaneCollection panes)
        {
            try
            {
                CustomTaskPane current = pane;
                pane = null;
                if (current != null)
                {
                    current.VisibleChanged -= OnPaneVisibilityChanged;
                    panes.Remove(current);
                }
            }
            catch (Exception error) when (error is COMException || error is ObjectDisposedException)
            {
                // Word can tear down the native pane before the activation that prunes it.
                Trace.WriteLine($"VietSpell: cannot detach results pane; HRESULT=0x{error.HResult:X8}");
            }
            finally
            {
                if (!IsDisposed)
                    Dispose();
            }
        }

        internal void Scan()
        {
            ResetResults("Đang kiểm tra chính tả tiếng Việt…");
            try
            {
                if (!IsActive(out string rejection))
                {
                    status.Text = rejection ?? "Cửa sổ gốc không còn hoạt động.";
                    return;
                }
                pane.Visible = true;
                if (!SpellingResults.CanRead(document, out rejection))
                {
                    status.Text = rejection;
                    return;
                }
                snapshot = SpellingResults.Read(document, userRules, includeEditorialHints.Checked);
                if (!snapshot.SameSource(skipBasis))
                    skipped.Clear();
                skipBasis = skipped.Count == 0 ? null : snapshot;
                scannedAt = DateTime.Now;
                const string noErrorsCaveat = "Không có lỗi ≠ tài liệu đúng.";
                bool showScope = snapshot.ExcludedParagraphs > 0 || snapshot.UnmappedFindings > 0;
                if (showScope)
                {
                    string scopeText = $"Bỏ qua {snapshot.ExcludedParagraphs} đoạn (field/trích dẫn, chữ ẩn, sửa đổi). {noErrorsCaveat}";
                    if (snapshot.UnmappedFindings > 0)
                        scopeText += $" {snapshot.UnmappedFindings} kết quả không định vị được.";
                    scanScope.BannerText = scopeText;
                    scanScope.Visible = true;
                }
                list.BeginUpdate();
                try
                {
                    for (int i = 0; i < snapshot.Issues.Count; ++i)
                    {
                        Issue issue = snapshot.Issues[i];
                        if (!skipped.Contains(issue.Start) && !IgnoredWords.Contains(issue.Text))
                            list.Items.Add(new ResultRow(i + 1, issue));
                    }
                }
                finally
                {
                    list.EndUpdate();
                    UpdateActions();
                }
                UpdateCount();
                string warning = snapshot.RulesWarning;
                dataDiagnostics.Text = !snapshot.UsesLexicon
                    ? "Chưa nạp đủ dữ liệu mở rộng (lexicon/ngữ cảnh) — đang chạy chế độ cơ bản."
                    : !snapshot.UsesNgram
                    ? "Chưa nạp mô hình n-gram — đang chạy chế độ chính tả và cụm OOV."
                    : "";
                status.Text = !snapshot.UsesLexicon ? "Chỉ dùng luật chính tả; không có từ điển cụm."
                    : !snapshot.UsesNgram ? "Chưa có mô hình n-gram; chỉ kiểm tra chính tả và cụm OOV."
                    : list.Items.Count == 0 && snapshot.Issues.Count > 0 ? "Đã ẩn tất cả kết quả." : "";
                // Keep the remaining scan available when supplemental rules cannot be read.
                if (!string.IsNullOrEmpty(warning))
                {
                    dataDiagnostics.Text = Prepend(warning, dataDiagnostics.Text);
                    status.Text = Prepend(warning, status.Text);
                }
                dataDiagnostics.Visible = dataDiagnostics.Text.Length != 0;
                if (!showScope && snapshot.Issues.Count == 0)
                    status.Text = status.Text.Length == 0 ? noErrorsCaveat : status.Text + " " + noErrorsCaveat;
            }
            catch (InvalidOperationException error)
            {
                ResetResults(error.Message);
            }
            catch (Exception error) when (error is COMException || error is InvalidComObjectException)
            {
                Trace.WriteLine($"VietSpell: scan failed; HRESULT=0x{error.HResult:X8}");
                ResetResults("Word không kiểm tra được an toàn. Bấm Quét lại để thử lại.");
            }
        }

        private void ResetResults(string message, string count = "Chưa có kết quả")
        {
            ClearMarker();
            snapshot = null;
            list.Items.Clear();
            summary.Text = count;
            SetBreakdown(null);
            needsRescan = false;
            staleBanner.Visible = scanScope.Visible = dataDiagnostics.Visible = false;
            dataDiagnostics.Text = "";
            list.Enabled = true;
            status.Text = message;
            UpdateActions();
        }

        // Line 2 of the Editorial summary; it carries the bottom spacing of the summary block.
        private void SetBreakdown(string text)
        {
            summaryBreakdown.Text = text ?? "";
            summaryBreakdown.Visible = text != null;
            summary.Margin = new Padding(1, 2, 1, text != null ? 2 : 8);
        }

        private void UpdateCount()
        {
            int remaining = list.Items.Count;
            int ignored = snapshot.Issues.Count - remaining;
            int contextCount = 0, editorialCount = 0, personalCount = 0;
            for (int i = 0; i < remaining; ++i)
            {
                FindingChannel channel = ((ResultRow)list.Items[i]).Issue.Channel;
                if (channel == FindingChannel.Context)
                    ++contextCount;
                else if (channel == FindingChannel.Editorial)
                    ++editorialCount;
                else if (channel == FindingChannel.Personal)
                    ++personalCount;
            }
            int spellingCount = remaining - contextCount - editorialCount - personalCount;
            bool hasSupplementalFindings = editorialCount != 0 || personalCount != 0;
            string breakdown = null;
            if (hasSupplementalFindings)
            {
                var parts = new StringBuilder();
                void Part(int count, string name)
                {
                    if (count <= 0)
                        return;
                    if (parts.Length != 0)
                        parts.Append(" · ");
                    parts.Append(count).Append(' ').Append(name);
                }
                Part(spellingCount, "chính tả");
                Part(contextCount, "ngữ cảnh");
                Part(editorialCount, "biên tập");
                Part(personalCount, "cá nhân");
                breakdown = parts.ToString();
            }
            summary.Text = $"{remaining} chỗ nghi sai"
                + (hasSupplementalFindings || contextCount == 0 ? "" : $" ({spellingCount} chính tả · {contextCount} ngữ cảnh)")
                + $" · quét lúc {scannedAt:HH:mm}" + (ignored > 0 ? $" · đã ẩn {ignored}" : "");
            SetBreakdown(breakdown);
        }

        private void UpdateActions()
        {
            int index = list.SelectedIndex;
            previous.Enabled = !needsRescan && index > 0;
            next.Enabled = !needsRescan && index + 1 < list.Items.Count;
            skip.Enabled = skipWord.Enabled = !needsRescan && index >= 0;
            copyFindings.Enabled = list.Items.Count != 0;
        }

        private void SelectAndNavigate(int index)
        {
            if (index < 0 || index >= list.Items.Count)
                return;
            list.SelectedIndex = index;
            Navigate(index);
        }

        private void SkipSelected()
        {
            int index = list.SelectedIndex;
            if (snapshot == null || !(list.SelectedItem is ResultRow row))
                return;
            skipBasis = snapshot;
            skipped.Add(row.Issue.Start);
            ClearMarker();
            list.Items.RemoveAt(index);
            list.ClearSelected();
            UpdateActions();
            UpdateCount();
            if (index < list.Items.Count)
                SelectAndNavigate(index);
            else
                status.Text = list.Items.Count == 0 ? "Đã ẩn tất cả kết quả." : "Đã ẩn mục này.";
        }

        private void RemoveIgnoredWords()
        {
            if (snapshot == null)
                return;
            list.BeginUpdate();
            try
            {
                for (int i = list.Items.Count - 1; i >= 0; --i)
                    if (IgnoredWords.Contains(((ResultRow)list.Items[i]).Issue.Text))
                        list.Items.RemoveAt(i);
                list.ClearSelected();
            }
            finally { list.EndUpdate(); }
            ClearMarker();
            UpdateActions();
            UpdateCount();
            status.Text = "Đã ẩn từ này trong phiên tài liệu.";
        }

        private void CopyFindings()
        {
            var text = new StringBuilder();
            foreach (ResultRow row in list.Items)
            {
                string line = FindingPresentation.CopyLine(row.Number, row.Issue.Text, row.Issue.Suggestion,
                    row.Issue.Context, row.Issue.IsHint, row.Issue.Note);
                // Every v5 result, even without a suggested replacement, has a clipboard line.
                if (text.Length != 0)
                    text.AppendLine();
                text.Append(line);
            }
            if (text.Length == 0)
                return;
            try
            {
                Clipboard.SetText(text.ToString());
                status.Text = "Đã sao chép danh sách lỗi.";
            }
            catch (ExternalException)
            {
                status.Text = "Chưa sao chép được danh sách lỗi. Hãy thử lại.";
            }
        }

        private bool IsActive(out string rejection)
        {
            rejection = null;
            if (IsDisposed || pane == null)
                return false;
            rejection = SpellingResults.ProtectedViewRejection(application, Window);
            return rejection == null && application.Windows.Count != 0 && IsFor(application.ActiveWindow);
        }

        private void Navigate(int index)
        {
            SpellingResults scanned = snapshot;
            if (needsRescan || scanned == null || index < 0 || index >= list.Items.Count)
                return;
            ClearMarker();
            var row = (ResultRow)list.Items[index];
            try
            {
                if (!IsActive(out string rejection) || pane?.Visible != true)
                {
                    if (rejection == null)
                        status.Text = "Cửa sổ gốc không còn hoạt động. Không điều hướng.";
                    else
                        ResetResults(rejection);
                    return;
                }
                if (Window.Split || Window.View.Type != Word.WdViewType.wdPrintView)
                {
                    status.Text = "Chuyển sang Bố trí In và bỏ chia cửa sổ để điều hướng.";
                    return;
                }
                Issue item = row.Issue;
                Word.Range target = scanned.Resolve(document, item, out rejection, out bool documentChanged);
                if (target == null)
                {
                    if (documentChanged)
                        MarkStale();
                    else
                        ResetResults(rejection ?? "Không còn xác nhận được vùng lỗi. Bấm Quét lại.", "Cần quét lại");
                    return;
                }
                if (!ReferenceEquals(snapshot, scanned) || !IsActive(out _))
                    return;
                object alignTop = true;
                Window.ScrollIntoView(target, ref alignTop);
                if (!ReferenceEquals(snapshot, scanned) || !IsActive(out _) || !SpellingResults.Matches(target, item))
                {
                    ResetResults("Không còn xác nhận được vùng chọn. Bấm Quét lại trước khi đi tiếp.", "Cần quét lại");
                    return;
                }
                target.Select();
                if (!MatchesSelection(item))
                {
                    status.Text = "Word không xác nhận vùng chọn chính xác.";
                    return;
                }
                status.Text = "";
                ShowDetail(item);
                if (useColor.Checked)
                {
                    if (pulse == null)
                        pulse = new WarningPulse();
                    string reason = pulse.ShowForSelection(Window, target, item.Text,
                        () => ReferenceEquals(snapshot, scanned) && IsActive(out _) && MatchesSelection(item),
                        message => markerStatus.Text = message);
                    markerStatus.Text = reason == null ? "Viền chỉ đánh dấu vùng chọn, không đổi tài liệu."
                        : $"Không vẽ viền: {reason} Vùng chọn Word vẫn dùng được.";
                }
            }
            catch (Exception error) when (error is COMException || error is InvalidComObjectException)
            {
                Trace.WriteLine($"VietSpell: cannot navigate to finding; HRESULT=0x{error.HResult:X8}");
                status.Text = "Word không còn cho phép điều hướng trong cửa sổ này.";
            }
        }

        private bool HeadingTooWide(string text) =>
            TextRenderer.MeasureText(text, boldFont).Width > Math.Max(1, detailInnerWidth * 44 / 100);

        private void SetHeadingStacked(bool stacked)
        {
            if (headingStacked == stacked)
                return;
            detailHeading.SuspendLayout();
            try
            {
                // The fixed two-column grid cannot lay out a two-column span starting at column 1.
                if (stacked)
                    detailHeading.SetCellPosition(location, new TableLayoutPanelCellPosition(0, 1));
                detailHeading.SetColumnSpan(suggestion, stacked ? 2 : 1);
                detailHeading.SetColumnSpan(location, stacked ? 2 : 1);
                if (!stacked)
                    detailHeading.SetCellPosition(location, new TableLayoutPanelCellPosition(1, 0));
                location.TextAlign = stacked ? ContentAlignment.TopLeft : ContentAlignment.TopRight;
                headingStacked = stacked;
                SetHeadingWidths();
            }
            finally { detailHeading.ResumeLayout(true); }
        }

        private void SetHeadingWidths()
        {
            suggestion.MaximumSize = new Size(Math.Max(1, detailInnerWidth * (headingStacked ? 100 : 44) / 100), 0);
            location.MaximumSize = new Size(Math.Max(1, detailInnerWidth * (headingStacked ? 100 : 56) / 100), 0);
        }

        private void ShowDetail(Issue issue)
        {
            FindingChannel channel = issue.Channel;
            bool isContext = channel == FindingChannel.Context;
            bool isEditorial = channel == FindingChannel.Editorial;
            bool isPersonal = channel == FindingChannel.Personal;
            suggestion.Text = issue.Suggestion == null ? issue.Text : $"{issue.Text} → {issue.Suggestion}";
            SetHeadingStacked(HeadingTooWide(suggestion.Text));
            location.Text = $"{FindingPresentation.Label(channel, issue.IsHint)} · {(issue.InTable ? "Trong bảng" : "Thân văn bản")}";
            location.ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : ChannelStyle.For(channel).BadgeInk;
            // Editorial rows show the rule's note; personal rows add nothing beyond the suggestion.
            string note = isEditorial ? issue.Note ?? ""
                : isPersonal ? ""
                : !string.IsNullOrEmpty(issue.Context) ? issue.Context
                : issue.Suggestion == null ? "Nghi sai cấu trúc âm tiết; chưa có gợi ý." : "";
            detailContext.Text = note;
            detailContext.Visible = note.Length != 0;
            detailHelp.Text = issue.IsHint
                ? isPersonal ? "Từ bạn đã đánh dấu để nhắc. Bạn quyết định." : "Chỉ là nhắc nghĩa, không bắt buộc sửa. Bạn quyết định."
                : isContext ? "Gợi ý theo ngữ cảnh. Bấm vào văn bản trong Word để tự sửa."
                : isPersonal ? "Từ trong danh sách của bạn. Quản lý ở Tùy chọn."
                : "Bấm vào văn bản trong Word để tự sửa.";
            detail.Visible = true;
        }

        private void MarkStale()
        {
            needsRescan = true;
            ClearMarker();
            status.Text = "";
            staleBanner.Visible = true;
            list.Enabled = false;
            UpdateActions();
            readAgain.Focus();
        }

        private bool MatchesSelection(Issue item)
        {
            Word.Selection selection = Window.Selection;
            return selection.StoryType == Word.WdStoryType.wdMainTextStory &&
                selection.Start == item.Start && selection.End == item.End &&
                string.Equals(selection.Text, item.Text, StringComparison.Ordinal);
        }

        private void ClearMarker()
        {
            DismissPulse();
            detail.Visible = false;
            markerStatus.Text = "";
        }

        internal void DismissPulse() => pulse?.Dismiss();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                // Word can tear this pane down while the rules dialog is open; the dialog belongs to the pane.
                rulesDialog?.Close();
                rulesDialog = null;
                IgnoredWords.Changed -= RemoveIgnoredWords;
                pane = null;
                pulse?.Dispose();
                pulse = null;
                snapshot = null;
                skipBasis = null;
            }
            base.Dispose(disposing);
            if (disposing)
            {
                headingFont.Dispose();
                boldFont.Dispose();
                smallFont.Dispose();
                paneFont.Dispose();
            }
        }

        private sealed class ResultRow
        {
            internal ResultRow(int number, Issue issue)
            {
                Number = number;
                Caption = number.ToString("00", CultureInfo.InvariantCulture);
                Issue = issue;
            }

            internal int Number { get; }
            internal string Caption { get; }
            internal Issue Issue { get; }
            public override string ToString() => $"{Caption}  {FindingPresentation.Narrator(Issue.Channel, Issue.IsHint)} "
                + $"{(Issue.InTable ? "[Bảng] " : "")}"
                + Issue.Snippet.Before + Issue.Text + Issue.Snippet.After;
        }
    }
}
