using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using VietSpell.Probe;

internal static class WinFormsChecks
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        string directory = Path.Combine(Path.GetTempPath(), "VietSpell.WinForms-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(directory);
            CheckPane();
            CheckDetailHeading();
            CheckDialog(directory);
            CheckDpiAndHighContrast();
            if (args.Length != 0) RenderPreview(args.Single(), directory);
            Console.WriteLine("WinForms checks passed.");
        }
        finally { Directory.Delete(directory, true); }
    }

    private static void CheckPane()
    {
        using (var pane = CreatePane())
        {
            Layout(pane);
            Assert(!Descendants(pane).Any(c => c.AccessibilityObject.Role == AccessibleRole.ComboBox),
                "The unified pane still has a mode selector.");
            var hints = Field<CheckBox>(pane, "includeEditorialHints");
            var list = Field<ListBox>(pane, "list");
            var button = Field<Button>(pane, "readAgain");
            var summary = Field<Label>(pane, "summary");
            var breakdown = Field<Label>(pane, "summaryBreakdown");
            var options = Field<TableLayoutPanel>(pane, "options");
            Assert(hints.Checked && hints.Text == "Nhắc &nghĩa từ dễ dùng nhầm" && !hints.Visible,
                "Editorial hints must default on without expanding options.");
            Call(pane, "ToggleOptions");
            Assert(hints.Visible && hints.Parent == options && hints.Top < Field<CheckBox>(pane, "useColor").Top,
                "The hints checkbox is not the first option.");
            string status = Field<Label>(pane, "status").Text;
            hints.Checked = false;
            hints.Checked = true;
            Assert(Field<Label>(pane, "status").Text == status, "Changing the setting before scanning ran a scan.");

            Fill(pane, Sample().Take(2).ToList(), 0);
            Assert(summary.Text.Contains("(1 chính tả · 1 ngữ cảnh)") && !breakdown.Visible,
                "Legacy findings should keep the compact v5 summary.");
            Fill(pane, Sample(), 3);
            Assert(breakdown.Visible && breakdown.Text == "1 chính tả · 1 ngữ cảnh · 2 biên tập · 2 cá nhân",
                "Supplemental findings did not open the channel breakdown.");
            foreach (int width in new[] { 261, 320, 340 })
            {
                pane.Width = width;
                Layout(pane);
                Assert(RelativeTop(pane, summary) < RelativeTop(pane, button) &&
                    RelativeTop(pane, button) < RelativeTop(pane, list) &&
                    RelativeTop(pane, list) < RelativeTop(pane, hints),
                    "The compact pane has the wrong section order.");
                Assert(hints.Right <= options.ClientSize.Width && hints.Bottom <= options.ClientSize.Height,
                    "The hints checkbox was clipped at width " + width);
            }

            // With no Office host the rescan exits the inactive-window guard, but must invalidate old rows.
            hints.Checked = false;
            Assert(list.Items.Count == 0, "Turning hints off kept stale findings.");
            Fill(pane, Sample(), 3);
            Call(pane, "MarkStale");
            hints.Checked = true;
            Assert(list.Items.Count == 0 && list.Enabled, "Turning hints on did not invalidate the stale scan.");
        }
    }

    private static int RelativeTop(Control root, Control child)
    {
        int y = 0;
        for (; child != root; child = child.Parent) y += child.Top;
        return y;
    }

    private static void CheckDpiAndHighContrast()
    {
        int[] expected = { 420, 525, 630, 840 };
        int[] dpi = { 96, 120, 144, 192 };
        for (int i = 0; i < dpi.Length; ++i)
        {
            int Scale(int px) => StitchGraphics.ScalePixels(px, dpi[i]);
            Assert(Scale(420) == expected[i], "The dialog width is incorrect at " + dpi[i] + " DPI.");
            var frame = new Size(Scale(16), Scale(40));
            var desired = new Size(Scale(420), Scale(480));
            var work = new Size(800, 680);
            Size fitted = UserRulesDialog.ClampClient(desired, work, frame, Scale(8));
            Assert(fitted.Width + frame.Width + Scale(8) * 2 <= work.Width &&
                   fitted.Height + frame.Height + Scale(8) * 2 <= work.Height &&
                   fitted.Width <= desired.Width && fitted.Height <= desired.Height, "The dialog exceeds the available area.");
            if (i == 0) Assert(fitted == desired, "A dialog that fits should not be shrunk.");
            if (i == 3) Assert(fitted.Width < desired.Width && fitted.Height < desired.Height, "The dialog did not clamp at 200%.");
        }
        Assert(StitchGraphics.ListBackground(true, true) == SystemColors.Highlight &&
               StitchGraphics.ListText(true, true, StitchPalette.EditorialBadgeInk) == SystemColors.HighlightText &&
               StitchGraphics.ListBackground(true, false) == SystemColors.Window &&
               StitchGraphics.ListText(true, false, StitchPalette.PersonalBadgeInk) == SystemColors.WindowText,
            "High Contrast list rows still depend on the colored channel palette.");
    }

    private static void CheckDialog(string directory)
    {
        var store = new UserRulesStore(Path.Combine(directory, "user-rules.tsv"));
        using (var dialog = new UserRulesDialog(store, "  bộ  nghành  "))
        {
            TextBox[] inputs = Descendants(dialog).OfType<TextBox>().ToArray();
            Assert(inputs.Length == 2 && inputs.Any(input => input.Text == "bộ nghành"),
                "A valid Word selection was not normalized and prefilled.");
            Assert(inputs.All(input => input.MaxLength == 40 && !string.IsNullOrWhiteSpace(input.AccessibleName)),
                "Either input is unnamed or its text limit is missing.");
            Assert(dialog.CancelButton != null, "The dialog cannot be dismissed using Escape.");
        }
        Assert(!File.Exists(store.Path), "Opening the dialog created the rules file before a write.");
    }

    private static void CheckDetailHeading()
    {
        using (var pane = CreatePane())
        {
            var issues = Sample();
            issues.Add(IssueFrom("Đó là thời cơ chính mùi.", "thời cơ chính mùi", "thời cơ chín muồi", FindingChannel.Editorial));
            issues.Add(IssueFrom("Nhóm nghiênn cứu đã gặp nhau.", "nghiênn", "nghiên", FindingChannel.Spelling));
            Layout(pane);
            Fill(pane, issues, 0);
            var list = Field<ListBox>(pane, "list");
            var card = Field<Control>(pane, "detail");
            var heading = Field<TableLayoutPanel>(pane, "detailHeading");
            var suggestion = Field<Label>(pane, "suggestion");
            var location = Field<Label>(pane, "location");
            foreach (int index in new[] { 2, 4, 6 })
            {
                list.SelectedIndex = index;
                AssertHeading(true);
                list.SelectedIndex = 0;
                AssertHeading(false);
            }

            list.SelectedIndex = 7;
            AssertHeading(false);
            pane.Width = 261;
            AssertHeading(true);
            pane.Width = 340;
            AssertHeading(false);

            void AssertHeading(bool stacked)
            {
                Layout(pane);
                int span = stacked ? 2 : 1;
                Assert(card.Visible && heading.GetColumnSpan(suggestion) == span && heading.GetColumnSpan(location) == span &&
                    heading.GetColumn(location) == (stacked ? 0 : 1) && heading.GetRow(location) == (stacked ? 1 : 0) &&
                    (stacked ? suggestion.Bottom <= location.Top : suggestion.Right <= location.Left),
                    "Detail labels overlap or occupy the wrong cells for: " + suggestion.Text + " at " + pane.Width + " px.");
            }
        }
    }

    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static FieldInfo FindField(object owner, string name) => owner.GetType().GetField(name, Instance);
    private static T Field<T>(object owner, string name) => (T)FindField(owner, name).GetValue(owner);
    private static void Call(object owner, string name) => owner.GetType().GetMethod(name, Instance).Invoke(owner, null);
    private static WindowResults CreatePane() => new WindowResults(null, null, null, 0, new DocumentIgnoredWords())
        { Size = new Size(340, 950) };

    private static List<Issue> Sample() => new List<Issue>
    {
        IssueFrom("Em bổ xung tài liệu vào hồ sơ.", "xung", "sung", FindingChannel.Spelling, true),
        IssueFrom("Tâm trạng thật dực rỡ.", "dực", "rực", FindingChannel.Context, context: "dực rỡ → rực rỡ"),
        IssueFrom("Hội đồng sẽ sát nhập hai phòng.", "sát nhập", "sáp nhập", FindingChannel.Editorial),
        IssueFrom("Đây là yếu điểm của kế hoạch.", "yếu điểm", null, FindingChannel.Editorial,
            note: "“Yếu điểm” nghĩa gốc là điểm quan trọng; nếu ý là nhược điểm, cân nhắc dùng “điểm yếu”."),
        IssueFrom("Họ gửi bản nháp cho nhóm biên tập.", "bản nháp", "bản thảo", FindingChannel.Personal),
        IssueFrom("Đối chiếu số liệu rồi mới in.", "Đối chiếu", null, FindingChannel.Personal)
    };

    private static Issue IssueFrom(string text, string wrong, string suggestion, FindingChannel channel,
        bool inTable = false, string context = null, string note = null)
    {
        int start = text.IndexOf(wrong, StringComparison.Ordinal), end = start + wrong.Length;
        return new Issue(start, end, wrong, suggestion, context, inTable, IssueSnippet.From(text, start, end),
            channel, suggestion == null, note);
    }

    private static void Fill(WindowResults pane, List<Issue> issues, int selected)
    {
        var snapshot = typeof(SpellingResults).GetConstructors(Instance).Single().Invoke(
            new object[] { "", 0, 1, issues, 0, 0, true, true, null, 0, 0, null });
        FindField(pane, "snapshot").SetValue(pane, snapshot);
        FindField(pane, "scannedAt").SetValue(pane, new DateTime(2026, 12, 6, 14, 35, 0));
        var list = Field<ListBox>(pane, "list");
        list.Items.Clear();
        var row = typeof(WindowResults).GetNestedType("ResultRow", BindingFlags.NonPublic);
        for (int i = 0; i < issues.Count; ++i)
            list.Items.Add(Activator.CreateInstance(row, BindingFlags.Instance | BindingFlags.NonPublic, null,
                new object[] { i + 1, issues[i] }, null));
        Call(pane, "UpdateCount");
        list.SelectedIndex = selected;
        Layout(pane);
    }

    private static void Layout(Control control)
    {
        _ = control.Handle;
        control.PerformLayout();
        foreach (Control child in control.Controls)
            if (child.Visible) Layout(child);
    }

    private static void RenderPreview(string destination, string directory)
    {
        using (var pane = CreatePane())
        using (var image = new Bitmap(1180, 1035))
        using (var g = Graphics.FromImage(image))
        using (var title = new Font("Segoe UI", 12, FontStyle.Bold))
        using (var small = new Font("Segoe UI", 9))
        using (var ink = new SolidBrush(StitchPalette.Ink))
        {
            Assert(pane.DeviceDpi == 96, "The preview requires a 96 DPI host.");
            g.Clear(StitchPalette.HoverSurface);
            Layout(pane);
            Fill(pane, Sample(), 3);
            Tile(pane, "Kết quả quét", 18);
            Call(pane, "ToggleOptions");
            Layout(pane);
            Tile(pane, "Tùy chọn đang mở", 376);
            string path = Path.Combine(directory, "preview-rules.tsv");
            File.WriteAllLines(path, new[] { "bản nháp\tbản thảo\t", "đối chiếu\t\t" });
            using (var dialog = new UserRulesDialog(new UserRulesStore(path), null))
            {
                // Enable layout painting without showing a window or touching the desktop session.
                typeof(Control).GetMethod("SetState", Instance).Invoke(dialog, new object[] { 2, true });
                Layout(dialog);
                Field<ListBox>(dialog, "list").SelectedIndex = 0;
                Layout(dialog);
                Tile(dialog, "Từ hay sai của tôi", 734);
            }
            g.DrawString("VietSpell v6 · WinForms 96 DPI · dữ liệu minh họa · kết xuất ngoài Word", small, ink, 18, 1005);
            image.Save(destination, ImageFormat.Png);

            void Tile(Control control, string heading, int x)
            {
                g.DrawString(heading, title, ink, x, 16);
                using (var bitmap = new Bitmap(control.Width, control.Height))
                {
                    control.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                    g.DrawImageUnscaled(bitmap, x, 44);
                }
            }
        }
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control descendant in Descendants(child)) yield return descendant;
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
