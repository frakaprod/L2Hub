// Auto-farm : reconnait le bouton du jeu a l'image, lit son etat (contour vert) et clique dessus dans chaque box choisie.
// Ne lit pas la memoire du jeu. N'agit que si le joueur clique sur le bouton rond ; se masque dans les reglages.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Image en niveaux de gris, avec le masque du contour vert.
class Shot
{
    public int W, H; public float[] G; public bool[] Green;
    public static Shot From(Bitmap b)
    {
        Shot s = new Shot(); s.W = b.Width; s.H = b.Height; s.G = new float[s.W * s.H]; s.Green = new bool[s.W * s.H];
        BitmapData d = b.LockBits(new Rectangle(0, 0, s.W, s.H), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        byte[] p = new byte[d.Stride * s.H]; Marshal.Copy(d.Scan0, p, 0, p.Length); b.UnlockBits(d);
        for (int y = 0; y < s.H; y++) for (int x = 0; x < s.W; x++)
        {
            int o = y * d.Stride + x * 4, B = p[o], V = p[o + 1], R = p[o + 2], i = y * s.W + x;
            s.G[i] = .114f * B + .587f * V + .299f * R; s.Green[i] = V > 140 && V > 1.35f * R && V > 1.35f * B;
        }
        return s;
    }
    public Shot Small(int k)
    {
        Shot s = new Shot(); s.W = W / k; s.H = H / k; s.G = new float[s.W * s.H];
        for (int y = 0; y < s.H; y++) for (int x = 0; x < s.W; x++) { float t = 0; for (int j = 0; j < k; j++) for (int i = 0; i < k; i++) t += G[(y * k + j) * W + x * k + i]; s.G[y * s.W + x] = t / (k * k); }
        return s;
    }
}

class FarmHit { public Point At; public double Scale, Score; public bool On; }

static class FarmFinder
{
    const int R = 44; // rayon du modele, en pixels
    static readonly double[] Scales = { 1, 1.25, 1.5, 1.75, 2, .9, .8, 1.1, 1.2, 2.25, 2.5, 3 }; // le jeu peut etre agrandi par le reglage d'affichage de Windows
    static Bitmap model;
    class Mask { public int R; public int[] X, Y; public float[] V; }
    static readonly Dictionary<string, Mask> cache = new Dictionary<string, Mask>();
    static Mask Model(double scale, int k)
    {
        string key = scale + "/" + k; Mask m;
        lock (cache)
        {
            if (cache.TryGetValue(key, out m)) return m;
            if (model == null) model = new Bitmap(new MemoryStream(Ui.Res("farm.png")));
            double f = scale / k; int r = Math.Max(4, (int)Math.Floor(R * f)); m = new Mask(); m.R = r;
            int n = 2 * r + 1; Shot s;
            using (Bitmap b = new Bitmap(n, n, PixelFormat.Format32bppRgb))
            {
                using (Graphics g = Graphics.FromImage(b)) { g.InterpolationMode = f < 1 ? InterpolationMode.HighQualityBilinear : InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; float w = (float)(model.Width * f), o = (n - w) / 2; g.DrawImage(model, o, o, w, w); }
                s = Shot.From(b);
            }
            List<int> xs = new List<int>(), ys = new List<int>(); List<float> v = new List<float>(); double sum = 0, lim = (R - 4) * f;
            for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++) if (x * x + y * y <= lim * lim) { xs.Add(x); ys.Add(y); float q = s.G[(y + r) * n + x + r]; v.Add(q); sum += q; }
            double mean = sum / v.Count, sq = 0; for (int i = 0; i < v.Count; i++) { v[i] -= (float)mean; sq += v[i] * v[i]; }
            float inv = (float)(1 / Math.Sqrt(sq)); for (int i = 0; i < v.Count; i++) v[i] *= inv;
            m.X = xs.ToArray(); m.Y = ys.ToArray(); m.V = v.ToArray(); cache[key] = m; return m;
        }
    }
    // Ressemblance entre -1 et 1, insensible a la luminosite : le bouton est plus clair quand il est allume.
    static double Match(Shot s, Mask m, int cx, int cy)
    {
        if (cx < m.R || cy < m.R || cx >= s.W - m.R || cy >= s.H - m.R) return -1;
        double a = 0, b = 0, c = 0; int o = cy * s.W + cx;
        for (int i = 0; i < m.V.Length; i++) { float g = s.G[o + m.Y[i] * s.W + m.X[i]]; a += g * m.V[i]; b += g; c += g * g; }
        double var = c - b * b / m.V.Length; return var < m.V.Length * 9 ? 0 : a / Math.Sqrt(var);
    }
    static FarmHit Refine(Shot s, double scale, int x, int y, int d)
    {
        Mask m = Model(scale, 1); FarmHit h = new FarmHit(); h.Scale = scale; h.Score = -1;
        for (int j = -d; j <= d; j++) for (int i = -d; i <= d; i++) { double v = Match(s, m, x + i, y + j); if (v > h.Score) { h.Score = v; h.At = new Point(x + i, y + j); } }
        return h;
    }
    public const double Good = .82;
    public static bool IsOn(Shot s, Point at, double scale) { FarmHit h = new FarmHit(); h.At = at; h.Scale = scale; return Ring(s, h) > .45; }
    // known : echelle deja constatee sur ce PC, 0 pour toutes les essayer.
    public static FarmHit Find(Shot s, FarmHit last, double known)
    {
        FarmHit best = null;
        if (last != null) best = Refine(s, last.Scale, last.At.X, last.At.Y, 2); // en general il n'a pas bouge
        if (best == null || best.Score < .85)
        {
            const int K = 4; Shot t = s.Small(K);
            foreach (double scale in known > 0 ? new double[] { known } : Scales)
            {
                Mask m = Model(scale, K); float[] score = new float[t.W * t.H];
                Parallel.For(m.R, Math.Max(m.R, t.H - m.R), delegate(int y) { for (int x = m.R; x < t.W - m.R; x++) score[y * t.W + x] = (float)Match(t, m, x, y); });
                for (int n = 0; n < 6; n++)
                {
                    int at = 0; for (int i = 1; i < score.Length; i++) if (score[i] > score[at]) at = i;
                    if (score[at] < .4f) break;
                    int px = at % t.W, py = at / t.W; FarmHit h = Refine(s, scale, px * K + K / 2, py * K + K / 2, 5);
                    if (best == null || h.Score > best.Score) best = h;
                    for (int y = Math.Max(0, py - 3); y <= Math.Min(t.H - 1, py + 3); y++) for (int x = Math.Max(0, px - 3); x <= Math.Min(t.W - 1, px + 3); x++) score[y * t.W + x] = -1;
                }
                if (best != null && best.Score > .85) break;
            }
        }
        if (best == null || best.Score < Good) return null;
        best.On = Ring(s, best) > .45; return best;
    }
    // Relecture rapide, bouton suppose en place ; null s'il n'y est plus (fenetre par-dessus, deplace...).
    public static FarmHit Near(Shot s, Point at, double scale) { FarmHit h = Refine(s, scale, at.X, at.Y, 2); if (h.Score < Good) return null; h.On = Ring(s, h) > .45; return h; }
    // Part du tour du bouton entouree de vert.
    static double Ring(Shot s, FarmHit h)
    {
        int ok = 0, n = 120;
        for (int i = 0; i < n; i++)
        {
            double a = i * 2 * Math.PI / n;
            for (double r = 42; r <= 51; r += .5)
            {
                int x = (int)Math.Round(h.At.X + Math.Cos(a) * r * h.Scale), y = (int)Math.Round(h.At.Y + Math.Sin(a) * r * h.Scale);
                if (x >= 0 && y >= 0 && x < s.W && y < s.H && s.Green[y * s.W + x]) { ok++; break; }
            }
        }
        return (double)ok / n;
    }
}

