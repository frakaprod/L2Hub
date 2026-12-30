// Habillage de L2 Hub : cuir sombre, or vieilli, titres graves.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Ui
{
    public static readonly Color Night = Color.FromArgb(17, 12, 9), Leather = Color.FromArgb(33, 24, 17), Leather2 = Color.FromArgb(54, 39, 26),
        Bronze = Color.FromArgb(108, 80, 44), Gold = Color.FromArgb(212, 168, 86), Light = Color.FromArgb(250, 224, 158), Parchment = Color.FromArgb(236, 220, 188),
        Muted = Color.FromArgb(164, 142, 110), Ember = Color.FromArgb(232, 128, 48), Ink = Color.FromArgb(44, 27, 10), Alarm = Color.FromArgb(214, 62, 40), AlertBg = Color.FromArgb(46, 15, 11);
    public static float Scale = 1f;
    public static Font Body, Big, Tiny;
    public static Image Emblem; public static Icon Icon;
    static PrivateFontCollection fonts = new PrivateFontCollection();
    static FontFamily title;

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);

    public static int S(int v) { return (int)Math.Round(v * Scale); }
    public static byte[] Res(string n)
    {
        using (Stream s = typeof(Ui).Assembly.GetManifestResourceStream(n)) { byte[] b = new byte[s.Length]; int o = 0, k; while ((k = s.Read(b, o, b.Length - o)) > 0) o += k; return b; }
    }
    public static void Init()
    {
        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Scale = g.DpiX / 96f;
        Body = new Font("Segoe UI", 9.5f); Big = new Font("Segoe UI", 14f); Tiny = new Font("Segoe UI", 9f, FontStyle.Bold);
        Emblem = Image.FromStream(new MemoryStream(Res("emblem.png")));
        Icon = new Icon(new MemoryStream(Res("icon.ico")));
        try
        {
            byte[] f = Res("titre.ttf"); IntPtr p = Marshal.AllocCoTaskMem(f.Length); Marshal.Copy(f, 0, p, f.Length); // garde en memoire tant que le programme tourne
            fonts.AddMemoryFont(p, f.Length); title = fonts.Families[0];
        }
        catch (Exception) { title = null; }
    }
    public static Font Title(float px)
    {
        try { if (title != null) return new Font(title, px * Scale, title.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold, GraphicsUnit.Pixel); } catch (Exception) { }
        return new Font("Palatino Linotype", px * Scale, FontStyle.Bold, GraphicsUnit.Pixel);
    }
    // Barre de titre Windows assortie (sans effet sur les anciennes versions).
    public static void DarkTitle(Form f)
    {
        f.Icon = Icon;
        f.HandleCreated += delegate
        {
            try
            {
                int on = 1, cap = Rgb(Color.FromArgb(24, 17, 12)), txt = Rgb(Gold), brd = Rgb(Bronze);
                if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4);
                DwmSetWindowAttribute(f.Handle, 35, ref cap, 4); DwmSetWindowAttribute(f.Handle, 36, ref txt, 4); DwmSetWindowAttribute(f.Handle, 34, ref brd, 4);
            }
            catch (Exception) { }
        };
    }
    static int Rgb(Color c) { return c.R | c.G << 8 | c.B << 16; }

    public static GraphicsPath Cut(Rectangle r, int c)
    {   // rectangle a coins coupes, comme une plaque de metal
        GraphicsPath p = new GraphicsPath();
        p.AddPolygon(new Point[] { new Point(r.X + c, r.Y), new Point(r.Right - c, r.Y), new Point(r.Right, r.Y + c), new Point(r.Right, r.Bottom - c), new Point(r.Right - c, r.Bottom), new Point(r.X + c, r.Bottom), new Point(r.X, r.Bottom - c), new Point(r.X, r.Y + c) });
        return p;
    }
    public static void Gem(Graphics g, float x, float y, float r, Color fill, Color edge)
    {
        PointF[] p = { new PointF(x, y - r), new PointF(x + r, y), new PointF(x, y + r), new PointF(x - r, y) };
        using (SolidBrush b = new SolidBrush(fill)) g.FillPolygon(b, p);
        using (Pen n = new Pen(edge, Math.Max(1f, Scale))) g.DrawPolygon(n, p);
    }
    public static void Glow(Graphics g, RectangleF r, Color c)
    {
        if (r.Width < 2 || r.Height < 2) return;
        using (GraphicsPath p = new GraphicsPath())
        {
            p.AddEllipse(r);
            using (PathGradientBrush b = new PathGradientBrush(p)) { b.CenterColor = c; b.SurroundColors = new Color[] { Color.FromArgb(0, c) }; g.FillPath(b, p); }
        }
    }
    public static void Leaf(Graphics g, Rectangle r, Color top, Color bottom)
    {
        if (r.Width < 1 || r.Height < 1) return;
        using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), top, bottom, 90f)) g.FillRectangle(b, r);
    }
    // Filet dore qui s'estompe aux extremites, avec une gemme au centre.
    public static void Rule(Graphics g, int x1, int x2, int y, bool gem)
    {
        if (x2 - x1 < 4) return;
        using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(x1 - 1, y - 2, x2 - x1 + 2, 4), Color.Transparent, Color.Transparent, 0f))
        {
            ColorBlend c = new ColorBlend(); c.Positions = new float[] { 0, .5f, 1 }; c.Colors = new Color[] { Color.FromArgb(0, Gold), Gold, Color.FromArgb(0, Gold) };
            b.InterpolationColors = c; g.FillRectangle(b, x1, y, x2 - x1, Math.Max(1, S(1)));
        }
        if (gem) Gem(g, (x1 + x2) / 2f, y, S(4), Ember, Light);
    }
    public static void Corners(Graphics g, Rectangle r, Color c)
    {
        int l = S(16), i = S(3);
        using (Pen p = new Pen(c, Math.Max(1.5f, 2 * Scale)))
        {
            g.DrawLines(p, new Point[] { new Point(r.X + i, r.Y + i + l), new Point(r.X + i, r.Y + i), new Point(r.X + i + l, r.Y + i) });
            g.DrawLines(p, new Point[] { new Point(r.Right - i - l, r.Y + i), new Point(r.Right - i, r.Y + i), new Point(r.Right - i, r.Y + i + l) });
            g.DrawLines(p, new Point[] { new Point(r.X + i, r.Bottom - i - l), new Point(r.X + i, r.Bottom - i), new Point(r.X + i + l, r.Bottom - i) });
            g.DrawLines(p, new Point[] { new Point(r.Right - i - l, r.Bottom - i), new Point(r.Right - i, r.Bottom - i), new Point(r.Right - i, r.Bottom - i - l) });
        }
    }
    public static void GoldText(Graphics g, string t, Font f, float x, float y)
    {
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        float h = f.GetHeight(g);
        using (SolidBrush s = new SolidBrush(Color.FromArgb(200, 0, 0, 0))) g.DrawString(t, f, s, x, y + S(2));
        using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(x, y, 10, h), Light, Color.FromArgb(178, 124, 50), 90f)) g.DrawString(t, f, b, x, y);
    }
    public static void Ghost(Graphics g, Rectangle r, float alpha)
    {
        using (ImageAttributes a = new ImageAttributes())
        {
            ColorMatrix m = new ColorMatrix(); m.Matrix33 = alpha; a.SetColorMatrix(m);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(Emblem, r, 0, 0, Emblem.Width, Emblem.Height, GraphicsUnit.Pixel, a);
        }
    }
    public static void Header(Graphics g, int w, int h) { Rectangle r = new Rectangle(0, 0, w, h); Leaf(g, r, Color.FromArgb(62, 43, 27), Color.FromArgb(24, 17, 12)); Grain(g, r); }
    // Grain de cuir : casse les paliers des degrades sombres.
    static TextureBrush grain;
    public static void Grain(Graphics g, Rectangle r)
    {
        if (grain == null)
        {
            Bitmap b = new Bitmap(128, 128, PixelFormat.Format32bppArgb); Random n = new Random(7);
            for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++) { int v = n.Next(-9, 10); b.SetPixel(x, y, v < 0 ? Color.FromArgb(-v * 3, 0, 0, 0) : Color.FromArgb(v, 255, 206, 140)); }
            grain = new TextureBrush(b, WrapMode.Tile);
        }
        g.FillRectangle(grain, r);
    }

    // Boite de message assortie. Renvoie vrai si le joueur valide.
    public static bool Ask(IWin32Window owner, string text, bool yesNo)
    {
        using (GDialog f = new GDialog(yesNo ? "Confirmation" : "L2 Hub", 420, 10))
        {
            Size z = TextRenderer.MeasureText(text, Body, new Size(S(372), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            f.SetBody(420, (int)(z.Height / Scale) + 84);
            f.Text0(text, 24, 14, 372, (int)(z.Height / Scale) + 8, Parchment);
            f.Buttons(yesNo ? "Oui" : "OK", yesNo ? "Non" : null);
            if (owner == null) f.StartPosition = FormStartPosition.CenterScreen;
            return (owner == null ? f.ShowDialog() : f.ShowDialog(owner)) == DialogResult.OK;
        }
    }
}

class Canvas : Panel { public Canvas() { DoubleBuffered = true; ResizeRedraw = true; } }

class GButton : Button
{
    public bool Primary; bool hot, down;
    public void NoFocus() { SetStyle(ControlStyles.Selectable, false); } // Entree ou Espace ne doivent pas relancer le dernier bouton clique
    public GButton(string t, bool primary)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Text = t; Primary = primary; Font = Ui.Body; Cursor = Cursors.Hand;
        Size = new Size(TextRenderer.MeasureText(t, Font).Width + Ui.S(28), Ui.S(34));
    }
    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { hot = down = false; Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        if (Parent is HeaderBar) { g.TranslateTransform(-Left, -Top); HeaderBar.Back(g, Parent.Width, Parent.Height); g.ResetTransform(); }
        else g.Clear(Parent == null ? Ui.Leather : Parent is SlotPanel ? Ui.AlertBg : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
        Color a, b, edge, fg;
        if (!Enabled) { a = Color.FromArgb(38, 29, 21); b = Color.FromArgb(30, 22, 16); edge = Color.FromArgb(66, 50, 32); fg = Color.FromArgb(112, 94, 70); }
        else if (Primary) { a = hot ? Color.FromArgb(255, 226, 150) : Color.FromArgb(236, 196, 112); b = hot ? Color.FromArgb(200, 142, 62) : Color.FromArgb(168, 114, 44); edge = Ui.Light; fg = Ui.Ink; }
        else { a = hot ? Color.FromArgb(92, 66, 40) : Color.FromArgb(66, 48, 32); b = hot ? Color.FromArgb(58, 41, 26) : Color.FromArgb(38, 27, 19); edge = hot || Focused && !(Parent is HeaderBar) ? Ui.Gold : Ui.Bronze; fg = hot ? Ui.Light : Ui.Parchment; }
        if (down) { Color t = a; a = b; b = t; }
        using (GraphicsPath p = Ui.Cut(r, Ui.S(6)))
        {
            using (LinearGradientBrush br = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), a, b, 90f)) g.FillPath(br, p);
            using (Pen n = new Pen(edge, Math.Max(1f, Ui.Scale))) g.DrawPath(n, p);
        }
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

class Tab { public int Box, State; public string Name; public bool Active; public Rectangle Area, View; }

class HeaderBar : Canvas
{
    // Onglets avec miniature en direct, affiches quand une box est ouverte.
    public int Side; // 0 haut, 1 bas, 2 gauche, 3 droite
    public bool Vertical { get { return Side >= 2; } }
    public List<Tab> Tabs = new List<Tab>(); string key = ""; int hot = -1;
    public bool SetTabs(List<Tab> l)
    {
        string k = Side + "," + Left0 + "," + Width + "," + Height; foreach (Tab t in l) k += "|" + t.Box + "," + t.State + "," + t.Active + "," + t.Name;
        if (k == key) return false;
        key = k; Tabs = l; int gap = Ui.S(8), m = Ui.S(3), top = Ui.S(21);
        if (Vertical)
        {
            int th = l.Count == 0 ? 0 : Math.Max(Ui.S(24), Math.Min(Ui.S(96), (Height - Left0 - Ui.S(10) - gap * (l.Count - 1)) / l.Count)), ty = Left0, tw = Width - Ui.S(22);
            foreach (Tab t in l) { t.Area = new Rectangle(Ui.S(10), ty, tw, th); ty += th + gap; t.View = new Rectangle(t.Area.X + m, t.Area.Y + top, tw - 2 * m, Math.Max(1, th - top - m)); }
            Invalidate(); return true;
        }
        int right = Width - Ui.S(12), room = right - Left0 - Ui.S(10);
        int w = l.Count == 0 ? 0 : Math.Min(Ui.S(132), (room - gap * (l.Count - 1)) / l.Count), x = right - l.Count * (w + gap) + gap;
        foreach (Tab t in l)
        {
            t.Area = new Rectangle(x, Ui.S(Side == 1 ? 7 : 4), Math.Max(1, w), Height - Ui.S(11)); x += w + gap;
            t.View = new Rectangle(t.Area.X + m, t.Area.Y + top, Math.Max(1, t.Area.Width - 2 * m), Math.Max(1, t.Area.Height - top - m));
        }
        Invalidate(); return true;
    }
    public Tab TabAt(Point p) { foreach (Tab t in Tabs) if (t.Area.Contains(p)) return t; return null; }
    void Hot(int i) { if (i != hot) { hot = i; Cursor = i < 0 ? Cursors.Default : Cursors.Hand; Invalidate(); } }
    protected override void OnMouseMove(MouseEventArgs e) { Tab t = TabAt(e.Location); Hot(t == null ? -1 : t.Box); base.OnMouseMove(e); }
    protected override void OnMouseLeave(EventArgs e) { Hot(-1); base.OnMouseLeave(e); }
    void PaintTabs(Graphics g)
    {
        foreach (Tab t in Tabs)
        {
            bool h = t.Box == hot, bad = t.State == 3; Rectangle a = t.Area;
            g.SmoothingMode = SmoothingMode.None;
            Ui.Leaf(g, a, bad ? Color.FromArgb(120, 34, 22) : t.Active ? Color.FromArgb(112, 80, 40) : h ? Color.FromArgb(84, 60, 36) : Color.FromArgb(50, 36, 24), Color.FromArgb(26, 19, 14));
            using (SolidBrush b = new SolidBrush(bad ? Ui.AlertBg : Color.FromArgb(10, 7, 5))) g.FillRectangle(b, t.View);
            using (Pen p = new Pen(bad ? Ui.Alarm : t.Active ? Ui.Light : h ? Ui.Gold : Ui.Bronze, t.Active || bad ? Math.Max(2, Ui.S(2)) : 1)) g.DrawRectangle(p, a);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Ui.Gem(g, a.X + Ui.S(10), a.Y + Ui.S(11), Ui.S(4), bad ? Ui.Alarm : t.State == 2 ? Color.FromArgb(120, 214, 120) : Ui.Ember, Ui.Light);
            TextRenderer.DrawText(g, t.Name, Ui.Tiny, new Rectangle(a.X + Ui.S(17), a.Y + Ui.S(1), a.Width - Ui.S(19), Ui.S(20)), t.Active || h || bad ? Ui.Light : Ui.Parchment, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (t.State != 2) TextRenderer.DrawText(g, bad ? "Alerte" : "Chargement", Ui.Tiny, t.View, bad ? Ui.Light : Ui.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
    public int[] States = new int[0]; public string Info = ""; // 0 eteinte, 1 chargement, 2 en jeu, 3 alerte
    public int Left0;
    public static void Back(Graphics g, int w, int h)
    {
        Ui.Header(g, w, h); Ui.Glow(g, new RectangleF(-Ui.S(60), -Ui.S(40), Ui.S(320), Math.Min(h, Ui.S(78)) + Ui.S(80)), Color.FromArgb(70, 226, 140, 54));
    }
    public void SetState(int[] s, string info)
    {
        bool same = info == Info && s.Length == States.Length;
        for (int i = 0; same && i < s.Length; i++) same = s[i] == States[i];
        if (!same) { States = s; Info = info; Invalidate(); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; Back(g, Width, Height); g.SmoothingMode = SmoothingMode.AntiAlias;
        int m = Ui.S(44); g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        int hh = Vertical ? Ui.S(66) : Height; g.DrawImage(Ui.Emblem, new Rectangle(Ui.S(10), (hh - m) / 2, m, m));
        using (Font f = Ui.Title(25)) Ui.GoldText(g, "L2 HUB", f, Ui.S(58), (hh - f.GetHeight(g)) / 2f);
        if (Tabs.Count > 0) PaintTabs(g); else if (Vertical) PaintGemsV(g); else PaintGems(g);
        int o = Math.Max(1, Ui.S(1)); // filet dore du cote du jeu
        if (Vertical) { Ui.Rule(g, Ui.S(12), Width - Ui.S(12), hh, true); using (SolidBrush b = new SolidBrush(Ui.Bronze)) g.FillRectangle(b, Side == 2 ? Width - o : 0, 0, o, Height); using (SolidBrush b = new SolidBrush(Color.FromArgb(150, Ui.Gold))) g.FillRectangle(b, Side == 2 ? Width - 2 * o : o, 0, o, Height); return; }
        using (SolidBrush b = new SolidBrush(Ui.Bronze)) g.FillRectangle(b, 0, Side == 1 ? 0 : Height - o, Width, o);
        Ui.Rule(g, 0, Width, Side == 1 ? o : Height - Ui.S(2), false);
    }
    void PaintGemsV(Graphics g)
    {
        int per = 6; float y = Left0 + Ui.S(14);
        for (int i = 0; i < States.Length; i += per, y += Ui.S(22))
        {
            int n = Math.Min(per, States.Length - i); float x = Width / 2f - (n - 1) * Ui.S(20) / 2f;
            for (int k = 0; k < n; k++, x += Ui.S(20))
            {
                int s = States[i + k]; Color c = s == 3 ? Ui.Alarm : s == 2 ? Color.FromArgb(120, 214, 120) : s == 1 ? Ui.Ember : Color.FromArgb(44, 32, 22);
                if (s > 0) Ui.Glow(g, new RectangleF(x - Ui.S(13), y - Ui.S(13), Ui.S(26), Ui.S(26)), Color.FromArgb(120, c));
                Ui.Gem(g, x, y, Ui.S(6), c, s > 0 ? Ui.Light : Ui.Bronze);
            }
        }
        TextRenderer.DrawText(g, Info, Ui.Body, new Rectangle(Ui.S(8), (int)y - Ui.S(4), Width - Ui.S(16), Ui.S(60)), Array.IndexOf(States, 3) >= 0 ? Ui.Ember : Ui.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
    }
    void PaintGems(Graphics g)
    {   // une gemme par box
        float x = Width - Ui.S(20);
        for (int i = States.Length - 1; i >= 0; i--)
        {
            Color c = States[i] == 3 ? Ui.Alarm : States[i] == 2 ? Color.FromArgb(120, 214, 120) : States[i] == 1 ? Ui.Ember : Color.FromArgb(44, 32, 22);
            if (States[i] > 0) Ui.Glow(g, new RectangleF(x - Ui.S(13), Height / 2f - Ui.S(13), Ui.S(26), Ui.S(26)), Color.FromArgb(120, c));
            Ui.Gem(g, x, Height / 2f, Ui.S(6), c, States[i] > 0 ? Ui.Light : Ui.Bronze); x -= Ui.S(19);
        }
        int w = (int)x - Left0;
        bool bad = Array.IndexOf(States, 3) >= 0;
        if (w > Ui.S(60)) TextRenderer.DrawText(g, Info, Ui.Body, new Rectangle(Left0, 0, w, Height), bad ? Ui.Ember : Ui.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

// Fenetre de dialogue : bandeau titre grave + corps cuir.
class GDialog : Form
{
    public Panel Body; string head; const int H = 54;
    public GDialog(string title, int w, int h)
    {
        head = title; Text = "L2 Hub"; Font = Ui.Body; ForeColor = Ui.Parchment; BackColor = Ui.Leather; AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; DoubleBuffered = true;
        Ui.DarkTitle(this); Body = new Canvas(); Body.BackColor = Ui.Leather; Controls.Add(Body); SetBody(w, h);
    }
    int full; // hauteur utile du contenu ; sur un petit ecran, le corps defile
    public void SetBody(int w, int h)
    {
        full = h; int max = Screen.PrimaryScreen.WorkingArea.Height - Ui.S(H) - Ui.S(44), bh = Math.Min(Ui.S(h), max); bool cut = bh < Ui.S(h); int bw = Ui.S(w) + (cut ? SystemInformation.VerticalScrollBarWidth : 0);
        ClientSize = new Size(bw, bh + Ui.S(H)); Body.SetBounds(0, Ui.S(H), bw, bh); Body.AutoScroll = cut; if (cut) Body.AutoScrollMinSize = new Size(0, Ui.S(h));
    }
    public int Full { get { return full; } }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; int h = Ui.S(H); Ui.Header(g, ClientSize.Width, h); g.SmoothingMode = SmoothingMode.AntiAlias;
        using (Font f = Ui.Title(19)) { SizeF z = g.MeasureString(head, f); Ui.GoldText(g, head, f, (ClientSize.Width - z.Width) / 2, (h - Ui.S(8) - z.Height) / 2); }
        Ui.Rule(g, Ui.S(20), ClientSize.Width - Ui.S(20), h - Ui.S(6), true);
    }
    public void Put(Control c, int x, int y, int w, int h) { c.SetBounds(Ui.S(x), Ui.S(y), Ui.S(w), Ui.S(h)); Body.Controls.Add(c); }
    public Label Text0(string t, int x, int y, int w, int h, Color c)
    {
        Label l = new Label(); l.Text = t; l.UseMnemonic = false; l.ForeColor = c; l.BackColor = Color.Transparent; Put(l, x, y, w, h); return l;
    }
    public TextBox Field(string t, int x, int y, int w, int h)
    {
        Canvas p = new Canvas(); p.BackColor = Ui.Night; TextBox b = new TextBox(); b.Text = t; b.BorderStyle = BorderStyle.None; b.BackColor = Ui.Night; b.ForeColor = Ui.Parchment; b.Font = Ui.Body;
        p.Paint += delegate(object o, PaintEventArgs e) { using (Pen n = new Pen(b.Focused && !b.ReadOnly ? Ui.Gold : Ui.Bronze)) e.Graphics.DrawRectangle(n, 0, 0, p.Width - 1, p.Height - 1); };
        b.GotFocus += delegate { p.Invalidate(); }; b.LostFocus += delegate { p.Invalidate(); }; p.Click += delegate { b.Focus(); };
        Put(p, x, y, w, h); p.Controls.Add(b);
        if (h > 40) { b.Multiline = true; b.SetBounds(Ui.S(8), Ui.S(8), p.Width - Ui.S(16), p.Height - Ui.S(16)); }
        else b.SetBounds(Ui.S(8), (p.Height - b.PreferredHeight) / 2 + 1, p.Width - Ui.S(16), b.PreferredHeight);
        return b;
    }
    // Liste des nouveautes : titres de version en or, puces alignees, defilement si besoin.
    public void Notes(string t, int x, int y, int w, int h)
    {
        Canvas p = new Canvas(); p.BackColor = Ui.Night; p.Paint += delegate(object o, PaintEventArgs e) { using (Pen n = new Pen(Ui.Bronze)) e.Graphics.DrawRectangle(n, 0, 0, p.Width - 1, p.Height - 1); };
        Put(p, x, y, w, h);
        RichTextBox b = new RichTextBox(); b.ReadOnly = true; b.TabStop = false; b.BorderStyle = BorderStyle.None; b.BackColor = Ui.Night; b.ForeColor = Ui.Parchment; b.Font = Ui.Body; b.DetectUrls = false; b.ScrollBars = RichTextBoxScrollBars.Vertical; b.Cursor = Cursors.Default;
        b.SetBounds(Ui.S(14), Ui.S(10), p.Width - Ui.S(18), p.Height - Ui.S(20)); p.Controls.Add(b);
        b.HandleCreated += delegate { try { SetWindowTheme(b.Handle, "DarkMode_Explorer", null); } catch (Exception) { } };
        using (Font bold = new Font(Ui.Body.FontFamily, 11f, FontStyle.Bold))
            foreach (string raw in t.Split('\n'))
            {
                string l = raw.Trim(); if (l.Length == 0) continue;
                bool head = l.StartsWith("# "), dot = l.StartsWith("- "); if (head && b.TextLength > 0) b.AppendText("\n");
                b.SelectionStart = b.TextLength; b.SelectionIndent = head ? 0 : Ui.S(4); b.SelectionHangingIndent = dot ? Ui.S(14) : 0; b.SelectionRightIndent = Ui.S(8);
                b.SelectionFont = head ? bold : Ui.Body; b.SelectionColor = head ? Ui.Gold : Ui.Parchment; b.AppendText((dot ? "•  " + l.Substring(2) : head ? l.Substring(2) : l) + "\n");
            }
        b.SelectionStart = 0; b.ScrollToCaret();
    }
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);
    public GButton Btn(string t, bool primary, int x, int y, int w) { GButton b = new GButton(t, primary); Put(b, x, y, w, 34); return b; }
    // Boutons de bas de fenetre. Le premier valide, le second annule.
    public GButton[] Buttons(string ok, string cancel)
    {
        int w = (int)Math.Round((Body.Width - (Body.AutoScroll ? SystemInformation.VerticalScrollBarWidth : 0)) / Ui.Scale), y = full - 48;
        GButton a = Btn(ok, true, w - 20 - 130, y, 130), c = null; a.DialogResult = DialogResult.OK; AcceptButton = a; CancelButton = a;
        if (cancel != null) { c = Btn(cancel, false, w - 20 - 130 - 10 - 110, y, 110); c.DialogResult = DialogResult.Cancel; CancelButton = c; }
        ActiveControl = a; return new GButton[] { a, c };
    }
}

class GCheck : CheckBox
{
    public GCheck(string t) { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); Text = t; Font = Ui.Body; Cursor = Cursors.Hand; }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; g.Clear(Parent.BackColor); int k = Ui.S(18); Rectangle r = new Rectangle(0, (Height - k) / 2, k, k);
        using (SolidBrush b = new SolidBrush(Ui.Night)) g.FillRectangle(b, r);
        using (Pen p = new Pen(Focused ? Ui.Gold : Ui.Bronze)) g.DrawRectangle(p, r);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (Checked) Ui.Gem(g, r.X + k / 2f, r.Y + k / 2f, k * .34f, Ui.Gold, Ui.Light);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(k + Ui.S(8), 0, Width - k - Ui.S(8), Height), Ui.Parchment, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

class GBar : Canvas
{
    int v; public int Value { get { return v; } set { v = value; Invalidate(); } }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Ui.Night); Ui.Leaf(e.Graphics, new Rectangle(1, 1, (Width - 2) * v / 100, Height - 2), Ui.Light, Color.FromArgb(178, 124, 50));
        using (Pen p = new Pen(Ui.Bronze)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}

class MenuColors : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground { get { return Ui.Leather; } }
    public override Color MenuBorder { get { return Ui.Gold; } }
    public override Color MenuItemBorder { get { return Ui.Bronze; } }
    public override Color MenuItemSelected { get { return Ui.Leather2; } }
    public override Color MenuItemSelectedGradientBegin { get { return Ui.Leather2; } }
    public override Color MenuItemSelectedGradientEnd { get { return Ui.Leather2; } }
    public override Color ImageMarginGradientBegin { get { return Ui.Leather; } }
    public override Color ImageMarginGradientMiddle { get { return Ui.Leather; } }
    public override Color ImageMarginGradientEnd { get { return Ui.Leather; } }
}
