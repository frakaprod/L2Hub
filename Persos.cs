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
        List<Perso> l = Roster.Of(a.Id); if (l.Count == 0) return; string last = Roster.Choice(a.Id); ToolStripDropDownMenu d = (ToolStripDropDownMenu)i.DropDown; d.Renderer = new ToolStripProfessionalRenderer(new MenuColors()); d.Font = Ui.Body; d.ForeColor = Ui.Parchment; d.ShowImageMargin = false;
        foreach (Perso x in l) { Perso p = x; i.DropDownItems.Add(new PersoItem(p, p.Id == last, delegate { Roster.Choose(a.Id, p.Id); go(); })); }
        i.DropDownItems.Add(new ToolStripSeparator()); i.DropDownItems.Add("S'arrêter à la sélection" + (last == "" ? "  (dernier choix)" : ""), null, delegate { Roster.Choose(a.Id, ""); go(); });
    }
    // Image de la box ramenee a la taille d'origine des boutons du jeu.
    async Task<Bitmap> Plain(IntPtr h) { Bitmap b = await Snap(h); return b == null ? null : Math.Abs(Cfg.Zoom - 1) < .01 ? b : Cfg.Zoom > 1 ? Native.Real(b, Cfg.Zoom) : b; }
    class Seen { public List<Perso> List; public int Top, W; public int Lit { get { foreach (Perso p in List) if (p.Lit) return p.Row; return -1; } } }
    async Task<Seen> Look(IntPtr h) { using (Bitmap b = await Plain(h)) { if (b == null) return null; Seen s = new Seen(); s.W = b.Width; s.List = await Task.Run(delegate { return Roster.Scan(b, out s.Top); }); return s.Top < 0 ? null : s; } }
    static bool Alike(Seen a, Seen b) { if (a == null || b == null || a.List.Count != b.List.Count || a.Lit != b.Lit) return false; for (int i = 0; i < a.List.Count; i++) if (a.List[i].Row != b.List[i].Row || Perso.Far(a.List[i], b.List[i]) > Perso.Same) return false; return true; }
    // Ecran de selection : met la liste du compte a jour, puis connecte le personnage choisi.
    async Task PickPerso(Box b, IntPtr h)
    {
        string who = Cfg.Names[b.Index], acc = b.Acct; Seen s = null, n; await Awake(h);
        for (int i = 0; i < 24; i++) { await Task.Delay(350); if (exiting || h != b.Hwnd || b.Step != 5) return; n = await Look(h); if (Alike(s, n) && (n.List.Count > 0 || i > 12)) { s = n; break; } s = n; if (i == 23) s = null; } // deux lectures identiques : les personnages ont fini d'apparaitre
        if (s == null) { FarmLog(who + " : liste des personnages illisible"); EndLogin(b, Roster.Choice(acc) == "" ? null : "Persos non reconnus : choisis à la main"); return; }
        FarmLog(who + " : " + Roster.Update(acc, s.List) + ", liste a " + s.Top + ", selection au rang " + s.Lit);
        string want = Roster.Choice(acc); if (want == "") { EndLogin(b, null); return; }
        Perso p = null; foreach (Perso x in s.List) if (x.Id == want) p = x; if (p == null) { Roster.Choose(acc, ""); EndLogin(b, "Ce perso n'est plus sur le compte"); return; }
        int from = Cfg.PersoWay;
        for (int t = 0; t < 8 && s.Lit != p.Row; t++)
        {
            int way = t == 0 && from >= 0 ? from : t - (from >= 0 ? 1 : 0); if (way > 6) break; if (t > 0 && way == from) continue;
            s = await Select(b, h, p.Row, s, way); if (exiting || h != b.Hwnd || b.Step != 5) return; if (s == null) { FarmLog(who + " : l'ecran a change"); EndLogin(b, null); return; }
            FarmLog(who + " : selection, facon " + (way + 1) + (s.Lit == p.Row ? " ok" : " sans effet")); if (s.Lit == p.Row && way != from) { Cfg.PersoWay = way; Cfg.Save(); }
        }
        if (s.Lit != p.Row) { EndLogin(b, "Perso non sélectionné : choisis-le à la main"); return; }
        for (int i = 0; i < 3; i++)
        {
            FarmLog(who + " : entree en jeu, validation " + (i + 1)); Native.PostKey(h, 0x0D);
            for (int j = 0; j < 12; j++) { await Task.Delay(400); if (exiting || h != b.Hwnd || b.Step != 5) return; n = await Look(h); if (n == null) { EndLogin(b, null); return; } if (n.List.Count > 0 && n.Lit != p.Row) { EndLogin(b, "Sélection changée : continue à la main"); return; } }
        }
        EndLogin(b, "Perso sélectionné : valide à la main");
    }
    // Facons de selectionner une banniere sans la souris du joueur. Rend l'ecran obtenu, ou null s'il a disparu.
    async Task<Seen> Select(Box b, IntPtr h, int row, Seen s, int way)
    {
        Point c = Roster.Spot(s.W, s.Top, row); double z = Cfg.Zoom > 1.01 ? Cfg.Zoom : 1; c = new Point((int)(c.X * z), (int)(c.Y * z));
        if (way == 0 || way == 5)
        {
            if (way == 5) { Native.Post(h, 0x1C, 1, Point.Empty); Native.Post(h, 0x86, 1, Point.Empty); Native.Post(h, 0x06, 1, Point.Empty); Native.Post(h, 0x07, 0, Point.Empty); await Task.Delay(200); }
            Native.Post(h, 0x200, 0, c); await Task.Delay(80); Native.Post(h, 0x200, 0, new Point(c.X + 2, c.Y)); await Task.Delay(80); Native.Post(h, 0x201, 1, c); await Task.Delay(90); Native.Post(h, 0x202, 0, c); return await Settle(h, s.Lit);
        }
        if (way == 6) { Native.Post(h, 0x200, 0, c); await Task.Delay(50); Native.Post(h, 0x201, 1, c); Native.Post(h, 0x202, 0, c); return await Settle(h, s.Lit); }
        int key = new int[] { 0, 0x28, 0x27, 0x26, 0x25 }[way]; // bas, droite, haut, gauche : on avance tant que la selection bouge
        for (int i = 0; i < Roster.Rows && s != null && s.Lit != row; i++) { int was = s.Lit; Native.PostKey(h, key); s = await Settle(h, was); if (s == null || s.Lit == was) break; }
        return s;
    }
    async Task<Seen> Settle(IntPtr h, int was) { Seen s = null; int none = 0; for (int i = 0; i < 6; i++) { await Task.Delay(220); await Awake(h); s = await Look(h); if (s == null) { if (++none >= 3) return null; continue; } if (s.Lit >= 0 && s.Lit != was) return s; } return s; }
}