// Bouton rond de la barre (dessin propre a L2 Hub) et sa petite roue.
class FarmButton : Canvas
{
    public static readonly Color Green = Color.FromArgb(92, 232, 112);
    public event EventHandler Go, Setup; bool hot, hotGear, down, run; string note = ""; int state; // 0 arrete, 1 en partie, 2 en marche
    readonly ToolTip tip = new ToolTip(); string said = "";
    public FarmButton() { Size = new Size(Ui.S(84), Ui.S(64)); SetStyle(ControlStyles.Selectable, false); }
    Rectangle Disc { get { return new Rectangle(Ui.S(3), Ui.S(3), Ui.S(58), Ui.S(58)); } }
    Rectangle Gear { get { return new Rectangle(Ui.S(59), Ui.S(2), Ui.S(24), Ui.S(24)); } }
    public void Set(int st, bool busy, string n, string help)
    {
        if (st != state || busy != run || n != note) { state = st; run = busy; note = n; Invalidate(); }
        string t = hotGear ? "Choisir les box de l'auto-farm" : help; if (t != said) { said = t; tip.SetToolTip(this, t); }
    }
    bool OnGear(Point p) { return Rectangle.Inflate(Gear, Ui.S(2), Ui.S(2)).Contains(p); }
    bool OnDisc(Point p) { Rectangle d = Disc; double x = p.X - d.X - d.Width / 2.0, y = p.Y - d.Y - d.Height / 2.0; return x * x + y * y <= d.Width * d.Width / 4.0; }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool k = OnGear(e.Location), d = !k && OnDisc(e.Location); if (k != hotGear || d != hot) { hotGear = k; hot = d; Cursor = k || d ? Cursors.Hand : Cursors.Default; Invalidate(); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e) { hot = hotGear = down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = hot; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        down = false; Invalidate(); base.OnMouseUp(e);
        if (OnGear(e.Location) || e.Button == MouseButtons.Right) { if (Setup != null) Setup(this, e); } else if (e.Button == MouseButtons.Left && OnDisc(e.Location) && Go != null) Go(this, e);
    }
    // Deux epees croisees, centrees en x, y ; r : demi-longueur.
    public static void Swords(Graphics g, float x, float y, float r)
    {
        GraphicsState st = g.Save(); g.TranslateTransform(x, y); g.ScaleTransform(r / 10f, r / 10f);
        for (int i = 0; i < 2; i++)
        {
            GraphicsState one = g.Save(); g.RotateTransform(i == 0 ? 45 : -45);
            using (SolidBrush a = new SolidBrush(Color.FromArgb(236, 240, 246))) g.FillPolygon(a, new PointF[] { new PointF(0, -11), new PointF(0, 4.4f), new PointF(-1.7f, 4.4f), new PointF(-1.7f, -8.6f) });
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 162, 180))) g.FillPolygon(b, new PointF[] { new PointF(0, -11), new PointF(1.7f, -8.6f), new PointF(1.7f, 4.4f), new PointF(0, 4.4f) });
            using (SolidBrush b = new SolidBrush(Ui.Gold)) { g.FillRectangle(b, -3.8f, 4.2f, 7.6f, 1.6f); g.FillEllipse(b, -1.4f, 9, 2.8f, 2.8f); }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(104, 52, 30))) g.FillRectangle(b, -.95f, 5.8f, 1.9f, 3.6f);
            g.Restore(one);
        }
        g.Restore(st);
    }
    static void Cog(Graphics g, Rectangle r, Color c)
    {
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, R = r.Width * .42f; PointF[] p = new PointF[32];
        for (int i = 0; i < 32; i++) { double a = (i - .5) * Math.PI / 16; float q = i % 4 < 2 ? R : R * .74f; p[i] = new PointF(cx + q * (float)Math.Cos(a), cy + q * (float)Math.Sin(a)); }
        using (GraphicsPath h = new GraphicsPath(FillMode.Alternate)) { h.AddPolygon(p); h.AddEllipse(cx - R * .34f, cy - R * .34f, R * .68f, R * .68f); using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, h); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; g.TranslateTransform(-Left, -Top); HeaderBar.Back(g, Parent.Width, Parent.Height); g.ResetTransform(); g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle d = Disc; bool on = state == 2; Color ring = run ? Ui.Ember : on ? Green : state == 1 ? Color.FromArgb(210, 190, 80) : hot ? Ui.Light : Ui.Gold;
        if (state > 0 || run || hot) Ui.Glow(g, Rectangle.Inflate(d, Ui.S(3), Ui.S(3)), Color.FromArgb(200, ring));
        using (LinearGradientBrush b = new LinearGradientBrush(d, hot ? Color.FromArgb(196, 132, 74) : Color.FromArgb(158, 104, 58), Color.FromArgb(70, 42, 24), 60f)) g.FillEllipse(b, Rectangle.Inflate(d, -Ui.S(2), -Ui.S(2)));
        using (Pen p = new Pen(ring, 2.4f * Ui.Scale)) g.DrawEllipse(p, Rectangle.Inflate(d, -Ui.S(2), -Ui.S(2)));
        Rectangle c = Rectangle.Inflate(d, -Ui.S(9), -Ui.S(9));
        for (int i = 0; i < 12; i++) { double a = i * Math.PI / 6; float q = d.Width / 2f - 5.6f * Ui.Scale; Ui.Gem(g, d.X + d.Width / 2f + q * (float)Math.Cos(a), d.Y + d.Height / 2f + q * (float)Math.Sin(a), 1.5f * Ui.Scale, Ui.Light, Ui.Bronze); }
        using (LinearGradientBrush b = new LinearGradientBrush(c, on ? Color.FromArgb(124, 70, 34) : Color.FromArgb(64, 42, 28), on ? Color.FromArgb(62, 32, 16) : Color.FromArgb(28, 18, 12), 90f)) g.FillEllipse(b, c);
        using (Pen p = new Pen(Color.FromArgb(200, Ui.Gold), Math.Max(1, Ui.Scale))) g.DrawEllipse(p, c);
        Swords(g, d.X + d.Width / 2f, d.Y + d.Height / 2f + (down ? Ui.S(1) : 0) - (note.Length > 0 ? Ui.S(3) : 0), Ui.S(note.Length > 0 ? 14 : 16));
        if (note.Length > 0)
        {
            Rectangle n = new Rectangle(d.X + Ui.S(9), d.Bottom - Ui.S(18), d.Width - Ui.S(18), Ui.S(18));
            using (GraphicsPath p = Ui.Cut(n, Ui.S(4))) { using (SolidBrush b = new SolidBrush(Ui.Night)) g.FillPath(b, p); using (Pen q = new Pen(ring, Math.Max(1, Ui.Scale))) g.DrawPath(q, p); }
            TextRenderer.DrawText(g, note, Ui.Tiny, n, Ui.Light, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }
        Rectangle k = Gear; using (SolidBrush b = new SolidBrush(Color.FromArgb(24, 17, 12))) g.FillEllipse(b, k);
        using (Pen p = new Pen(hotGear ? Ui.Light : Ui.Bronze, Math.Max(1, Ui.Scale))) g.DrawEllipse(p, k); Cog(g, k, hotGear ? Ui.Light : Ui.Gold);
    }
}

