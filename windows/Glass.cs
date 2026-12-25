using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SizeSwitch
{
    static class Theme
    {
        public static readonly Color Text = Color.FromArgb(245, 243, 252), Dim = Color.FromArgb(200, 196, 220), Accent = Color.FromArgb(139, 92, 246), Accent2 = Color.FromArgb(109, 74, 236),
            Good = Color.FromArgb(134, 239, 160), Bad = Color.FromArgb(255, 160, 150), FieldBack = Color.FromArgb(31, 29, 58);
        public static readonly Font Body = new Font("Segoe UI", 10f), Bold = new Font("Segoe UI Semibold", 10f), Small = new Font("Segoe UI", 9f), Mid = new Font("Segoe UI", 14f), Big = new Font("Segoe UI Semibold", 24f);
        /// <summary>1.0 at 100% Windows display scaling, 1.5 at 150%.</summary>
        public static float Dpi = 1;
        public static int S(float v) => (int)Math.Round(v * Dpi);

        public static FlatButton Btn(string text, bool primary = false) => new FlatButton { Text = text, Primary = primary, Font = primary ? Bold : Body, Margin = new Padding(0, 4, 8, 4) };
        public static GlassLabel Lbl(string text, Color? c = null, Font f = null) => new GlassLabel { Text = text, ForeColor = c ?? Text, Font = f ?? Body, AutoSize = true, Margin = new Padding(0, 4, 8, 4), UseMnemonic = false };
        public static TextBox Box() => new TextBox { BackColor = FieldBack, ForeColor = Text, BorderStyle = BorderStyle.None, Font = Body };
        public static Switch Check(string text, bool on) => new Switch { Text = text, Checked = on, AutoSize = true, ForeColor = Text, Font = Body, Margin = new Padding(0, 4, 8, 4) };
        public static Flow Row(params Control[] c)
        {
            var p = new Flow { Margin = new Padding(0) };
            foreach (var x in c) x.Anchor = (x.Tag as string) == "low" || x.Anchor == AnchorStyles.Bottom ? AnchorStyles.Bottom : AnchorStyles.Left;
            p.Controls.AddRange(c); return p;
        }
        /// <summary>A text box in a rounded field, with an optional unit inside it and caption above it.</summary>
        public static Control Field(TextBox box, int width, string unit = null, string caption = null)
        {
            var f = new Frame(box, width, 36, 12) { Unit = unit };
            if (caption == null) return f;
            var col = new Flow { FlowDirection = FlowDirection.TopDown, Margin = new Padding(0, 0, 8, 2) };
            f.Margin = new Padding(0, 2, 0, 4);
            var l = Lbl(caption, Dim, Small); l.Margin = new Padding(0); col.Controls.AddRange(new Control[] { l, f });
            return col;
        }
        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
        public static Color A(int alpha, Color c) => Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c);
        public static LinearGradientBrush Down(RectangleF r, Color top, Color bottom) => new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, Math.Max(1, r.Width), r.Height + 2), top, bottom, 90f);
    }

    /// <summary>The gradient and panels behind everything. Each control repaints its own slice, so nothing flickers.</summary>
    static class Backdrop
    {
        static Bitmap image;
        public static int Header = 104, Footer = 76;

        public static void Build(System.Drawing.Size size)
        {
            image?.Dispose(); image = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            float w = size.Width, h = size.Height, k = Theme.Dpi;
            Mesh(image);
            using (var g = Graphics.FromImage(image))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Bar(g, new RectangleF(0, 0, w, Header * k), true);
                Bar(g, new RectangleF(0, h - Footer * k, w, Footer * k), false);

                var card = new RectangleF(12 * k, (Header + 62) * k, w - 24 * k, h - (Header + 62 + Footer + 10) * k);
                using (var p = Theme.Round(card, 12 * k))
                {
                    using (var b = new SolidBrush(Color.FromArgb(105, 14, 12, 30))) g.FillPath(b, p);
                    using (var pen = new Pen(Color.FromArgb(38, 255, 255, 255), k)) g.DrawPath(pen, p);
                }
            }
        }
        // Soft color blobs: x, y and spread as fractions of the window, then how far to pull toward the color.
        static readonly float[][] Blobs =
        {
            new[] { .05f, .00f, .55f, .42f,  112, 60, 235, .85f },
            new[] { 1.05f, .22f, .45f, .34f,  46, 74, 214, .70f },
            new[] { .10f, .72f, .42f, .30f,  54, 34, 150, .60f },
            new[] { .95f, 1.02f, .55f, .30f,  190, 62, 150, .55f },
        };
        /// <summary>A smooth mesh gradient. Worked out per pixel with a touch of noise, so dark areas don't show bands.</summary>
        static void Mesh(Bitmap bmp)
        {
            int w = bmp.Width, h = bmp.Height, n = Blobs.Length;
            var fx = new float[n][]; var fy = new float[n][];
            for (var i = 0; i < n; i++)
            {
                var b = Blobs[i]; fx[i] = new float[w]; fy[i] = new float[h];
                for (var x = 0; x < w; x++) { var d = (x / (float)w - b[0]) / b[2]; fx[i][x] = (float)Math.Exp(-d * d) * b[7]; }
                for (var y = 0; y < h; y++) { var d = (y / (float)h - b[1]) / b[3]; fy[i][y] = (float)Math.Exp(-d * d); }
            }
            var px = new int[w * h]; var seed = 12345u;
            for (int y = 0, at = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    float r = 14, g = 13, l = 30;
                    for (var i = 0; i < n; i++) { var a = fx[i][x] * fy[i][y]; var b = Blobs[i]; r += (b[4] - r) * a; g += (b[5] - g) * a; l += (b[6] - l) * a; }
                    seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                    var z = (seed & 255) / 255f;
                    px[at++] = unchecked((int)0xFF000000) | (int)(r + z) << 16 | (int)(g + z) << 8 | (int)(l + z);
                }
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            Marshal.Copy(px, 0, data.Scan0, px.Length); bmp.UnlockBits(data);
        }
        static void Bar(Graphics g, RectangleF r, bool top)
        {
            var old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.None; // Keeps the straight edges crisp.
            r = Rectangle.Round(r);
            using (var b = new SolidBrush(Color.FromArgb(70, 12, 10, 28))) g.FillRectangle(b, r);
            using (var b = new SolidBrush(Color.FromArgb(38, 255, 255, 255))) g.FillRectangle(b, r.X, top ? r.Bottom - 1 : r.Y, r.Width, 1);
            g.SmoothingMode = old;
        }

        public static void Paint(Graphics g, Control c)
        {
            if (image == null) return;
            int x = 0, y = 0; var p = c;
            for (; p != null && !(p is Form); p = p.Parent) { x += p.Left; y += p.Top; }
            if (p is Prompt) { g.Clear(p.BackColor); return; }
            g.DrawImage(image, new Rectangle(0, 0, c.Width, c.Height), new Rectangle(x, y, c.Width, c.Height), GraphicsUnit.Pixel);
        }
    }

    class Flow : FlowLayoutPanel
    {
        public Flow() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; WrapContents = false; Margin = new Padding(0); }
        protected override void OnPaintBackground(PaintEventArgs e) => Backdrop.Paint(e.Graphics, this);
    }

    class GlassLabel : Label
    {
        public GlassLabel() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); }
        protected override void OnPaintBackground(PaintEventArgs e) => Backdrop.Paint(e.Graphics, this);
        protected override void OnPaint(PaintEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak);
        }
    }

    /// <summary>Rounded tag with a colored dot that shows the connection state. Keeps its right edge in place.</summary>
    class StatusPill : Control
    {
        public StatusPill() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); SetStyle(ControlStyles.Selectable, false); Font = Theme.Small; }
        public void Set(string text, Color dot, int right, int top)
        {
            Text = text; ForeColor = dot; var w = TextRenderer.MeasureText(text, Font, System.Drawing.Size.Empty, TextFormatFlags.NoPrefix).Width + Theme.S(38);
            SetBounds(right - w, top, w, Theme.S(28)); Invalidate();
        }
        protected override void OnPaintBackground(PaintEventArgs e) => Backdrop.Paint(e.Graphics, this);
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; var k = Theme.Dpi;
            using (var p = Theme.Round(new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f), Height / 2f))
            {
                using (var b = new SolidBrush(Color.FromArgb(30, 255, 255, 255))) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(44, 255, 255, 255), 1)) g.DrawPath(pen, p);
            }
            float d = 8 * k, y = (Height - d) / 2 - .5f, x = 12 * k;
            using (var b = new SolidBrush(Theme.A(60, ForeColor))) g.FillEllipse(b, x - 3 * k, y - 3 * k, d + 6 * k, d + 6 * k);
            using (var b = new SolidBrush(ForeColor)) g.FillEllipse(b, x, y, d, d);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Theme.S(27), 0, Width - Theme.S(27), Height), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>Fades a hover glow in and out.</summary>
    class Fade
    {
        readonly Control c; readonly Timer t = new Timer { Interval = 16 }; float goal;
        public float Value;
        public Fade(Control c) { this.c = c; t.Tick += (s, e) => { Value += Math.Sign(goal - Value) * .12f; if (Math.Abs(goal - Value) < .13f) { Value = goal; t.Stop(); } c.Invalidate(); }; c.Disposed += (s, e) => t.Dispose(); }
        public void To(float v) { goal = v; t.Start(); }
    }

    class FlatButton : Button
    {
        readonly Fade hover; bool down, primary;
        /// <summary>Fixed width in unscaled pixels, or 0 to fit the text.</summary>
        public int Fixed;
        public int Tall = 36;
        /// <summary>Tabs have no outline until they're selected.</summary>
        public bool Tab;
        public bool Primary { get => primary; set { primary = value; Invalidate(); } }
        public FlatButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            hover = new Fade(this); AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; ForeColor = Theme.Text; UseMnemonic = false; Cursor = Cursors.Hand;
        }
        public override System.Drawing.Size GetPreferredSize(System.Drawing.Size p) =>
            new System.Drawing.Size(Fixed > 0 ? Theme.S(Fixed) : TextRenderer.MeasureText(Text, Font, System.Drawing.Size.Empty, TextFormatFlags.NoPrefix).Width + Theme.S(24), Theme.S(Tall));
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover.To(1); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); down = false; hover.To(0); }
        protected override void OnMouseDown(MouseEventArgs e) { down = e.Button == MouseButtons.Left; base.OnMouseDown(e); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); Invalidate(); }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Backdrop.Paint(g, this);
            // Before smoothing is turned on: smoothed straight edges are half-covered and show up as faint lines.
            if (Tab) using (var b = new SolidBrush(Segments.Track)) g.FillRectangle(b, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = Theme.Dpi, hv = down ? .4f : hover.Value;
            var r = new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f);
            using (var p = Theme.Round(r, 8 * k))
            {
                if (primary)
                    using (var b = new LinearGradientBrush(new RectangleF(-1, -1, Width + 2, Height + 2), Mix(Theme.Accent, Color.White, .16f * hv), Mix(Theme.Accent2, Color.White, .16f * hv), 25f)) g.FillPath(b, p);
                else
                {
                    using (var b = new SolidBrush(Color.FromArgb((int)((Tab ? 0 : 26) + 30 * hv), 255, 255, 255))) g.FillPath(b, p);
                    if (!Tab) using (var pen = new Pen(Color.FromArgb((int)(34 + 40 * hv), 255, 255, 255), 1)) g.DrawPath(pen, p);
                }
                if (Focused && ShowFocusCues) using (var pen = new Pen(Color.FromArgb(220, 255, 255, 255), 1.5f * k)) g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, Tab && !primary ? Theme.Dim : ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
        static Color Mix(Color a, Color b, float t) => Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    /// <summary>The rounded track that holds the two tabs.</summary>
    class Segments : Flow
    {
        public static readonly Color Track = Color.FromArgb(120, 10, 8, 30);
        public Segments(params FlatButton[] tabs)
        {
            Padding = new Padding(Theme.S(4)); 
            foreach (var t in tabs) { t.Tab = true; t.Margin = new Padding(0); }
            Controls.AddRange(tabs);
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e); var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Theme.Round(new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f), 11 * Theme.Dpi))
            {
                using (var b = new SolidBrush(Track)) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(38, 255, 255, 255), 1)) g.DrawPath(pen, p);
            }
        }
    }

    /// <summary>A check box drawn as a sliding switch.</summary>
    class Switch : CheckBox
    {
        readonly Fade slide;
        public Switch() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); slide = new Fade(this); Cursor = Cursors.Hand; }
        public override System.Drawing.Size GetPreferredSize(System.Drawing.Size p)
        { var t = TextRenderer.MeasureText(Text, Font, System.Drawing.Size.Empty, TextFormatFlags.NoPrefix); return new System.Drawing.Size(t.Width + Theme.S(50), Math.Max(t.Height, Theme.S(26))); }
        protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); if (IsHandleCreated) slide.To(Checked ? 1 : 0); else slide.Value = Checked ? 1 : 0; }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Backdrop.Paint(g, this); g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = Theme.Dpi, w = 38 * k, h = 20 * k, v = slide.Value; var r = new RectangleF(1, (Height - h) / 2, w, h);
            using (var p = Theme.Round(r, h / 2))
            {
                using (var b = new SolidBrush(Color.FromArgb(36, 255, 255, 255))) g.FillPath(b, p);
                using (var b = new SolidBrush(Theme.A((int)(255 * v), Theme.Accent))) g.FillPath(b, p);
                using (var pen = new Pen(Focused && ShowFocusCues ? Color.White : Color.FromArgb((int)(90 * (1 - v)), 255, 255, 255), 1.2f * k)) g.DrawPath(pen, p);
            }
            var d = 14 * k; using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, r.X + 3 * k + (w - d - 6 * k) * v, r.Y + 3 * k, d, d);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Theme.S(46), 0, Width - Theme.S(46), Height), ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>Rounded, inset frame around a plain control such as a text box.</summary>
    class Frame : Control
    {
        readonly Control inner; readonly int pad; string unit;
        public string Unit { get => unit; set { unit = value; Place(); Invalidate(); } }
        public Frame(Control inner, int width, int height, int pad)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); SetStyle(ControlStyles.Selectable, false);
            this.inner = inner; this.pad = pad; Size = new System.Drawing.Size(Theme.S(width), Theme.S(height)); Margin = new Padding(0, 4, 8, 4);
            Controls.Add(inner); inner.Enter += (s, e) => Invalidate(); inner.Leave += (s, e) => Invalidate(); inner.EnabledChanged += (s, e) => Invalidate();
            if (inner is TextBox) { Cursor = Cursors.IBeam; Click += (s, e) => inner.Focus(); }
            Place();
        }
        void Place()
        {
            if (inner == null) return; var p = Theme.S(pad);
            if (inner is TextBox) inner.SetBounds(p, (Height - inner.Height) / 2, Width - 2 * p - (unit == null ? 0 : Theme.S(20)), inner.Height); else inner.SetBounds(p, p, Width - 2 * p, Height - 2 * p);
        }
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Place(); }
        protected override void OnPaintBackground(PaintEventArgs e) => Backdrop.Paint(e.Graphics, this);
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; var k = Theme.Dpi; var on = inner.ContainsFocus;
            var r = new RectangleF(k, k, Width - 2 * k - 1, Height - 2 * k - 1);
            using (var p = Theme.Round(r, 8 * k))
            {
                using (var b = new SolidBrush(Theme.FieldBack)) g.FillPath(b, p);
                using (var pen = new Pen(on ? Theme.Accent : Color.FromArgb(44, 255, 255, 255), on ? 1.6f * k : 1)) g.DrawPath(pen, p);
            }
            if (unit != null) TextRenderer.DrawText(g, unit, Theme.Body, new Rectangle(0, 0, Width - Theme.S(10), Height), Theme.Dim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>The sizes that will go on the avatar's menu, in three columns.</summary>
    class SizeList : ListBox
    {
        public SizeList() { DrawMode = DrawMode.OwnerDrawFixed; BorderStyle = BorderStyle.None; BackColor = Theme.FieldBack; ForeColor = Theme.Text; Font = Theme.Body; ItemHeight = Theme.S(28); IntegralHeight = false; }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.DarkScrollbars(this); }
        public static void Columns(Graphics g, Rectangle r, Color c, Font font, string a, string b, string d)
        {
            const TextFormatFlags f = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            int w1 = (int)(r.Width * .48f), w2 = (int)(r.Width * .26f), m = Theme.S(8);
            TextRenderer.DrawText(g, a, font, new Rectangle(r.X + m, r.Y, w1 - m, r.Height), c, f);
            TextRenderer.DrawText(g, b, font, new Rectangle(r.X + w1, r.Y, w2, r.Height), c, f);
            TextRenderer.DrawText(g, d, font, new Rectangle(r.X + w1 + w2, r.Y, r.Width - w1 - w2, r.Height), c, f);
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            var g = e.Graphics; var x = (Size)Items[e.Index]; var k = Theme.Dpi;
            using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, e.Bounds);
            if ((e.State & DrawItemState.Selected) != 0)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; var r = new RectangleF(e.Bounds.X + k, e.Bounds.Y + k, e.Bounds.Width - 2 * k - 1, e.Bounds.Height - 2 * k - 1);
                using (var p = Theme.Round(r, 6 * k))
                {
                    using (var b = new SolidBrush(Color.FromArgb(150, Theme.Accent2))) g.FillPath(b, p);
                }
            }
            Columns(g, e.Bounds, ForeColor, Theme.Body, x.Name, Units.Feet(x.Meters), Units.Meters(x.Meters));
        }
    }
    class ListHeader : Control
    {
        public ListHeader() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); SetStyle(ControlStyles.Selectable, false); }
        protected override void OnPaintBackground(PaintEventArgs e) => Backdrop.Paint(e.Graphics, this);
        protected override void OnPaint(PaintEventArgs e) => SizeList.Columns(e.Graphics, new Rectangle(Theme.S(5), 0, Width - Theme.S(10), Height), Theme.Dim, Theme.Small, "Button", "Feet", "Meters");
    }

    /// <summary>A yes/no question in the app's own style.</summary>
    class Prompt : Form
    {
        readonly Switch never;
        Prompt(string title, string text, string yes, string other = "Cancel", string dontAsk = null)
        {
            Text = title; BackColor = Color.FromArgb(26, 23, 52); ForeColor = Theme.Text; Font = Theme.Body; AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            int pad = Theme.S(22), w = Theme.S(430);
            var h = Theme.Lbl(title, null, Theme.Mid); h.Location = new Point(pad - Theme.S(2), Theme.S(18));
            var body = Theme.Lbl(text, Theme.Dim); body.AutoSize = false;
            var size = TextRenderer.MeasureText(text, Theme.Body, new System.Drawing.Size(w - 2 * pad, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            body.SetBounds(pad, Theme.S(54), w - 2 * pad, size.Height + Theme.S(6));
            var ok = Theme.Btn(yes, true); var no = Theme.Btn(other); ok.DialogResult = DialogResult.OK; no.DialogResult = dontAsk == null ? DialogResult.Cancel : DialogResult.No;
            AcceptButton = ok; if (dontAsk == null) CancelButton = no;
            var y = body.Bottom + Theme.S(16);
            if (dontAsk != null)
            {
                never = Theme.Check(dontAsk, false); never.Location = new Point(pad, y - Theme.S(6)); Controls.Add(never); y += Theme.S(34);
                KeyPreview = true; KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel; };
            }
 var a = ok.GetPreferredSize(System.Drawing.Size.Empty); var b = no.GetPreferredSize(System.Drawing.Size.Empty);
            no.Location = new Point(w - pad - b.Width, y); ok.Location = new Point(no.Left - Theme.S(8) - a.Width, y);
            ClientSize = new System.Drawing.Size(w, y + a.Height + Theme.S(20));
            Controls.AddRange(new Control[] { h, body, ok, no });
            HandleCreated += (s, e) => Native.DarkTitleBar(this);
        }
        public static bool Ask(IWin32Window owner, string title, string text, string yes, string no = "Cancel") { using (var p = new Prompt(title, text, yes, no)) return p.ShowDialog(owner) == DialogResult.OK; }
        /// <summary>True for yes, false for the other choice, null if the person closed the question.</summary>
        public static bool? Choose(IWin32Window owner, string title, string text, string yes, string other, string dontAsk, out bool dontAskAgain)
        {
            using (var p = new Prompt(title, text, yes, other, dontAsk))
            {
                var r = p.ShowDialog(owner); dontAskAgain = p.never.Checked;
                return r == DialogResult.OK ? true : r == DialogResult.No ? false : (bool?)null;
            }
        }
    }

    class DarkMenu : ProfessionalColorTable
    {
        static readonly Color Back = Color.FromArgb(38, 34, 70);
        public override Color ToolStripDropDownBackground => Back;
        public override Color ImageMarginGradientBegin => Back;
        public override Color ImageMarginGradientMiddle => Back;
        public override Color ImageMarginGradientEnd => Back;
        public override Color MenuBorder => Color.FromArgb(92, 86, 130);
        public override Color CheckBackground => Theme.Accent;
        public override Color CheckSelectedBackground => Theme.Accent;
        public override Color CheckPressedBackground => Theme.Accent;
        public override Color ButtonSelectedBorder => Theme.Accent2;
        public override Color SeparatorDark => Color.FromArgb(74, 68, 112);
        public override Color SeparatorLight => Back;
        public override Color MenuItemBorder => Theme.Accent2;
        public override Color MenuItemSelected => Theme.Accent2;
        public override Color MenuItemSelectedGradientBegin => Theme.Accent2;
        public override Color MenuItemSelectedGradientEnd => Theme.Accent2;
    }

    static class Native
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string ids);
        // Both are cosmetic, and older Windows versions simply ignore them.
        public static void DarkTitleBar(Form f) { try { var on = 1; DwmSetWindowAttribute(f.Handle, 20, ref on, 4); var c = 0x005A2E3C; DwmSetWindowAttribute(f.Handle, 35, ref c, 4); } catch { } }
        public static void DarkScrollbars(Control c) { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { } }
    }
}
