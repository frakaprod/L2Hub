// Personnages de chaque compte : L2 Hub decoupe les bannieres de l'ecran de selection et les montre telles quelles dans le menu.
// Rien n'est lu lettre par lettre : un personnage est reconnu a l'image de son pseudo.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

class Perso
{
    public string Id = ""; public Bitmap Img; public int Row; public bool Lit; // Row : rang a l'ecran ; Lit : encadre en dore, donc selectionne
    float[] level; // jaune de chaque point du pseudo, de 0 a 1
    const int NX = 140, NY = 55, NW = 180, NH = 26; // place du pseudo dans l'image decoupee
    static float Yellow(Color c) { return Math.Max(0, Math.Min(1, (Math.Min(c.R, c.G * 1.15f) - c.B * 1.1f - 20) / 130f)); }
    public void Read() { level = new float[NW * NH]; for (int y = 0; y < NH; y++) for (int x = 0; x < NW; x++) level[y * NW + x] = Yellow(Img.GetPixel(NX + x, NY + y)); }
    public int Ink { get { int n = 0; foreach (float v in level) if (v > .55f) n++; return n; } }
    // Points nets de l'un sans equivalent chez l'autre, a un pixel pres. Deux pseudos differents, meme d'un seul chiffre, en ont bien plus.
    static int Lost(Perso a, Perso b, int dy)
    {
        int n = 0; for (int y = 1; y < NH - 1; y++) for (int x = 1; x < NW - 1; x++) if (a.level[y * NW + x] > .7f)
        {
            bool ok = false; for (int j = -1; j <= 1 && !ok; j++) for (int i = -1; i <= 1 && !ok; i++) { int yy = y + dy + j; if (yy >= 0 && yy < NH && b.level[yy * NW + x + i] > .3f) ok = true; }
            if (!ok) n++;
        }
        return n;
    }
    static float Gap(Perso a, Perso b, int dy)
    {
        double s = 0, t = 0; for (int y = 1; y < NH - 1; y++) for (int x = 0; x < NW; x++) { float p = a.level[y * NW + x], q = b.level[(y + dy) * NW + x]; s += (p - q) * (p - q); t += p * p + q * q; }
        return t < 1 ? 1 : (float)(s / t);
    }
    // 0 : identiques. Au-dessus de Same : deux personnages differents.
    public static float Far(Perso a, Perso b) { float m = 9; for (int dy = -1; dy <= 1; dy++) { float g = Gap(a, b, dy) + .05f * (Lost(a, b, dy) + Lost(b, a, -dy)); if (g < m) m = g; } return m; }
    public const float Same = .12f;
    // Ressemblance entre ce pseudo et celui du panneau central, ecrit un peu plus gros. 1 : identique.
    public double On(float[] title, int w, int h)
    {
        int x0 = NW, x1 = -1, y0 = NH, y1 = -1; for (int y = 0; y < NH; y++) for (int x = 0; x < NW; x++) if (level[y * NW + x] > .5f) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
        if (x1 < 0) return 0; double best = 0;
        foreach (double z in new double[] { 1.16, 1.2, 1.24, 1.28 })
        {
            int tw = (int)((x1 - x0 + 1) * z) + 2, th = (int)((y1 - y0 + 1) * z) + 2; if (tw >= w || th >= h) continue; double[] m = new double[tw * th]; double sum = 0, sq = 0;
            for (int y = 0; y < th; y++) for (int x = 0; x < tw; x++) { double fx = x0 + (x - .5) / z, fy = y0 + (y - .5) / z; int ix = (int)Math.Floor(fx), iy = (int)Math.Floor(fy); double v = 0; for (int j = 0; j < 2; j++) for (int i = 0; i < 2; i++) if (ix + i >= 0 && iy + j >= 0 && ix + i < NW && iy + j < NH) v += level[(iy + j) * NW + ix + i] * (i == 0 ? 1 - fx + ix : fx - ix) * (j == 0 ? 1 - fy + iy : fy - iy); m[y * tw + x] = v; sum += v; }
            for (int i = 0; i < m.Length; i++) { m[i] -= sum / m.Length; sq += m[i] * m[i]; }
            // le pseudo est centre dans le panneau : inutile de chercher ailleurs
            for (int oy = 0; oy + th <= h; oy++) for (int ox = Math.Max(0, (w - tw) / 2 - 8); ox <= (w - tw) / 2 + 8 && ox + tw <= w; ox++)
            {
                double a = 0, b = 0, c = 0; for (int y = 0; y < th; y++) for (int x = 0; x < tw; x++) { double q = title[(oy + y) * w + ox + x]; a += q * m[y * tw + x]; b += q; c += q * q; }
                // ce qui depasse a gauche et a droite compte contre : « Ana » ne doit pas passer pour « Yana »
                double extra = 0; for (int y = 0; y < th; y++) for (int d = 1; d <= 22; d++) { if (ox - d >= 0) { double q = title[(oy + y) * w + ox - d]; extra += q * q; } if (ox + tw + d - 1 < w) { double q = title[(oy + y) * w + ox + tw + d - 1]; extra += q * q; } }
                double v = c + extra - b * b / m.Length; if (v > .5) best = Math.Max(best, a / Math.Sqrt(v * sq));
            }
        }
        return best;
    }
    public const int TW = 320, TH = 34;
    // Zone du pseudo central ; start : milieu du bouton Start, auquel le panneau est accroche.
    public static float[] Title(Bitmap b, Point start) { float[] t = new float[TW * TH]; int x0 = start.X - TW / 2, y0 = start.Y - 153; for (int y = 0; y < TH; y++) for (int x = 0; x < TW; x++) if (x0 + x >= 0 && y0 + y >= 0 && x0 + x < b.Width && y0 + y < b.Height) t[y * TW + x] = Yellow(b.GetPixel(x0 + x, y0 + y)); return t; }
}

