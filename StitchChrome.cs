using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace VietSpell.Probe
{
    internal static class StitchPalette
    {
        internal static readonly Color Primary = Color.FromArgb(15, 108, 189);          // #0F6CBD
        internal static readonly Color PrimaryHover = Color.FromArgb(17, 94, 163);      // #115EA3
        internal static readonly Color PrimaryPressed = Color.FromArgb(14, 79, 138);    // #0E4F8A
        internal static readonly Color Ink = Color.FromArgb(17, 24, 39);                // #111827
        internal static readonly Color TextSecondary = Color.FromArgb(71, 85, 105);     // #475569
        internal static readonly Color TextMuted = Color.FromArgb(100, 116, 139);       // #64748B
        internal static readonly Color Border = Color.FromArgb(203, 213, 225);          // #CBD5E1
        internal static readonly Color BorderSubtle = Color.FromArgb(226, 232, 240);    // #E2E8F0
        internal static readonly Color RowDivider = Color.FromArgb(236, 239, 243);      // #ECEFF3
        internal static readonly Color Surface = Color.White;
        internal static readonly Color SurfaceSubtle = Color.FromArgb(248, 250, 252);   // #F8FAFC
        internal static readonly Color HoverSurface = Color.FromArgb(241, 245, 249);    // #F1F5F9
        internal static readonly Color PressedSurface = Color.FromArgb(226, 232, 240);  // #E2E8F0
        internal static readonly Color SelectedFill = Color.FromArgb(239, 246, 255);    // #EFF6FF

        internal static readonly Color ScopeFill = Color.FromArgb(255, 235, 214);       // #FFEBD6
        internal static readonly Color ScopeBorder = Color.FromArgb(243, 198, 151);     // #F3C697
        internal static readonly Color ScopeIcon = Color.FromArgb(154, 91, 19);         // #9A5B13

        internal static readonly Color StaleFill = Color.FromArgb(254, 243, 199);       // #FEF3C7
        internal static readonly Color StaleBorder = Color.FromArgb(217, 119, 6);       // #D97706
        internal static readonly Color StaleIcon = Color.FromArgb(180, 83, 9);          // #B45309

        internal static readonly Color SpellingChipFill = Color.FromArgb(255, 226, 194);// #FFE2C2
        internal static readonly Color SpellingChipInk = Color.FromArgb(17, 24, 39);    // #111827

        internal static readonly Color ContextChipFill = Color.FromArgb(237, 233, 254); // #EDE9FE
        internal static readonly Color ContextChipBorder = Color.FromArgb(196, 181, 253);// #C4B5FD
        internal static readonly Color ContextChipInk = Color.FromArgb(91, 33, 182);    // #5B21B6

        internal static readonly Color ContextBadgeFill = Color.FromArgb(245, 243, 255);// #F5F3FF
        internal static readonly Color ContextBadgeBorder = Color.FromArgb(221, 214, 254);// #DDD6FE
        internal static readonly Color ContextBadgeInk = Color.FromArgb(109, 40, 217);  // #6D28D9

        internal static readonly Color EditorialBadgeFill = Color.FromArgb(240, 253, 250);
        internal static readonly Color EditorialBadgeBorder = Color.FromArgb(153, 246, 228);
        internal static readonly Color EditorialBadgeInk = Color.FromArgb(15, 118, 110);
        internal static readonly Color EditorialChipFill = Color.FromArgb(204, 251, 241);
        internal static readonly Color EditorialChipBorder = Color.FromArgb(94, 234, 212);
        internal static readonly Color EditorialChipInk = Color.FromArgb(17, 94, 89);
        internal static readonly Color PersonalBadgeFill = Color.FromArgb(255, 241, 242);
        internal static readonly Color PersonalBadgeBorder = Color.FromArgb(254, 205, 211);
        internal static readonly Color PersonalBadgeInk = Color.FromArgb(190, 18, 60);
        internal static readonly Color PersonalChipFill = Color.FromArgb(255, 228, 230);
        internal static readonly Color PersonalChipBorder = Color.FromArgb(253, 164, 175);
        internal static readonly Color PersonalChipInk = Color.FromArgb(159, 18, 57);

        internal static readonly Color TableBadgeFill = Color.FromArgb(241, 245, 249);  // #F1F5F9
        internal static readonly Color TableBadgeBorder = Color.FromArgb(203, 213, 225);// #CBD5E1
        internal static readonly Color TableBadgeInk = Color.FromArgb(51, 65, 85);      // #334155
    }

    internal static class StitchGraphics
    {
        internal static GraphicsPath RoundedRect(RectangleF rect, float radius)
        {
            var path = new GraphicsPath();
            float r = Math.Max(0f, Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2f));
            if (r <= 0.1f)
            {
                path.AddRectangle(rect);
                return path;
            }
            float d = r * 2f;
            path.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        internal static void FillRoundedRect(Graphics g, RectangleF rect, float radius, Color fill)
        {
            if (rect.Width <= 0f || rect.Height <= 0f)
                return;
            using (var path = RoundedRect(rect, radius))
            using (var brush = new SolidBrush(fill))
                g.FillPath(brush, path);
        }

        internal static void DrawRoundedRect(Graphics g, RectangleF rect, float radius, Color stroke, float width = 1f)
        {
            if (rect.Width <= 0f || rect.Height <= 0f)
                return;
            using (var path = RoundedRect(rect, radius))
            using (var pen = new Pen(stroke, width))
                g.DrawPath(pen, path);
        }

        internal static int ScalePixels(int pixels, int dpi) => (pixels * dpi + 48) / 96;

        internal static Color ListBackground(bool contrast, bool selected) => contrast
            ? (selected ? SystemColors.Highlight : SystemColors.Window)
            : (selected ? StitchPalette.SelectedFill : StitchPalette.Surface);

        internal static Color ListText(bool contrast, bool selected, Color ink) => contrast
            ? (selected ? SystemColors.HighlightText : SystemColors.WindowText) : ink;

        internal static void DrawLogoIcon(Graphics g, RectangleF box, Color color)
        {
            float w = box.Width;
            float h = box.Height;
            float stroke = Math.Max(1.6f, w * 0.105f);
            using (var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                // Geometric "A" in upper-left
                var apex = new PointF(box.X + w * 0.34f, box.Y + h * 0.12f);
                var leftFoot = new PointF(box.X + w * 0.10f, box.Y + h * 0.74f);
                var rightFoot = new PointF(box.X + w * 0.56f, box.Y + h * 0.74f);
                g.DrawLine(pen, leftFoot, apex);
                g.DrawLine(pen, apex, rightFoot);
                g.DrawLine(pen, box.X + w * 0.18f, box.Y + h * 0.54f, box.X + w * 0.48f, box.Y + h * 0.54f);

                // Crisp checkmark in lower-right
                var c1 = new PointF(box.X + w * 0.48f, box.Y + h * 0.72f);
                var c2 = new PointF(box.X + w * 0.64f, box.Y + h * 0.88f);
                var c3 = new PointF(box.X + w * 0.92f, box.Y + h * 0.56f);
                g.DrawLines(pen, new[] { c1, c2, c3 });
            }
        }

        internal static void DrawGearIcon(Graphics g, RectangleF box, Color color)
        {
            float cx = box.X + box.Width / 2f;
            float cy = box.Y + box.Height / 2f;
            float rOuter = Math.Min(box.Width, box.Height) * 0.45f;
            float rRing = rOuter * 0.73f;
            float rInner = rOuter * 0.34f;
            float stroke = Math.Max(1.4f, rOuter * 0.19f);

            using (var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawEllipse(pen, cx - rRing, cy - rRing, rRing * 2f, rRing * 2f);
                g.DrawEllipse(pen, cx - rInner, cy - rInner, rInner * 2f, rInner * 2f);
                for (int i = 0; i < 8; ++i)
                {
                    double angle = i * Math.PI / 4.0;
                    float cos = (float)Math.Cos(angle);
                    float sin = (float)Math.Sin(angle);
                    g.DrawLine(pen,
                        cx + cos * (rRing - stroke * 0.1f), cy + sin * (rRing - stroke * 0.1f),
                        cx + cos * rOuter, cy + sin * rOuter);
                }
            }
        }

        internal static void DrawWarningIcon(Graphics g, RectangleF box, Color color)
        {
            float w = box.Width;
            float h = box.Height;
            float stroke = Math.Max(1.4f, w * 0.095f);
            var top = new PointF(box.X + w * 0.50f, box.Y + h * 0.10f);
            var right = new PointF(box.X + w * 0.92f, box.Y + h * 0.88f);
            var left = new PointF(box.X + w * 0.08f, box.Y + h * 0.88f);

            using (var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.DrawPolygon(pen, new[] { top, right, left });
                g.DrawLine(pen, box.X + w * 0.50f, box.Y + h * 0.38f, box.X + w * 0.50f, box.Y + h * 0.62f);
            }
            float dot = Math.Max(1.7f, w * 0.115f);
            using (var brush = new SolidBrush(color))
                g.FillEllipse(brush, box.X + w * 0.50f - dot / 2f, box.Y + h * 0.72f - dot / 2f, dot, dot);
        }

        internal static void DrawTableIcon(Graphics g, RectangleF box, Color color)
        {
            float stroke = Math.Max(1.0f, box.Width * 0.09f);
            using (var pen = new Pen(color, stroke))
            using (var path = RoundedRect(box, Math.Max(1.2f, box.Width * 0.14f)))
            {
                g.DrawPath(pen, path);
                float headerY = box.Y + box.Height * 0.36f;
                float midX = box.X + box.Width * 0.50f;
                g.DrawLine(pen, box.X, headerY, box.Right, headerY);
                g.DrawLine(pen, midX, headerY, midX, box.Bottom);
            }
        }

        internal static void DrawArrowTriangle(Graphics g, RectangleF box, Color color, bool right)
        {
            PointF[] pts = right
                ? new[]
                {
                    new PointF(box.X + box.Width * 0.22f, box.Y + box.Height * 0.14f),
                    new PointF(box.X + box.Width * 0.84f, box.Y + box.Height * 0.50f),
                    new PointF(box.X + box.Width * 0.22f, box.Y + box.Height * 0.86f)
                }
                : new[]
                {
                    new PointF(box.X + box.Width * 0.78f, box.Y + box.Height * 0.14f),
                    new PointF(box.X + box.Width * 0.16f, box.Y + box.Height * 0.50f),
                    new PointF(box.X + box.Width * 0.78f, box.Y + box.Height * 0.86f)
                };
            using (var brush = new SolidBrush(color))
                g.FillPolygon(brush, pts);
        }
    }

    internal enum StitchButtonKind
    {
        Primary,
        Secondary,
        Ghost,
        IconGear
    }

    internal enum StitchButtonGlyph
    {
        None,
        LeftArrow,
        RightArrow
    }

    internal sealed class StitchButton : Button
    {
        private bool hovered;
        private bool pressed;

        internal StitchButton(StitchButtonKind kind, StitchButtonGlyph glyph = StitchButtonGlyph.None)
        {
            Kind = kind;
            Glyph = glyph;
            if (kind == StitchButtonKind.IconGear)
            {
                AutoSize = false;
                Size = new Size(28, 28);
            }
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand;
        }

        internal StitchButtonKind Kind { get; }
        internal StitchButtonGlyph Glyph { get; }

        private int ScalePx(int px) => Math.Max(1, (px * DeviceDpi + 48) / 96);

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left) { pressed = true; Invalidate(); }
            base.OnMouseDown(mevent);
        }
        protected override void OnMouseUp(MouseEventArgs mevent) { pressed = false; Invalidate(); base.OnMouseUp(mevent); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        public override Size GetPreferredSize(Size proposedSize)
        {
            if (Kind == StitchButtonKind.IconGear)
            {
                int side = ScalePx(28);
                return new Size(side, side);
            }
            TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            Size text = TextRenderer.MeasureText(Text ?? "", Font, Size.Empty, flags);
            int glyphExtra = Glyph == StitchButtonGlyph.None ? 0 : ScalePx(14);
            int padX = Kind == StitchButtonKind.Ghost ? ScalePx(18) : ScalePx(22);
            int padY = ScalePx(12);
            return new Size(Math.Max(MinimumSize.Width, text.Width + glyphExtra + padX),
                Math.Max(MinimumSize.Height, text.Height + padY));
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color parentBg = Parent != null ? Parent.BackColor : SystemColors.Window;
            using (var clear = new SolidBrush(parentBg))
                g.FillRectangle(clear, ClientRectangle);

            bool contrast = SystemInformation.HighContrast;
            float radius = ScalePx(Kind == StitchButtonKind.Primary ? 6 : 5);
            var bounds = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1.5f), Math.Max(1f, Height - 1.5f));

            Color fill, border, fore;
            bool drawBorder = false;

            if (contrast)
            {
                fill = Kind == StitchButtonKind.Primary
                    ? (Enabled ? SystemColors.Highlight : SystemColors.Control)
                    : SystemColors.Window;
                fore = !Enabled ? SystemColors.GrayText
                    : Kind == StitchButtonKind.Primary ? SystemColors.HighlightText : SystemColors.WindowText;
                border = Enabled ? SystemColors.WindowText : SystemColors.GrayText;
                drawBorder = Kind != StitchButtonKind.Ghost || hovered || Focused;
            }
            else if (Kind == StitchButtonKind.Primary)
            {
                fill = !Enabled ? StitchPalette.Border
                    : pressed ? StitchPalette.PrimaryPressed
                    : hovered ? StitchPalette.PrimaryHover : StitchPalette.Primary;
                fore = Enabled ? Color.White : StitchPalette.TextMuted;
                border = fill;
            }
            else if (Kind == StitchButtonKind.Secondary)
            {
                fill = !Enabled ? StitchPalette.SurfaceSubtle
                    : pressed ? StitchPalette.PressedSurface
                    : hovered ? StitchPalette.HoverSurface : StitchPalette.Surface;
                border = !Enabled ? StitchPalette.BorderSubtle
                    : hovered ? StitchPalette.TextMuted : StitchPalette.Border;
                fore = Enabled ? StitchPalette.Ink : StitchPalette.TextMuted;
                drawBorder = true;
            }
            else
            {
                // Ghost or IconGear
                fill = !Enabled ? parentBg
                    : pressed ? StitchPalette.PressedSurface
                    : hovered ? StitchPalette.HoverSurface : parentBg;
                border = Focused ? StitchPalette.Primary : StitchPalette.Border;
                fore = !Enabled ? StitchPalette.TextMuted
                    : Kind == StitchButtonKind.IconGear ? StitchPalette.TextSecondary : StitchPalette.Ink;
                drawBorder = Focused;
            }

            if (fill != parentBg)
                StitchGraphics.FillRoundedRect(g, bounds, radius, fill);
            if (drawBorder)
                StitchGraphics.DrawRoundedRect(g, bounds, radius, border, 1f);

            if (Kind == StitchButtonKind.IconGear)
            {
                float iconSize = ScalePx(17);
                var iconRect = new RectangleF((Width - iconSize) / 2f, (Height - iconSize) / 2f, iconSize, iconSize);
                StitchGraphics.DrawGearIcon(g, iconRect, fore);
            }
            else
            {
                DrawLabelAndGlyph(g, fore);
            }

            if (ShowFocusCues && Focused)
            {
                var focusRect = RectangleF.Inflate(bounds, -2f, -2f);
                Color ring = contrast ? SystemColors.HighlightText
                    : Kind == StitchButtonKind.Primary ? Color.White : StitchPalette.Primary;
                using (var pen = new Pen(ring, 1f) { DashStyle = DashStyle.Dot })
                using (var path = StitchGraphics.RoundedRect(focusRect, Math.Max(1f, radius - 1.5f)))
                    g.DrawPath(pen, path);
            }
        }

        private void DrawLabelAndGlyph(Graphics g, Color fore)
        {
            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            if (!ShowKeyboardCues)
                flags |= TextFormatFlags.HidePrefix;

            string caption = Text ?? "";
            Size textSize = TextRenderer.MeasureText(g, caption, Font, Size.Empty, flags);
            int iconSize = ScalePx(9);
            int gap = ScalePx(5);
            int totalWidth = textSize.Width + (Glyph == StitchButtonGlyph.None ? 0 : iconSize + gap);
            int startX = Math.Max(ScalePx(4), (Width - totalWidth) / 2);

            if (Glyph == StitchButtonGlyph.LeftArrow)
            {
                var iconBox = new RectangleF(startX, (Height - iconSize) / 2f, iconSize, iconSize);
                StitchGraphics.DrawArrowTriangle(g, iconBox, fore, false);
                startX += iconSize + gap;
            }

            int availW = Math.Max(1, Width - startX - (Glyph == StitchButtonGlyph.RightArrow ? iconSize + gap + ScalePx(4) : ScalePx(4)));
            var textRect = new Rectangle(startX, 0, Math.Min(textSize.Width + 2, availW), Height);
            TextRenderer.DrawText(g, caption, Font, textRect, fore, flags | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

            if (Glyph == StitchButtonGlyph.RightArrow)
            {
                float iconX = Math.Min(Width - iconSize - ScalePx(4), textRect.Right + gap - 1);
                var iconBox = new RectangleF(iconX, (Height - iconSize) / 2f, iconSize, iconSize);
                StitchGraphics.DrawArrowTriangle(g, iconBox, fore, true);
            }
        }
    }

    internal sealed class StitchBanner : Panel
    {
        private readonly Label label;
        private readonly bool isStale;

        internal StitchBanner(bool stale, string initialText = "")
        {
            isStale = stale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Dock = DockStyle.Top;
            BackColor = Color.Transparent;

            label = new Label
            {
                AutoSize = true,
                Text = initialText,
                UseMnemonic = false,
                BackColor = Color.Transparent,
                Margin = Padding.Empty
            };
            Controls.Add(label);
            ApplyColors();
            UpdatePadding();
        }

        private void ApplyColors()
        {
            label.ForeColor = SystemInformation.HighContrast ? SystemColors.InfoText : StitchPalette.Ink;
        }

        protected override void OnSystemColorsChanged(EventArgs e)
        {
            base.OnSystemColorsChanged(e);
            ApplyColors();
            Invalidate();
        }

        internal string BannerText
        {
            get => label.Text;
            set
            {
                label.Text = value;
                AccessibleName = value;
                Invalidate();
            }
        }

        internal void SetTextWidth(int outerWidth)
        {
            UpdatePadding();
            int inner = Math.Max(40, outerWidth - Padding.Horizontal);
            label.MaximumSize = new Size(inner, 0);
            label.Location = new Point(Padding.Left, Padding.Top);
        }

        private int ScalePx(int px) => Math.Max(1, (px * DeviceDpi + 48) / 96);

        private void UpdatePadding()
        {
            int padV = ScalePx(9);
            int padR = ScalePx(10);
            int padL = ScalePx(34);
            if (Padding.Left != padL || Padding.Top != padV)
                Padding = new Padding(padL, padV, padR, padV);
            label.Location = new Point(padL, padV);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            label.Font = Font;
            UpdatePadding();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color parentBg = Parent != null ? Parent.BackColor : SystemColors.Window;
            using (var clear = new SolidBrush(parentBg))
                g.FillRectangle(clear, ClientRectangle);

            bool contrast = SystemInformation.HighContrast;
            Color fill = contrast ? SystemColors.Info : (isStale ? StitchPalette.StaleFill : StitchPalette.ScopeFill);
            Color border = contrast ? SystemColors.InfoText : (isStale ? StitchPalette.StaleBorder : StitchPalette.ScopeBorder);
            Color iconColor = contrast ? SystemColors.InfoText : (isStale ? StitchPalette.StaleIcon : StitchPalette.ScopeIcon);

            var rect = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1.5f), Math.Max(1f, Height - 1.5f));
            StitchGraphics.FillRoundedRect(g, rect, ScalePx(6), fill);
            StitchGraphics.DrawRoundedRect(g, rect, ScalePx(6), border, 1f);

            float iconSize = ScalePx(16);
            float iconX = ScalePx(10);
            float iconY = ScalePx(10);
            StitchGraphics.DrawWarningIcon(g, new RectangleF(iconX, iconY, iconSize, iconSize), iconColor);
        }
    }

    internal sealed class StitchCardPanel : Panel
    {
        internal StitchCardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Dock = DockStyle.Top;
            BackColor = SystemColors.Window;
        }

        internal Color CardFill => SystemInformation.HighContrast ? SystemColors.Window : StitchPalette.SurfaceSubtle;

        private int ScalePx(int px) => Math.Max(1, (px * DeviceDpi + 48) / 96);

        protected override void OnSystemColorsChanged(EventArgs e)
        {
            base.OnSystemColorsChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color parentBg = Parent != null ? Parent.BackColor : SystemColors.Window;
            using (var clear = new SolidBrush(parentBg))
                g.FillRectangle(clear, ClientRectangle);

            bool contrast = SystemInformation.HighContrast;
            Color border = contrast ? SystemColors.WindowText : StitchPalette.BorderSubtle;
            var rect = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1.5f), Math.Max(1f, Height - 1.5f));
            StitchGraphics.FillRoundedRect(g, rect, ScalePx(6), CardFill);
            StitchGraphics.DrawRoundedRect(g, rect, ScalePx(6), border, 1f);
        }
    }

    internal sealed class StitchRoundedHost : Panel
    {
        internal StitchRoundedHost(Control child)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Dock = DockStyle.Fill;
            BackColor = SystemColors.Window;
            Padding = new Padding(2);
            Controls.Add(child);
        }

        private int ScalePx(int px) => Math.Max(1, (px * DeviceDpi + 48) / 96);

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color parentBg = Parent != null ? Parent.BackColor : SystemColors.Window;
            using (var clear = new SolidBrush(parentBg))
                g.FillRectangle(clear, ClientRectangle);

            bool contrast = SystemInformation.HighContrast;
            Color fill = contrast ? SystemColors.Window : StitchPalette.Surface;
            Color border = contrast ? SystemColors.WindowText : StitchPalette.Border;
            var rect = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1.5f), Math.Max(1f, Height - 1.5f));
            StitchGraphics.FillRoundedRect(g, rect, ScalePx(6), fill);
            StitchGraphics.DrawRoundedRect(g, rect, ScalePx(6), border, 1f);
        }
    }

    internal sealed class StitchLogoMark : Control
    {
        internal StitchLogoMark()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            TabStop = false;
            Size = new Size(22, 22);
        }

        private int ScalePx(int px) => Math.Max(1, (px * DeviceDpi + 48) / 96);

        public override Size GetPreferredSize(Size proposedSize)
        {
            int s = ScalePx(22);
            return new Size(s, s);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            Color color = SystemInformation.HighContrast ? SystemColors.Highlight : StitchPalette.Primary;
            int pad = ScalePx(1);
            StitchGraphics.DrawLogoIcon(g, new RectangleF(pad, pad, Width - 2 * pad, Height - 2 * pad), color);
        }
    }
}