partial class MainForm
{
    FarmButton farm; bool farming, farmStop; int farmBeat;
    List<Box> FarmList() { List<Box> l = new List<Box>(); foreach (Box b in boxes) if (InUse(b) && Cfg.FarmOn[b.Index] && b.Ready && b.Alert == null) l.Add(b); return l; }
    static Shot Grab(Rectangle r) { using (Bitmap b = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb)) { using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size); return Shot.From(b); } }
    static Rectangle ClientOf(Box b) { Native.RECT c; Point p = Point.Empty; Native.GetClientRect(b.Hwnd, out c); Native.ClientToScreen(b.Hwnd, ref p); return new Rectangle(p, new Size(c.R, c.B)); }
    // Vrai si c'est bien cette box qui est visible a cet endroit de l'ecran : on ne clique jamais sur autre chose.
    static bool Mine(Box b, Point p) { return Native.GetAncestor(Native.WindowFromPoint(p), 2) == b.Hwnd; }
    static bool ReadOn(Box b, Point center)
    {
        int d = (int)(58 * b.Hit.Scale); return FarmFinder.IsOn(Grab(new Rectangle(center.X - d, center.Y - d, 2 * d + 1, 2 * d + 1)), new Point(d, d), b.Hit.Scale);
    }
    void FarmTick()
    {
        if (!Cfg.Farm) return;
        // le joueur a pu cliquer lui-meme sur le bouton du jeu : on relit l'etat de la box qu'il a sous les yeux
        if (!farming && ++farmBeat % 3 == 0)
            foreach (Box b in boxes) if (b.Ready && b.Hit != null && Native.GetForegroundWindow() == b.Hwnd && (b == Active && !grid || b.Detached))
            {
                Rectangle c = ClientOf(b); int d = (int)(58 * b.Hit.Scale); Point p = new Point(c.X + b.Hit.At.X, c.Y + b.Hit.At.Y); if (!c.Contains(p) || !Mine(b, p)) continue;
                FarmHit h = FarmFinder.Near(Grab(new Rectangle(p.X - d, p.Y - d, 2 * d + 1, 2 * d + 1)), new Point(d, d), b.Hit.Scale);
                if (h != null && h.On != b.Farming) { b.Farming = h.On; b.Slot.Invalidate(); }
            }
        FarmShow();
    }
    void FarmShow()
    {
        int n = 0; List<Box> l = FarmList(); foreach (Box b in l) if (b.Farming) n++;
        int st = n == 0 ? 0 : n == l.Count ? 2 : 1; bool stop = FarmWillStop(l);
        farm.Set(st, farming, n == 0 && !farming ? "" : n + " / " + l.Count, farming ? "Interrompre" : l.Count == 0 ? "Aucune box cochée n'est en jeu" : stop ? "Arrêter l'auto-farm sur les box cochées" : "Lancer l'auto-farm sur les box cochées");
    }
    // Arret seulement si toutes les box qui peuvent tourner tournent deja ; sinon on lance celles qui manquent.
    static bool FarmWillStop(List<Box> l) { int on = 0; foreach (Box b in l) if (b.Farming) on++; else if (!b.NoFarm) return false; return on > 0; }
    void FarmClick()
    {
        if (farming) { farmStop = true; return; } if (nudging) return;
        List<Box> l = FarmList();
        if (l.Count == 0) { Say("Aucune box cochée n'est en jeu. Lance tes box, ou choisis-les avec la petite roue."); return; }
        FarmRun(l, !FarmWillStop(l));
    }
    async void FarmRun(List<Box> l, bool on)
    {
        farming = true; farmStop = false; Toast.CloseFor("Auto-farm"); Point mouse = Cursor.Position; List<Box> todo = new List<Box>(), blind = new List<Box>(), bad = new List<Box>(); FarmShow();
        FarmLog("---- " + (on ? "lancer" : "arreter") + " sur " + l.Count + " box"); Veil veil = null; bool wasGrid = grid; Box was = Active; IntPtr front = Native.GetForegroundWindow();
        try
        {
            // 1. lire toutes les box en meme temps, sans les afficher
            Task<bool?>[] t = new Task<bool?>[l.Count]; for (int i = 0; i < t.Length; i++) t[i] = FarmLook(l[i]);
            await Task.WhenAll(t); if (exiting) return;
            for (int i = 0; i < t.Length; i++) if (t[i].Result == null) blind.Add(l[i]); else { l[i].NoFarm = false; l[i].Farming = t[i].Result.Value; l[i].Slot.Invalidate(); if (l[i].Farming != on) todo.Add(l[i]); }
            FarmShow();
            // 2. cliquer : une image fige l'ecran pendant que chaque box passe devant, dessous. Deux passages au plus.
            for (int pass = 0; pass < 2 && todo.Count > 0 && !farmStop && !minimized; pass++)
            {
                if (veil == null)
                {
                    Rectangle z = Bounds; if (WindowState == FormWindowState.Maximized) z.Intersect(Screen.FromControl(this).Bounds);
                    foreach (Box b in todo) if (!b.Detached) z = Rectangle.Union(z, new Rectangle(area.PointToScreen(Point.Empty), b.Play));
                    z.Intersect(SystemInformation.VirtualScreen); veil = new Veil(z); veil.Show(); veil.Update(); await Task.Delay(30);
                }
                foreach (Box b in todo.ToArray())
                {
                    if (farmStop || exiting || minimized) break;
                    if (!b.Ready) { todo.Remove(b); continue; }
                    if (pass > 0) { Shot s = await Peek(b.Hwnd); if (s != null && b.Ready) b.Farming = FarmFinder.IsOn(s, b.Back.At, b.Back.Scale); } // a pu reagir en retard
                    if (b.Farming != on) { bool r = await FarmHit1(b, on, mouse, veil); if (exiting) return; b.Farming = r; }
                    if (b.Farming == on) todo.Remove(b); b.Slot.Invalidate(); FarmShow();
                }
            }
            if (!farmStop) bad.AddRange(todo);
        }
        catch (Exception x) { FarmLog(x.ToString()); }
        if (exiting) return;
        if (veil != null && !minimized)
        {   // tout remettre en place sous l'image avant de la retirer
            LayoutBoxes(); if (!wasGrid && was != null && was.Ready) { FixZ(true); Native.SetForegroundWindow(was.Hwnd); } else { Native.SetForegroundWindow(front == Handle || !Native.IsWindow(front) ? Handle : front); FixZ(false); }
            await Task.Delay(160); if (exiting) return; if (wasGrid) FixZ(false);
        }
        if (veil != null) { veil.Close(); veil.Dispose(); }
        // 3. image en arriere-plan indisponible : ouvrir la box pour de bon
        bool opened = false;
        try
        {
            foreach (Box b in blind)
            {
                if (farmStop || exiting || minimized) break;
                if (!b.Ready) continue; if (b.Look == 1) { b.NoFarm = true; b.Farming = false; bad.Add(b); continue; } // image bien recue : le bouton n'y est pas
                opened = true; bool? r = await FarmOne(b, on, mouse); if (exiting) return; if (farmStop && r == null) break;
                FarmLog(Cfg.Names[b.Index] + " : ouverte en grand -> " + (r == null ? "bouton introuvable" : r == on ? "ok" : "sans effet")); b.NoFarm = r == null; b.Farming = r == true; if (r != on) bad.Add(b); b.Slot.Invalidate(); FarmShow();
            }
        }
        catch (Exception x) { FarmLog(x.ToString()); }
        farming = false; if (exiting) return;
        if (opened && !minimized) { if (wasGrid || was == null || !was.Ready) ShowGrid(); else SwitchTo(was); }
        FarmLog("fin"); FarmShow(); Cfg.Save(); List<string> names = new List<string>(); foreach (Box b in bad) names.Add(Cfg.Names[b.Index]);
        if (bad.Count > 0) Toast.Show(Screen.FromControl(this), "Auto-farm", (bad.Count == 1 ? "Sans réponse : " : bad.Count + " box sans réponse : ") + string.Join(", ", names.ToArray()), false, null, null, null);
    }
    // Depannage : trace ecrite seulement si un fichier journal.txt existe deja a cote du programme.
    static void FarmLog(string t) { string f = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "journal.txt"); if (BuildInfo.Version != "1.10.9" && !File.Exists(f)) return; try { File.AppendAllText(f, DateTime.Now.ToString("HH:mm:ss.fff ") + t + "\r\n"); } catch (Exception) { } }
    // Image d'une box a la taille reelle du jeu, meme cachee. Si Windows ne la donne pas et que la box est devant, on la lit a l'ecran.
    Task<Bitmap> Snap(IntPtr h)
    {
        bool front = !farming && Native.GetForegroundWindow() == h; return Task.Run(delegate
        {
            Bitmap b = Native.Picture(h); if (!front || b != null && !Dark(b)) return b; if (b != null) b.Dispose();
            Native.RECT c; Point p = Point.Empty; Native.GetClientRect(h, out c); Native.ClientToScreen(h, ref p); if (c.R < 120 || c.B < 120) return null;
            b = new Bitmap(c.R, c.B, PixelFormat.Format32bppRgb); using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(p, Point.Empty, b.Size); return Native.Real(b, Native.Stretch(h));
        });
    }
    static bool Dark(Bitmap b) { for (int y = 1; y < 24; y++) for (int x = 1; x < 24; x++) { Color c = b.GetPixel(b.Width * x / 24, b.Height * y / 24); if (c.R + c.G + c.B > 24) return false; } return true; }
    async Task<Shot> Peek(IntPtr h) { using (Bitmap b = await Snap(h)) return b == null ? null : await Task.Run(delegate { return Shot.From(b); }); }
    // Affichage du PC : taille des textes de Windows et agrandissement du jeu. S'il change, les mesures memorisees sont refaites.
    void CheckDisplay(IntPtr h) { string d = (int)Math.Round(Ui.Scale * 100) + "/" + (int)Math.Round(Native.Stretch(h) * 100); if (d == Cfg.Display) return; FarmLog("affichage " + d + " (avant : " + Cfg.Display + ")"); Cfg.Display = d; Cfg.Zoom = 1; Cfg.FarmScale = 0; foreach (Box b in boxes) b.Hit = b.Back = null; Cfg.Save(); }
    void Learn(double zoom) { if (Math.Abs(zoom - Cfg.Zoom) > .005) { Cfg.Zoom = zoom; FarmLog("taille des boutons : x" + zoom); Cfg.Save(); } }
    // Etat de l'auto-farm lu sans afficher la box. null : illisible. Box.Look = 1 si l'image est bonne mais sans bouton.
    async Task<bool?> FarmLook(Box b)
    {
        string name = Cfg.Names[b.Index]; IntPtr h = b.Hwnd; b.Look = 0; double k = Native.Stretch(h); CheckDisplay(h);
        if (Native.IsIconic(h)) return null; bool other = false; foreach (Box x in boxes) if (x != b && x.Back != null) other = true;
        for (int i = 0; i < 2; i++)
        {
            Shot s = await Peek(h); if (s == null || exiting || h != b.Hwnd) { FarmLog(name + " : pas d'image"); return null; }
            float max = 0; foreach (float q in s.G) if (q > max) max = q; if (max < 8) { FarmLog(name + " : image noire"); return null; }
            double known = i == 0 || other ? Cfg.Zoom : 0; FarmHit last = b.Back, hit = await Task.Run(delegate { return FarmFinder.Find(s, last, known); }); if (exiting || h != b.Hwnd) return null;
            if (hit == null) { b.Look = 1; b.Back = null; await Task.Delay(120); continue; } // effet a l'ecran devant le bouton ? deuxieme lecture
            b.Look = 2; b.Back = hit; Learn(hit.Scale); FarmLog(name + " : bouton " + (hit.On ? "allume" : "eteint") + " en " + hit.At + " x" + hit.Scale + " score " + hit.Score.ToString("0.00") + ", image " + s.W + "x" + s.H + ", echelle " + k); return hit.On;
        }
        FarmLog(name + " : bouton introuvable"); return null;
    }
    // Met la box devant, sous l'image figee, clique avec la vraie souris et rend l'etat obtenu.
    async Task<bool> FarmHit1(Box b, bool on, Point mouse, Veil veil)
    {
        string name = Cfg.Names[b.Index]; IntPtr h = b.Hwnd; uint keep = Native.NOMOVE | Native.NOSIZE;
        if (!b.Detached) { Rectangle c0 = ClientOf(b); Point want = area.PointToScreen(Point.Empty); if (c0.Location != want) Native.Pos(h, IntPtr.Zero, new Rectangle(want, Size.Empty), Native.NOZORDER | Native.NOSIZE); } // rangee hors de l'ecran
        Native.SetForegroundWindow(h); double f = Native.Stretch(h); Point p = Point.Empty; bool there = false;
        for (int i = 0; i < 16 && !there; i++)
        {
            await Task.Delay(50); if (exiting || !b.Ready) return b.Farming;
            Rectangle c = ClientOf(b); p = new Point(c.X + (int)Math.Round(b.Back.At.X * f), c.Y + (int)Math.Round(b.Back.At.Y * f)); there = Mine(b, p) && Native.GetForegroundWindow() == h;
            if (!there && i % 4 == 3) { Native.Pos(h, veil.Handle, Rectangle.Empty, keep); Native.Pos(h, new IntPtr(-2), Rectangle.Empty, keep); Native.SetForegroundWindow(h); }
        }
        if (!there) { FarmLog(name + " : impossible de la mettre devant, devant=" + (Native.GetForegroundWindow() == h) + " visible=" + Mine(b, p)); return b.Farming; }
        await Task.Delay(120); there = false; // le jeu reprend la main sur la souris
        for (int k = 0; k < 10 && !there; k++) { Native.Mouse(Native.Move, p); await Task.Delay(50); if (exiting || !b.Ready) return b.Farming; there = Mine(b, p) && Math.Abs(Cursor.Position.X - p.X) + Math.Abs(Cursor.Position.Y - p.Y) <= 12; }
        if (!there) { FarmLog(name + " : souris pas en place " + Cursor.Position + " voulu " + p + " visible=" + Mine(b, p)); return b.Farming; }
        bool sw = SystemInformation.MouseButtonsSwapped, now = !on;
        Native.Mouse(sw ? 8 : 2, p); await Task.Delay(60); Native.Mouse(sw ? 16 : 4, p); await Task.Delay(80); Native.Mouse(Native.Move, mouse);
        for (int i = 0; i < 10 && now != on; i++) { Shot s = await Peek(h); if (exiting || h != b.Hwnd) return b.Farming; if (s != null) now = FarmFinder.IsOn(s, b.Back.At, b.Back.Scale); if (now != on) await Task.Delay(80); }
        FarmLog(name + " : clic en " + p + (now == on ? " ok" : " sans effet")); return now;
    }
    // Affiche la box, trouve le bouton, clique s'il n'est pas deja dans l'etat voulu, puis verifie. null : bouton introuvable.
    async Task<bool?> FarmOne(Box b, bool on, Point mouse)
    {
        SwitchTo(b); FarmHit hit = null; Rectangle c = Rectangle.Empty;
        for (int i = 0; i < 4 && hit == null; i++)
        {
            await Task.Delay(i == 0 ? 180 : 250); if (exiting || farmStop || !b.Ready) return null;
            c = ClientOf(b); Rectangle seen = Rectangle.Intersect(c, SystemInformation.VirtualScreen); if (seen.Width < 120 || seen.Height < 120 || Native.GetForegroundWindow() != b.Hwnd) { SwitchTo(b); continue; }
            Shot s = Grab(c); FarmHit last = b.Hit; double known = i < 3 ? Cfg.FarmScale : 0; if (known == 0 && i > 0 && i < 3 && Cfg.FarmScale == 0) continue; // recherche complete, plus longue : au premier et au dernier essai
            hit = await Task.Run(delegate { return FarmFinder.Find(s, last, known); });
        }
        if (hit == null || exiting || !b.Ready) return null;
        b.Hit = hit; Cfg.FarmScale = hit.Scale; bool now = hit.On; Point p = new Point(c.X + hit.At.X, c.Y + hit.At.Y);
        bool sw = SystemInformation.MouseButtonsSwapped;
        for (int i = 0; i < 2 && now != on; i++)
        {
            for (int k = 0; k < 20 && !Mine(b, p); k++) { if (k % 5 == 0 && !b.Detached && !grid && Active == b) FixZ(true); await Task.Delay(60); if (exiting || !b.Ready) return now; } // L2 Hub vient de recevoir le clic : la box doit repasser devant
            if (farmStop || ClientOf(b) != c || Native.GetForegroundWindow() != b.Hwnd || !Mine(b, p)) return now;
            bool there = false; // si le joueur bouge la souris au meme moment, on insiste un peu plutot que de cliquer a cote
            for (int k = 0; k < 10 && !there; k++) { Native.Mouse(Native.Move, p); await Task.Delay(50); if (exiting || !b.Ready) return now; there = Mine(b, p) && Math.Abs(Cursor.Position.X - p.X) + Math.Abs(Cursor.Position.Y - p.Y) <= 12; }
            if (!there) return now;
            Native.Mouse(sw ? 8 : 2, p); await Task.Delay(50); Native.Mouse(sw ? 16 : 4, p); await Task.Delay(70);
            Native.Mouse(Native.Move, mouse); // la souris revient ou elle etait
            for (int k = 0; k < 16 && now != on; k++) { await Task.Delay(100); if (exiting || !b.Ready) return now; now = ReadOn(b, p); }
        }
        return now;
    }
    void FarmBoxes()
    {
        List<Box> l = new List<Box>(); foreach (Box b in boxes) if (InUse(b)) l.Add(b);
        int rows = (l.Count + 1) / 2;
        using (GDialog f = new GDialog("Auto-farm", 440, 112 + rows * 34 + 58))
        {
            f.Text0("Box à lancer et à arrêter ensemble avec le bouton rond :", 24, 12, 392, 24, Ui.Muted); GCheck[] c = new GCheck[l.Count];
            for (int i = 0; i < l.Count; i++) { c[i] = new GCheck(Cfg.Names[l[i].Index]); c[i].Checked = Cfg.FarmOn[l[i].Index]; f.Put(c[i], 24 + i % 2 * 200, 44 + i / 2 * 34, 190, 28); }
            GButton all = f.Btn("Toutes", false, 24, 56 + rows * 34, 96), none = f.Btn("Aucune", false, 128, 56 + rows * 34, 96);
            all.Click += delegate { foreach (GCheck x in c) x.Checked = true; }; none.Click += delegate { foreach (GCheck x in c) x.Checked = false; };
            f.Buttons("Enregistrer", "Annuler"); if (f.ShowDialog(this) != DialogResult.OK) return;
            for (int i = 0; i < l.Count; i++) Cfg.FarmOn[l[i].Index] = c[i].Checked; Cfg.Save(); FarmShow();
        }
    }
}

// Image figee de l'ecran, au-dessus de tout, que la souris traverse : cache le passage des box pendant les clics.
class Veil : Form
{
    readonly Bitmap shot;
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { CreateParams c = base.CreateParams; c.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80 | 0x8; return c; } } // superposee, traversee par les clics, jamais active, hors barre des taches, toujours devant
    public Veil(Rectangle r)
    {
        shot = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb); using (Graphics g = Graphics.FromImage(shot)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
        AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; DoubleBuffered = true; Bounds = r;
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.SetLayeredWindowAttributes(Handle, 0, 255, 2); }
    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { e.Graphics.DrawImageUnscaled(shot, 0, 0); }
    protected override void Dispose(bool d) { base.Dispose(d); if (d) shot.Dispose(); }
}
