using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace VietSpell.Probe
{
    internal sealed class UserRulesDialog : Form
    {
        private readonly UserRulesStore store;
        private readonly Font small = new Font("Segoe UI", 8.25f);
        private readonly Font bold = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        private readonly Font heading = new Font("Segoe UI", 12.5f, FontStyle.Bold);
        private readonly Label subtitle = LabelText("Tự động áp dụng khi quét. Không sửa tài liệu.");
        private readonly TableLayoutPanel layout = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1 };
        private readonly ListBox list = new ListBox
        {
            BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, DrawMode = DrawMode.OwnerDrawFixed,
            IntegralHeight = false, AccessibleName = "Danh sách từ hay sai của tôi"
        };
        private readonly Label empty = new Label
        {
            AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
            Text = "Chưa có từ nào. Thêm cặp bạn hay gõ sai, ví dụ bộ nghành → bộ ngành."
        };
        private readonly TextBox wrong = Input("Từ sai");
        private readonly TextBox right = Input("Từ đúng, để trống nếu chỉ nhắc");
        private readonly Label note = LabelText("");
        private readonly Label message = LabelText("");
        private readonly Label inputHint = LabelText("Để trống “Từ đúng” nếu chỉ muốn nhắc.");
        private readonly StitchBanner error = new StitchBanner(true);
        private readonly StitchButton save = Button("&Thêm", StitchButtonKind.Primary);
        private readonly StitchButton remove = Button("&Xóa", StitchButtonKind.Secondary);
        private readonly StitchButton retry = Button("Thử &lại", StitchButtonKind.Secondary);
        private readonly StitchRoundedHost listHost;
        private readonly TableLayoutPanel commands;
        private readonly TableLayoutPanel fields;
        private readonly Label wrongLabel = LabelText("Từ &sai");
        private readonly Label rightLabel = LabelText("Từ đú&ng");
        private int editing = -1;
        private bool changing;
        private bool messageError;
        private bool prefilling;
        private bool compact;

        internal UserRulesDialog(UserRulesStore store, string selectedText)
        {
            this.store = store;
            SuspendLayout();
            Text = "Từ hay sai của tôi";
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleDimensions = new SizeF(7f, 15f);
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = MinimizeBox = false;
            KeyPreview = true;
            ClientSize = new Size(420, 480);
            AutoScroll = true;
            Padding = new Padding(16);
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.GrowStyle = TableLayoutPanelGrowStyle.AddRows;
            Controls.Add(layout);

            var title = LabelText(Text);
            title.Font = heading;
            Add(title);
            subtitle.Font = small;
            Add(subtitle);
            Add(error);
            listHost = new StitchRoundedHost(list) { Dock = DockStyle.Top, Height = 204 };
            listHost.Controls.Add(empty);
            empty.Font = small;
            Add(listHost);
            Add(note);

            fields = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 2, Dock = DockStyle.Top, Margin = Padding.Empty };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            fields.Controls.Add(wrongLabel, 0, 0);
            fields.Controls.Add(wrong, 1, 0);
            fields.Controls.Add(rightLabel, 0, 1);
            fields.Controls.Add(right, 1, 1);
            Add(fields);
            inputHint.Font = small;
            Add(inputHint);
            Add(message);

            StitchButton open = Button("&Mở tệp…", StitchButtonKind.Ghost);
            open.Font = small;
            commands = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 1, Dock = DockStyle.Top, Margin = Padding.Empty };
            commands.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            commands.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            commands.Controls.Add(Flow(save, remove, retry), 0, 0);
            commands.Controls.Add(open, 1, 0);
            Add(commands);
            var close = Button("Đón&g", StitchButtonKind.Secondary);
            close.DialogResult = DialogResult.Cancel;
            var footer = Flow(close);
            footer.FlowDirection = FlowDirection.RightToLeft;
            Add(footer);
            CancelButton = close;

            list.DrawItem += DrawRule;
            list.SelectedIndexChanged += (_, __) => { if (!changing) { MessageText(""); Edit(list.SelectedIndex); } };
            list.MouseDown += (_, e) =>
            {
                int index = list.IndexFromPoint(e.Location);
                if (index < 0) CancelEdit();
                else if (index == list.SelectedIndex && editing != index) Edit(index);
            };
            wrong.TextChanged += (_, __) => UpdateCommands();
            right.TextChanged += (_, __) => UpdateCommands();
            wrong.Enter += (_, __) => AcceptButton = save;
            right.Enter += (_, __) => AcceptButton = save;
            wrong.Leave += (_, __) => AcceptButton = null;
            right.Leave += (_, __) => AcceptButton = null;
            save.Click += (_, __) => SaveRule();
            remove.Click += (_, __) => DeleteRule();
            open.Click += (_, __) => OpenFile();
            retry.Click += (_, __) => { Reload(); if (!store.Error) wrong.Focus(); };
            Reload();
            if (!store.Error && PhraseRule.TryNormalize(selectedText, out string normalized) && normalized.Length != 0 && Find(normalized) < 0)
            {
                wrong.Text = normalized;
                prefilling = true;
            }
            ApplyColors();
            FitLayout();
            ResumeLayout(true);
        }

        internal bool Changed { get; private set; }
        private int Px(int value) => StitchGraphics.ScalePixels(value, DeviceDpi);

        private static TextBox Input(string name) => new TextBox
        {
            AccessibleName = name, Dock = DockStyle.Top, MaxLength = 40, AutoSize = false, Height = 28,
            Margin = new Padding(0, 0, 0, 6)
        };

        private static Label LabelText(string text) => new Label
        {
            Text = text, AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 6)
        };

        private static StitchButton Button(string text, StitchButtonKind kind) => new StitchButton(kind)
        {
            Text = text, AutoSize = true, Margin = new Padding(0, 0, 6, 4)
        };

        private static FlowLayoutPanel Flow(params Control[] controls)
        {
            var flow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true, Margin = Padding.Empty };
            flow.Controls.AddRange(controls);
            return flow;
        }

        private void Add(Control control)
        {
            int row = layout.RowCount++;
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(control, 0, row);
        }

        internal static Size ClampClient(Size desired, Size workingArea, Size frame, int margin) => new Size(
            Math.Max(1, Math.Min(desired.Width, workingArea.Width - frame.Width - 2 * margin)),
            Math.Max(1, Math.Min(desired.Height, workingArea.Height - frame.Height - 2 * margin)));

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ClampToScreen();
            if (!store.Error) (prefilling ? right : wrong).Focus();
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            ClampToScreen();
        }

        private void ClampToScreen()
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            ClientSize = ClampClient(new Size(Px(420), Px(480)), area.Size, Size - ClientSize, Px(8));
            Location = new Point(Math.Min(Math.Max(Left, area.Left), Math.Max(area.Left, area.Right - Width)),
                Math.Min(Math.Max(Top, area.Top), Math.Max(area.Top, area.Bottom - Height)));
            FitLayout();
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); FitLayout(); }

        private void FitLayout()
        {
            if (listHost == null || fields == null || commands == null) return;
            int width = Math.Max(1, ClientSize.Width - Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
            list.ItemHeight = Math.Max(Px(42), Font.Height + Px(22));
            listHost.Height = Math.Max(list.ItemHeight * 2 + Px(4), Math.Min(Px(204), ClientSize.Height / 2));
            foreach (Control control in layout.Controls)
                if (control.AutoSize) control.MaximumSize = new Size(width, 0);
            error.SetTextWidth(width);
            bool narrow = width < Px(360);
            if (narrow != compact)
            {
                compact = narrow;
                fields.SuspendLayout();
                fields.Controls.Clear();
                fields.RowCount = narrow ? 4 : 2;
                fields.ColumnCount = narrow ? 1 : 2;
                fields.ColumnStyles.Clear();
                if (!narrow) fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                fields.Controls.Add(wrongLabel, 0, 0);
                fields.Controls.Add(wrong, narrow ? 0 : 1, narrow ? 1 : 0);
                fields.Controls.Add(rightLabel, 0, narrow ? 2 : 1);
                fields.Controls.Add(right, narrow ? 0 : 1, narrow ? 3 : 1);
                fields.ResumeLayout();
            }
            wrong.Height = right.Height = Math.Max(Px(28), Font.Height + Px(6));
            wrongLabel.Font = rightLabel.Font = note.Font = message.Font = small;
        }

        private void Reload()
        {
            store.Reload();
            MessageText("");
            RefreshList(-1);
            error.Visible = store.Error;
            if (store.Error) error.BannerText = "Không đọc được user-rules.tsv. Kiểm tra quyền thư mục rồi bấm Thử lại.";
            retry.Visible = store.Error;
            list.Enabled = wrong.Enabled = right.Enabled = !store.Error;
        }

        private void RefreshList(int selection)
        {
            changing = true;
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                foreach (PhraseRule rule in store.Rules)
                    list.Items.Add(rule.Wrong + (rule.Suggestion == null ? " · chỉ nhắc" : " → " + rule.Suggestion));
                list.SelectedIndex = Math.Min(selection, list.Items.Count - 1);
                empty.Visible = list.Items.Count == 0 && !store.Error;
                list.Visible = list.Items.Count != 0 || store.Error;
                note.Text = store.InvalidCount == 0 ? "" : $"{store.InvalidCount} dòng không đọc được được giữ nguyên.";
                note.Visible = store.InvalidCount > 0;
                Edit(list.SelectedIndex);
            }
            finally { list.EndUpdate(); changing = false; }
        }

        private void Edit(int index)
        {
            editing = index;
            wrong.Text = index < 0 ? "" : store.Rules[index].Wrong;
            right.Text = index < 0 ? "" : store.Rules[index].Suggestion ?? "";
            UpdateCommands();
        }

        private void CancelEdit()
        {
            list.ClearSelected();
            Edit(-1);
            MessageText("");
        }

        private void UpdateCommands()
        {
            bool full = editing < 0 && store.Rules.Count >= UserRulesStore.Limit;
            save.Text = editing < 0 ? "&Thêm" : "&Lưu";
            save.Enabled = !store.Error && !full && !string.IsNullOrWhiteSpace(wrong.Text);
            remove.Enabled = !store.Error && list.SelectedIndex >= 0;
            if (full) MessageText("Đã đạt 500 từ. Xóa bớt để thêm.");
        }

        private void MessageText(string text, bool isError = false)
        {
            messageError = isError;
            message.Text = text;
            message.Visible = text.Length != 0;
            message.ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : isError ? StitchPalette.StaleIcon : StitchPalette.TextMuted;
        }

        private int Find(string text)
        {
            for (int i = 0; i < store.Rules.Count; ++i)
                if (string.Equals(text, store.Rules[i].Wrong, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        private void SaveRule()
        {
            if (!save.Enabled) return;
            if (!PhraseRule.TryNormalize(wrong.Text, out string before) || !PhraseRule.TryNormalize(right.Text, out string after) || before.Length == 0)
            {
                MessageText("Mỗi ô tối đa 40 ký tự và 4 từ, không chứa dấu câu, tab hoặc xuống dòng.", true);
                return;
            }
            if (string.Equals(before, after, StringComparison.OrdinalIgnoreCase))
            {
                MessageText("Từ sai và từ đúng giống nhau.", true);
                return;
            }
            int duplicate = Find(before);
            if (duplicate >= 0 && duplicate != editing)
            {
                list.SelectedIndex = duplicate;
                Edit(duplicate);
                right.Text = after;
                MessageText($"Đã có “{list.Items[duplicate]}”. Bấm Lưu để thay.");
                return;
            }
            int index = editing;
            if (!store.Save(index, new PhraseRule(before, after))) { SaveError(); return; }
            Changed = true;
            error.Visible = retry.Visible = false;
            RefreshList(index < 0 ? Find(before) : index);
            if (index < 0) Edit(-1);
            MessageText(index < 0 ? "Đã thêm." : "Đã lưu.");
            wrong.Focus();
        }

        private void DeleteRule()
        {
            int index = list.SelectedIndex;
            if (index < 0) return;
            if (!store.Save(index, null)) { SaveError(); return; }
            Changed = true;
            error.Visible = retry.Visible = false;
            RefreshList(index);
            MessageText("Đã xóa.");
        }

        private void SaveError()
        {
            error.BannerText = "Không lưu được thay đổi. Tệp có thể đang bị khóa, chỉ đọc hoặc đã sửa bên ngoài.";
            error.Visible = true;
            retry.Visible = true;
        }

        private void OpenFile()
        {
            try
            {
                store.EnsureFile();
                using (Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                    "/select,\"" + store.Path + "\"")) { }
            }
            catch (Exception ex) when (VietSpellFiles.IsFileError(ex) || ex is System.ComponentModel.Win32Exception)
            {
                MessageText("Không mở được thư mục.", true);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (wrong.Focused || right.Focused)
            {
                if (keyData == Keys.Enter) { if (save.Enabled) SaveRule(); return true; }
                if (keyData == Keys.Escape && editing >= 0) { CancelEdit(); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnSystemColorsChanged(EventArgs e)
        {
            base.OnSystemColorsChanged(e);
            if (list != null) ApplyColors();
        }

        private void ApplyColors()
        {
            bool high = SystemInformation.HighContrast;
            BackColor = list.BackColor = StitchGraphics.ListBackground(high, false);
            ForeColor = StitchGraphics.ListText(high, false, StitchPalette.Ink);
            subtitle.ForeColor = inputHint.ForeColor = empty.ForeColor = note.ForeColor =
                StitchGraphics.ListText(high, false, StitchPalette.TextMuted);
            wrongLabel.ForeColor = rightLabel.ForeColor = StitchGraphics.ListText(high, false, StitchPalette.TextSecondary);
            MessageText(message.Text, messageError);
            list.Invalidate();
        }

        private void DrawRule(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= store.Rules.Count) return;
            PhraseRule rule = store.Rules[e.Index];
            bool high = SystemInformation.HighContrast, selected = (e.State & DrawItemState.Selected) != 0;
            Rectangle row = e.Bounds;
            using (var fill = new SolidBrush(StitchGraphics.ListBackground(high, selected))) e.Graphics.FillRectangle(fill, row);
            if (!high && selected)
            {
                using (var accent = new SolidBrush(StitchPalette.Primary)) e.Graphics.FillRectangle(accent, row.X, row.Y, Px(3), row.Height);
                ControlPaint.DrawBorder(e.Graphics, row, StitchPalette.Primary, ButtonBorderStyle.Solid);
            }
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis |
                TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            bool hint = rule.Suggestion == null;
            int pad = Px(6), x = row.Left + Px(10), width = Math.Max(1, row.Width - Px(20));
            int chipHeight = bold.Height + Px(6);
            int textWidth = TextRenderer.MeasureText(e.Graphics, rule.Wrong, bold, new Size(int.MaxValue, int.MaxValue),
                flags & ~TextFormatFlags.EndEllipsis).Width;
            int chipWidth = Math.Min(width / 2, textWidth + 2 * pad);
            var chip = new Rectangle(x, row.Y + (row.Height - chipHeight) / 2, chipWidth, chipHeight);
            if (!hint && !high)
            {
                StitchGraphics.FillRoundedRect(e.Graphics, chip, Px(4), StitchPalette.PersonalChipFill);
                StitchGraphics.DrawRoundedRect(e.Graphics, chip, Px(4), StitchPalette.PersonalChipBorder);
            }
            Color chipText = StitchGraphics.ListText(high, selected, hint ? StitchPalette.PersonalBadgeInk : StitchPalette.PersonalChipInk);
            if (hint)
            {
                using (var path = StitchGraphics.RoundedRect(chip, Px(4)))
                using (var pen = new Pen(chipText) { DashStyle = DashStyle.Dash }) e.Graphics.DrawPath(pen, path);
            }
            TextRenderer.DrawText(e.Graphics, rule.Wrong, bold, new Rectangle(chip.X + pad, row.Y, Math.Max(1, chip.Width - 2 * pad), row.Height), chipText, flags);
            int tail = chip.Right + pad;
            TextRenderer.DrawText(e.Graphics, hint ? "chỉ nhắc" : "→ " + rule.Suggestion, hint ? small : bold,
                new Rectangle(tail, row.Y, Math.Max(1, x + width - tail), row.Height),
                StitchGraphics.ListText(high, selected, hint ? StitchPalette.TextMuted : StitchPalette.Ink), flags);
            e.DrawFocusRectangle();
        }

        protected override void Dispose(bool disposing)
        {
            Font pane = Font;
            base.Dispose(disposing);
            if (disposing) { pane.Dispose(); small.Dispose(); bold.Dispose(); heading.Dispose(); }
        }
    }
}
