using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;

enum DesktopGlyph { Search, Clear, Center, Theme, Settings, Chevron, Close, Plus, Minus }

static class DesktopArt
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    public static void ApplyFrame(Form window, bool dark)
    {
        if (!window.IsHandleCreated || Environment.OSVersion.Platform != PlatformID.Win32NT) return;
        int mode = dark ? 1 : 0;
        if (DwmSetWindowAttribute(window.Handle, 20, ref mode, sizeof(int)) != 0)
            DwmSetWindowAttribute(window.Handle, 19, ref mode, sizeof(int));
    }

    public static GraphicsPath Rounded(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        float size = radius * 2;
        path.AddArc(rect.Left, rect.Top, size, size, 180, 90);
        path.AddArc(rect.Right - size, rect.Top, size, size, 270, 90);
        path.AddArc(rect.Right - size, rect.Bottom - size, size, size, 0, 90);
        path.AddArc(rect.Left, rect.Bottom - size, size, size, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void DrawGlyph(Graphics g, DesktopGlyph glyph, PointF center, float size, Color color)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(center.X, center.Y);
        g.ScaleTransform(size / 20, size / 20);
        using (var stroke = new Pen(color, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            switch (glyph)
            {
                case DesktopGlyph.Search:
                    g.DrawEllipse(stroke, -6.5f, -6.5f, 10, 10);
                    g.DrawLine(stroke, 2, 2, 7, 7);
                    break;
                case DesktopGlyph.Close:
                case DesktopGlyph.Clear:
                    g.DrawLine(stroke, -4, -4, 4, 4);
                    g.DrawLine(stroke, 4, -4, -4, 4);
                    break;
                case DesktopGlyph.Chevron:
                    g.DrawLines(stroke, new[] { new PointF(-4, -2), new PointF(0, 2), new PointF(4, -2) });
                    break;
                case DesktopGlyph.Plus:
                case DesktopGlyph.Minus:
                    g.DrawLine(stroke, -5, 0, 5, 0);
                    if (glyph == DesktopGlyph.Plus) g.DrawLine(stroke, 0, -5, 0, 5);
                    break;
                case DesktopGlyph.Center:
                    g.DrawEllipse(stroke, -6, -6, 12, 12);
                    g.DrawLine(stroke, -9, 0, -5, 0);
                    g.DrawLine(stroke, 5, 0, 9, 0);
                    g.DrawLine(stroke, 0, -9, 0, -5);
                    g.DrawLine(stroke, 0, 5, 0, 9);
                    using (var fill = new SolidBrush(color)) g.FillEllipse(fill, -1.8f, -1.8f, 3.6f, 3.6f);
                    break;
                case DesktopGlyph.Theme:
                    g.DrawEllipse(stroke, -7, -7, 14, 14);
                    using (var fill = new SolidBrush(color)) g.FillPie(fill, -7, -7, 14, 14, -90, 180);
                    break;
                case DesktopGlyph.Settings:
                    for (int row = -1; row <= 1; row++)
                    {
                        int y = row * 5;
                        int thumb = row == 0 ? 3 : -3;
                        g.DrawLine(stroke, -7, y, thumb - 2, y);
                        g.DrawLine(stroke, thumb + 2, y, 7, y);
                        g.DrawEllipse(stroke, thumb - 1.7f, y - 1.7f, 3.4f, 3.4f);
                    }
                    break;
            }
        }
        g.Restore(state);
    }
}

sealed class ToolbarButton : Button
{
    readonly DesktopGlyph glyph;
    readonly bool hasLabel;
    bool hover, pressed;
    public Color FocusColor = Color.FromArgb(79, 112, 176);

    public ToolbarButton(DesktopGlyph glyph, string label = null)
    {
        this.glyph = glyph;
        hasLabel = !string.IsNullOrEmpty(label);
        if (hasLabel) Text = label;
        Size = new Size(hasLabel ? 104 : 42, 38);
        Cursor = Cursors.Hand;
        Margin = new Padding(3, 1, 3, 1);
        FlatStyle = FlatStyle.Flat;
        UseVisualStyleBackColor = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        MouseEnter += (sender, args) => { hover = true; Invalidate(); };
        MouseLeave += (sender, args) => { hover = false; pressed = false; Invalidate(); };
        MouseDown += (sender, args) => { pressed = args.Button == MouseButtons.Left; Invalidate(); };
        MouseUp += (sender, args) => { pressed = false; Invalidate(); };
        GotFocus += (sender, args) => Invalidate();
        LostFocus += (sender, args) => Invalidate();
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        var g = args.Graphics;
        g.Clear(Parent == null ? BackColor : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var background = pressed ? ControlPaint.Dark(BackColor, .11f) :
            hover ? ControlPaint.Light(BackColor, .12f) : BackColor;
        using (var shape = DesktopArt.Rounded(new RectangleF(1, 1, Width - 3, Height - 3), 9))
        using (var fill = new SolidBrush(background))
        using (var border = new Pen(Focused && ShowFocusCues ? FocusColor : Color.FromArgb(29, ForeColor), 1))
        {
            g.FillPath(fill, shape);
            g.DrawPath(border, shape);
        }
        if (hasLabel)
        {
            TextRenderer.DrawText(g, Text, Font, new Rectangle(10, 0, Width - 34, Height),
                ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
        DesktopArt.DrawGlyph(g, glyph, new PointF(hasLabel ? Width - 17 : Width * .5f, Height * .5f), 20, ForeColor);
    }
}

sealed class SearchField : Panel
{
    readonly Label hint = new Label { Text = "Ligne, gare ou destination", AutoEllipsis = true,
        TextAlign = ContentAlignment.MiddleLeft, Cursor = Cursors.IBeam };
    readonly ToolbarButton clear = new ToolbarButton(DesktopGlyph.Clear) { AccessibleName = "Effacer la recherche", TabStop = false };
    readonly TextBox input;
    public Color FillColor { get; private set; }
    Color muted = Color.FromArgb(88, 103, 120);

    public SearchField(TextBox input)
    {
        this.input = input;
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.IBeam;
        input.BorderStyle = BorderStyle.None;
        input.GotFocus += (sender, args) => UpdateField();
        input.LostFocus += (sender, args) => UpdateField();
        input.TextChanged += (sender, args) => UpdateField();
        MouseClick += (sender, args) => input.Focus();
        hint.Click += (sender, args) => input.Focus();
        clear.Click += (sender, args) => { input.Clear(); input.Focus(); };
        Controls.Add(input);
        Controls.Add(hint);
        Controls.Add(clear);
        UpdateField();
    }

    public void SetColors(Color fill, Color ink, Color secondary)
    {
        FillColor = fill;
        ForeColor = input.ForeColor = clear.ForeColor = ink;
        muted = secondary;
        input.BackColor = hint.BackColor = clear.BackColor = fill;
        hint.ForeColor = muted;
        Invalidate();
    }

    void UpdateField()
    {
        hint.Visible = input.TextLength == 0 && !input.Focused;
        clear.Visible = input.TextLength > 0;
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs args)
    {
        base.OnLayout(args);
        int x = 35;
        input.SetBounds(x, (Height - input.PreferredHeight) / 2 + 1, Math.Max(1, Width - x - 32), input.PreferredHeight);
        hint.SetBounds(x, 2, Math.Max(1, Width - x - 9), Math.Max(1, Height - 4));
        clear.SetBounds(Width - 31, (Height - 28) / 2, 26, 28);
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args);
        if (Width < 20 || Height < 20) return;
        var g = args.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shape = DesktopArt.Rounded(new RectangleF(1, 1, Width - 3, Height - 3), 10))
        using (var fill = new SolidBrush(FillColor))
        using (var border = new Pen(input.Focused ? Color.FromArgb(104, 146, 220) : Color.FromArgb(50, muted), input.Focused ? 1.7f : 1))
        {
            g.FillPath(fill, shape);
            g.DrawPath(border, shape);
        }
        DesktopArt.DrawGlyph(g, DesktopGlyph.Search, new PointF(18, Height / 2f), 17, muted);
    }
}