static class Roster
{
    static readonly Dictionary<string, List<Perso>> cache = new Dictionary<string, List<Perso>>();
    static string Root { get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "L2Hub"), "persos"); } }
    static string Dir(string acc) { return Path.Combine(Root, acc); }
    public static List<Perso> Of(string acc)
    {
        List<Perso> l; if (cache.TryGetValue(acc, out l)) return l; l = new List<Perso>();
        try { foreach (string id in File.ReadAllLines(Path.Combine(Dir(acc), "liste.txt"))) { string f = Path.Combine(Dir(acc), id + ".png"); if (!File.Exists(f)) continue; Perso p = new Perso(); p.Id = id; using (MemoryStream ms = new MemoryStream(File.ReadAllBytes(f))) using (Bitmap b = new Bitmap(ms)) p.Img = new Bitmap(b); p.Read(); l.Add(p); } } catch (Exception) { }
        cache[acc] = l; return l;
    }
    // Personnage a connecter pour ce compte ; vide : s'arreter a la selection.
    public static string Choice(string acc) { try { return File.ReadAllText(Path.Combine(Dir(acc), "choix.txt")).Trim(); } catch (Exception) { return ""; } }
    public static void Choose(string acc, string id) { try { Directory.CreateDirectory(Dir(acc)); File.WriteAllText(Path.Combine(Dir(acc), "choix.txt"), id); } catch (Exception) { } }
    public static void Forget(string acc) { cache.Remove(acc); try { Directory.Delete(Dir(acc), true); } catch (Exception) { } }
    // Remplace la liste par celle vue dans le jeu. Un personnage deja connu garde son identifiant, meme s'il a change de place ou de niveau.
    public static string Update(string acc, List<Perso> now)
    {
        List<Perso> old = new List<Perso>(Of(acc)); int fresh = 0;
        foreach (Perso p in now) p.Id = "";
        while (true)
        {   // les paires les plus ressemblantes d'abord
            Perso a = null, b = null; float m = Perso.Same; foreach (Perso p in now) if (p.Id == "") foreach (Perso o in old) { float g = Perso.Far(p, o); if (g < m) { m = g; a = p; b = o; } }
            if (a == null) break; a.Id = b.Id; old.Remove(b);
        }
        foreach (Perso p in now) if (p.Id == "") { p.Id = Guid.NewGuid().ToString("N").Substring(0, 12); fresh++; }
        try
        {
            Directory.CreateDirectory(Dir(acc)); List<string> ids = new List<string>(); foreach (Perso p in now) { ids.Add(p.Id); p.Img.Save(Path.Combine(Dir(acc), p.Id + ".png"), ImageFormat.Png); }
            File.WriteAllLines(Path.Combine(Dir(acc), "liste.txt"), ids.ToArray()); foreach (Perso o in old) File.Delete(Path.Combine(Dir(acc), o.Id + ".png"));
        }
        catch (Exception) { }
        cache[acc] = now; return now.Count + " perso(s), " + fresh + " nouveau(x), " + old.Count + " disparu(s)";
    }

    // ---------- Lecture de l'ecran de selection ----------
    public const int Rows = 7, Step10 = 1012, IW = 322, IH = 82; // sept bannieres, une tous les 101,2 pixels
    static int Y(int top, int row) { return top + (int)Math.Round(row * Step10 / 10.0); }
    public static Point Spot(int w, int top, int row) { return new Point(w - 150, Y(top, row) + 30); }
    // Hauteur de la premiere banniere, d'apres les sept cadres empiles a droite. -1 : pas de liste a l'ecran.
    public static int Top(Shot s)
    {
        if (s.W < 500 || s.H < 300) return -1; float[] e = new float[s.H]; int x0 = s.W - 330, x1 = s.W - 8;
        for (int y = 1; y < s.H; y++) { float t = 0; for (int x = x0; x < x1; x++) t += Math.Min(60, Math.Abs(s.G[y * s.W + x] - s.G[(y - 1) * s.W + x])); e[y] = t / (x1 - x0); }
        float all = 0; foreach (float v in e) all += v; all /= s.H; double best = 0; int at = -1; double[] score = new double[s.H];
        for (int top = 10; top < s.H - 190; top++)
        {
            double t = 0; int n = 0; for (int r = 0; r < Rows; r++) foreach (int off in new int[] { 0, 88 }) { int y = Y(top, r) + off; if (y + 1 >= s.H) continue; n++; t += Math.Max(e[y], Math.Max(e[y - 1], e[y + 1])); }
            score[top] = n < 4 ? 0 : t / n; if (score[top] > best) { best = score[top]; at = top; }
        }
        if (best <= 2.2 * all + 4) return -1;
        // le cadre dore d'une banniere peut faire preferer la ligne suivante : on remonte tant que l'empilement tient. Une ligne de trop est sans effet, elle est vide.
        while (true) { int up = -1; for (int y = at - 103; y <= at - 99; y++) if (y >= 10 && score[y] > .6 * best && (up < 0 || score[y] > score[up])) up = y; if (up < 0) break; at = up; }
        return at;
    }
    public static List<Perso> Scan(Bitmap b, out int top)
    {
        Shot s = Shot.From(b); top = Top(s); List<Perso> l = new List<Perso>(); if (top < 0) return l;
        for (int r = 0; r <= Rows; r++)
        {
            int y = Y(top, r); if (y + 4 + IH > b.Height) break; Perso p = new Perso(); p.Row = r; p.Img = new Bitmap(IW, IH, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(p.Img)) g.DrawImage(b, new Rectangle(0, 0, IW, IH), b.Width - 329, y + 3, IW, IH, GraphicsUnit.Pixel);
            p.Read(); if (p.Ink < 10) { p.Img.Dispose(); continue; } // emplacement vide
            int gold = 0; for (int x = b.Width - 320; x < b.Width - 20; x += 2) { bool hit = false; foreach (int yy in new int[] { y - 2, y - 1, y, y + 1, y + 2, y + 3 }) { if (yy < 0) continue; Color c = b.GetPixel(x, yy); if (c.R > 105 && c.G > 85 && c.R - c.B > 60 && c.G - c.B > 45) hit = true; } if (hit) gold++; }
            p.Lit = gold > 105; l.Add(p);
        }
        return l;
    }
}

// Banniere du jeu dans le sous-menu d'un compte.
class PersoItem : ToolStripMenuItem
{
    readonly Perso who; readonly bool last;
    public PersoItem(Perso p, bool l, EventHandler go) : base(" ", null, go) { who = p; last = l; AutoSize = false; Size = new Size(Ui.S(236), Ui.S(64)); }
    public override Size GetPreferredSize(Size c) { return new Size(Ui.S(236), Ui.S(64)); }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; Rectangle r = new Rectangle(Ui.S(5), Ui.S(3), Width - Ui.S(10), Height - Ui.S(6));
        using (SolidBrush b = new SolidBrush(Ui.Leather)) g.FillRectangle(b, 0, 0, Width, Height); g.DrawImage(who.Img, r);
        if (!Selected && !last) using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(b, r);
        using (Pen p = new Pen(Selected ? Ui.Light : last ? Ui.Gold : Ui.Bronze, (Selected || last ? 2 : 1) * Ui.Scale)) g.DrawRectangle(p, r);
    }
}

partial class MainForm
{
    void AddPersos(ToolStripMenuItem i, Account a, MethodInvoker go)
    {
        List<Perso> l = Roster.Of(a.Id); if (l.Count == 0) return; string last = Roster.Choice(a.Id); ToolStripDropDownMenu d = (ToolStripDropDownMenu)i.DropDown; d.Renderer = new ToolStripProfessionalRenderer(new MenuColors()); d.Font = Ui.Body; d.ForeColor = Ui.Parchment; d.ShowImageMargin = false; d.MinimumSize = new Size(Ui.S(236) + 4, 0); // sinon Windows cale la largeur sur le texte et coupe les bannieres
        foreach (Perso x in l) { Perso p = x; i.DropDownItems.Add(new PersoItem(p, p.Id == last, delegate { Roster.Choose(a.Id, p.Id); go(); })); }
        i.DropDownItems.Add(new ToolStripSeparator()); i.DropDownItems.Add("S'arrêter à la sélection" + (last == "" ? "  (dernier choix)" : ""), null, delegate { Roster.Choose(a.Id, ""); go(); });
    }
    // Image de la box ramenee a la taille d'origine des boutons du jeu.
    async Task<Bitmap> Plain(IntPtr h) { Bitmap b = await Snap(h); return b == null ? null : Math.Abs(Cfg.Zoom - 1) < .01 ? b : Cfg.Zoom > 1 ? Native.Real(b, Cfg.Zoom) : b; }
    // Lit : seule banniere encadree, -1 s'il y en a plusieurs (survol) ou aucune. Who : rang du perso dont le pseudo est affiche au centre, donc vraiment selectionne ; -1 si illisible.
    class Seen { public List<Perso> List; public int Top, W, H, Who = -1; public string Marks = ""; public int Lit { get { int r = -1; foreach (Perso p in List) if (p.Lit) { if (r >= 0) return -1; r = p.Row; } return r; } } }
    async Task<Seen> Look(IntPtr h)
    {
        using (Bitmap b = await Plain(h))
        {
            if (b == null) return null; Seen s = new Seen(); s.W = b.Width; s.H = b.Height;
            await Task.Run(delegate
            {
                s.List = Roster.Scan(b, out s.Top); if (s.Top < 0) return; Sight v = Sight.Find(Shot.From(b), "start", 1, true); if (v == null) return;
                float[] t = Perso.Title(b, v.At); double best = 0, next = 0; foreach (Perso p in s.List) { double q = p.On(t, Perso.TW, Perso.TH); s.Marks += (p.Lit ? " *" : " ") + q.ToString("0.00"); if (q > best) { next = best; best = q; s.Who = p.Row; } else if (q > next) next = q; } if (best < .6 || best - next < .01) s.Who = -1;
            });
            return s.Top < 0 ? null : s;
        }
    }
    // Version d'essai : garde l'image de la liste et du panneau central pour comprendre ce que le jeu a fait.
    async Task Keep(Box b, IntPtr h, string name)
    {
        if (BuildInfo.Version != "1.10.9") return;
        try { using (Bitmap i = await Snap(h)) { if (i == null) return; string d = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "journal-images"); Directory.CreateDirectory(d); using (Bitmap c = new Bitmap(700, 420, PixelFormat.Format24bppRgb)) { using (Graphics g = Graphics.FromImage(c)) { g.DrawImage(i, new Rectangle(0, 0, 350, 420), i.Width - 350, 70, 350, 420, GraphicsUnit.Pixel); g.DrawImage(i, new Rectangle(350, 0, 350, 260), i.Width / 2 - 175, i.Height - 260, 350, 260, GraphicsUnit.Pixel); } c.Save(Path.Combine(d, "box" + (b.Index + 1) + " " + name + ".png"), ImageFormat.Png); } } } catch (Exception) { }
    }
    static bool Alike(Seen a, Seen b) { if (a == null || b == null || a.List.Count != b.List.Count || a.Lit != b.Lit || a.Who != b.Who) return false; for (int i = 0; i < a.List.Count; i++) if (a.List[i].Row != b.List[i].Row || Perso.Far(a.List[i], b.List[i]) > Perso.Same) return false; return true; }
    // Ecran de selection : met la liste du compte a jour, puis connecte le personnage choisi.
    async Task PickPerso(Box b, IntPtr h)
    {
        string who = Cfg.Names[b.Index], acc = b.Acct; Seen s = null, n; await Awake(h);
        for (int i = 0; i < 24; i++) { await Task.Delay(350); if (exiting || h != b.Hwnd || b.Step != 5) return; n = await Look(h); if (Alike(s, n) && (n.List.Count > 0 || i > 12)) { s = n; break; } s = n; if (i == 23) s = null; } // deux lectures identiques : les personnages ont fini d'apparaitre
        if (s == null) { FarmLog(who + " : liste des personnages illisible"); EndLogin(b, Roster.Choice(acc) == "" ? null : "Persos non reconnus : choisis à la main"); return; }
        FarmLog(who + " : " + Roster.Update(acc, s.List) + ", liste a " + s.Top + ", selection au rang " + s.Lit);
        string want = Roster.Choice(acc); if (want == "") { EndLogin(b, null); return; }
        Perso p = null; foreach (Perso x in s.List) if (x.Id == want) p = x; if (p == null) { Roster.Choose(acc, ""); EndLogin(b, "Ce perso n'est plus sur le compte"); return; }
        FarmLog(who + " : pseudo au centre, rang " + s.Who + " (" + s.Marks.Trim() + "), voulu " + p.Row); int from = Cfg.PersoWay; bool touched = false;
        for (int t = -1; t < Ways && !Picked(s, p.Row, touched); t++)
        {
            int way = t < 0 ? from : t; if (way < 0 || t >= 0 && way == from) continue; touched = true;
            s = await Select(b, h, p.Row, s, way); if (exiting || h != b.Hwnd || b.Step != 5) return; if (s == null) { FarmLog(who + " : l'ecran a change"); EndLogin(b, null); return; }
            bool ok = Picked(s, p.Row, true); FarmLog(who + " : selection, facon " + (way + 1) + (ok ? " ok" : " sans effet") + " (" + s.Marks.Trim() + ")"); if (ok && way != from) { Cfg.PersoWay = way; Cfg.Save(); }
        }
        if (!Picked(s, p.Row, touched)) { EndLogin(b, "Perso non sélectionné : choisis-le à la main"); return; }
        for (int i = 0; i < 3; i++)
        {
            FarmLog(who + " : entree en jeu, validation " + (i + 1)); Native.PostKey(h, 0x0D);
            for (int j = 0; j < 12; j++) { await Task.Delay(400); if (exiting || h != b.Hwnd || b.Step != 5) return; n = await Look(h); if (n == null) { EndLogin(b, null); return; } if (n.Who >= 0 && n.Who != p.Row) { EndLogin(b, "Sélection changée : continue à la main"); return; } }
        }
        EndLogin(b, "Perso sélectionné : valide à la main");
    }
    // Le bon perso est-il vraiment selectionne ? Le pseudo du centre fait foi. S'il est illisible, on n'accepte que la selection d'origine du jeu, jamais le resultat d'un clic.
    static bool Picked(Seen s, int row, bool touched) { return s.Who >= 0 ? s.Who == row && (s.Lit == row || s.Lit < 0) : !touched && s.Lit == row; }
    const int Ways = 5;
    // Le jeu suit la position donnee par message, mais lit le bouton sur la vraie souris. On separe donc les deux : la position part par message,
    // et l'appui est simule sans deplacer le pointeur, pendant qu'une fenetre invisible placee dessous l'absorbe.
    // 1 : box en arriere-plan. 2 a 5 : box active un court instant, sous une image figee. Rend l'ecran obtenu, ou null s'il a disparu.
    async Task<Seen> Select(Box b, IntPtr h, int row, Seen s, int way)
    {
        Point c = Roster.Spot(s.W, s.Top, row), away = new Point(s.W / 2, s.H / 3); double z = Cfg.Zoom > 1.01 ? Cfg.Zoom : 1; c = new Point((int)(c.X * z), (int)(c.Y * z)); away = new Point((int)(away.X * z), (int)(away.Y * z)); int had = s.Who;
        for (int i = 0; i < 600 && (Native.IdleMs() < 500 || Native.ButtonDown()); i++) { await Task.Delay(100); if (exiting || h != b.Hwnd || b.Step != 5) return s; } // le joueur est occupe : on attend une pause d'une demi-seconde
        if (way == 0) await Press(h, c, away, 260, true);
        else if (way == 1) await InFront(b, h, delegate { return Press(h, c, away, 200, true); });
        else if (way == 2) await InFront(b, h, delegate { return Press(h, c, away, 200, false); });
        else if (way == 3) await InFront(b, h, async delegate { await Press(h, c, away, 120, true); await Task.Delay(150); await Press(h, c, away, 120, true); });
        else await InFront(b, h, async delegate { await Task.Delay(500); await Press(h, c, away, 450, false); });
        s = await Settle(h, row, had); await Keep(b, h, "geste " + (way + 1)); return s;
    }
    // told : annoncer aussi l'appui par message.
    async Task Press(IntPtr h, Point c, Point away, int hold, bool told)
    {
        using (Catcher k = new Catcher())
        {
            k.Show(); k.Follow(); Native.Post(h, 0x200, 0, new Point(c.X - 6, c.Y)); await Task.Delay(90); Native.Post(h, 0x200, 0, c); await Task.Delay(140);
            k.Follow(); await Task.Delay(20); if (Native.ButtonDown() || Native.WindowFromPoint(Cursor.Position) != k.Handle) { FarmLog("  appui annule, pointeur non couvert"); return; } // jamais de clic ailleurs que dans notre fenetre
            bool sw = SystemInformation.MouseButtonsSwapped; Native.Mouse(sw ? 8 : 2, Point.Empty);
            try { if (told) Native.Post(h, 0x201, 1, c); for (int t = 0; t < hold; t += 40) { await Task.Delay(40); Native.Post(h, 0x200, 1, c); k.Follow(); } }
            finally { Native.Mouse(sw ? 16 : 4, Point.Empty); }
            if (told) Native.Post(h, 0x202, 0, c); await Task.Delay(130); Native.Post(h, 0x200, 0, away); await Task.Delay(40); FarmLog("  appui absorbe : " + k.Got);
        }
    }
    // Attend que le pseudo du centre ait change et soit stable.
    async Task<Seen> Settle(IntPtr h, int row, int was)
    {
        Seen s = null, last = null; int none = 0;
        for (int i = 0; i < 7; i++) { await Task.Delay(220); await Awake(h); s = await Look(h); if (s == null) { if (++none >= 3) return null; continue; } if (s.Who >= 0 && s.Who != was && last != null && last.Who == s.Who && last.Lit == s.Lit) return s; last = s; }
        return last;
    }
}

// Petite fenetre invisible sous le pointeur : recoit l'appui simule a la place de ce qui se trouve dessous. Ne prend jamais la main.
class Catcher : Form
{
    public int Got;
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { CreateParams c = base.CreateParams; c.ExStyle |= 0x80000 | 0x08000000 | 0x80 | 0x8; return c; } }
    public Catcher() { AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; BackColor = Color.Black; Bounds = Around(); }
    static Rectangle Around() { Point p = Cursor.Position; return new Rectangle(p.X - 150, p.Y - 150, 300, 300); }
    public void Follow() { Native.Pos(Handle, new IntPtr(-1), Around(), 0x10); } // suit le pointeur, devant tout, sans s'activer
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.SetLayeredWindowAttributes(Handle, 0, 1, 2); }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; } // cliquer dessus ne l'active pas
        if (m.Msg == 0x201 || m.Msg == 0x204) Got++; if (m.Msg >= 0x201 && m.Msg <= 0x209) return; base.WndProc(ref m);
    }
}
