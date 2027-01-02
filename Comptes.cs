// Comptes du jeu : liste chiffree par Windows (DPAPI, liee a la session de l'utilisateur) et connexion automatique au lancement d'une box.
// L2 Hub reconnait a l'image les ecrans de connexion et n'ecrit que dans la fenetre de la box concernee, une seule fois par lancement.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

class Account
{
    public string Id, Name; public byte[] Secret; // Name : login, lu dans la partie chiffree et jamais ecrit en clair
    static readonly byte[] Salt = Encoding.UTF8.GetBytes("L2Hub/comptes");
    public void Set(string login, string pass) { Name = login; byte[] b = Encoding.UTF8.GetBytes(login + "\0" + pass); Secret = ProtectedData.Protect(b, Salt, DataProtectionScope.CurrentUser); Array.Clear(b, 0, b.Length); }
    // { identifiant, mot de passe }, ou null si le fichier vient d'un autre PC ou d'une autre session Windows.
    public string[] Open()
    {
        try { byte[] b = ProtectedData.Unprotect(Secret, Salt, DataProtectionScope.CurrentUser); string[] r = Encoding.UTF8.GetString(b).Split(new char[] { '\0' }, 2); Array.Clear(b, 0, b.Length); return r.Length == 2 ? r : null; }
        catch (Exception) { return null; }
    }
}

static class Vault
{
    public static readonly List<Account> All = new List<Account>();
    static string FileName { get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "L2Hub"), "comptes.dat"); } }
    public static void Load()
    {
        All.Clear();
        try
        {
            if (!File.Exists(FileName)) return;
            foreach (string l in File.ReadAllLines(FileName)) { string[] p = l.Split('|'); if (p.Length < 2) continue; Account a = new Account(); a.Id = p[0]; a.Secret = Convert.FromBase64String(p[p.Length - 1]); string[] o = a.Open(); a.Name = o == null ? "Compte illisible" : o[0]; All.Add(a); }
        }
        catch (Exception) { }
    }
    public static bool Save()
    {
        try
        {
            List<string> l = new List<string>(); foreach (Account a in All) l.Add(a.Id + "|" + Convert.ToBase64String(a.Secret));
            Directory.CreateDirectory(Path.GetDirectoryName(FileName)); File.WriteAllLines(FileName + ".tmp", l.ToArray()); if (File.Exists(FileName)) File.Delete(FileName); File.Move(FileName + ".tmp", FileName); return true;
        }
        catch (Exception) { return false; }
    }
    public static Account Get(string id) { if (id.Length > 0) foreach (Account a in All) if (a.Id == id) return a; return null; }
}

// Ecrans montres par le joueur quand son client ne ressemble pas a celui de reference. Ranges avec les reglages, valables pour ce PC.
static class Taught
{
    public static string Dir { get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "L2Hub"), "ecrans"); } }
    public static bool Has(string n) { return File.Exists(Path.Combine(Dir, n)); }
    public static bool Any { get { return Directory.Exists(Dir) && Directory.GetFiles(Dir).Length > 0; } }
    public static bool End { get { return Has("fin.txt"); } } // le joueur a confirme que le dernier ecran connu mene a la selection du personnage
    public static List<string> Next() { List<string> l = new List<string>(); for (int i = 1; i <= 6; i++) if (Has("suite" + i + ".png")) l.Add("@suite" + i); return l; }
    public static void Forget() { try { Directory.Delete(Dir, true); } catch (Exception) { } Sight.Reset(); }
    // Garde l'image du bouton autour du point clique.
    public static void Keep(Bitmap b, Point p, string name, int w, int h)
    {
        Directory.CreateDirectory(Dir); int x = Math.Max(0, Math.Min(b.Width - w, p.X - w / 2)), y = Math.Max(0, Math.Min(b.Height - h, p.Y - h / 2));
        using (Bitmap c = new Bitmap(w, h, PixelFormat.Format32bppRgb)) { using (Graphics g = Graphics.FromImage(c)) g.DrawImage(b, new Rectangle(0, 0, w, h), x, y, w, h, GraphicsUnit.Pixel); c.Save(Path.Combine(Dir, name + ".png"), ImageFormat.Png); }
        Sight.Reset();
    }
    // Pour chaque champ : decalage par rapport au bouton, puis distance jusqu'aux bords gauche et droit.
    public static void Fields(Bitmap b, Point button, Point login, Point pass)
    {
        Shot s = Shot.From(b); List<string> l = new List<string>(); foreach (Point p in new Point[] { login, pass }) { l.Add((p.X - button.X).ToString()); l.Add((p.Y - button.Y).ToString()); l.Add(Edge(s, p, -1).ToString()); l.Add(Edge(s, p, 1).ToString()); }
        File.WriteAllText(Path.Combine(Dir, "login.txt"), string.Join(",", l.ToArray()));
    }
    // Avance depuis le point clique tant que le fond du champ reste uni.
    static int Edge(Shot s, Point p, int way)
    {
        List<float> v = new List<float>(); for (int x = -20; x <= 20; x++) if (p.X + x >= 0 && p.X + x < s.W) v.Add(s.G[p.Y * s.W + p.X + x]); v.Sort(); float back = v[v.Count / 3]; int n = 0;
        for (; n < 260; n++) { int x = p.X + way * n; if (x < 0 || x >= s.W) break; bool wall = false; for (int y = Math.Max(0, p.Y - 3); y <= Math.Min(s.H - 1, p.Y + 3); y++) if (Math.Abs(s.G[y * s.W + x] - back) > 22) wall = true; if (wall) break; }
        return n < 25 ? 70 : Math.Max(1, n - 1); // du texte deja present sous le clic : largeur habituelle
    }
    public static int[] Fields()
    {
        try { string[] p = File.ReadAllText(Path.Combine(Dir, "login.txt")).Split(','); int[] r = new int[8]; for (int i = 0; i < 8; i++) r[i] = int.Parse(p[i]); return r; } catch (Exception) { return null; }
    }
}

// Recherche d'un bouton rectangulaire du jeu : login.png, agree.png, confirm.png, ou @nom pour un ecran montre par le joueur.
class Sight
{
    public Point At; public double Scale, Score; public string Name; // At : centre du bouton dans l'image
    // Zone de texte d'un champ (0 login, 1 mot de passe).
    public Rectangle Field(int n)
    {
        int[] f = Name[0] == '@' ? Taught.Fields() : null; double h = 6.5 * Scale;
        if (f != null) return Rectangle.FromLTRB(At.X + f[4 * n] - f[4 * n + 2], At.Y + f[4 * n + 1] - 6, At.X + f[4 * n] + f[4 * n + 3], At.Y + f[4 * n + 1] + 7);
        double cx = 76 * Scale, cy = (n == 0 ? -53.5 : -31.5) * Scale, w = 72 * Scale; return Rectangle.FromLTRB((int)(At.X + cx - w), (int)(At.Y + cy - h), (int)(At.X + cx + w), (int)(At.Y + cy + h));
    }
    class Mask { public int W, H; public float[] V; }
    static readonly Dictionary<string, Mask> cache = new Dictionary<string, Mask>();
    static readonly Dictionary<string, Sight> seen = new Dictionary<string, Sight>();
    public static void Reset() { lock (cache) cache.Clear(); lock (seen) seen.Clear(); }
    static Mask Model(string name, double f)
    {
        string key = name + f; Mask m;
        lock (cache)
        {
            if (cache.TryGetValue(key, out m)) return m;
            using (Bitmap src = new Bitmap(new MemoryStream(name[0] == '@' ? File.ReadAllBytes(Path.Combine(Taught.Dir, name.Substring(1) + ".png")) : Ui.Res(name + ".png"))))
            {
                int w = Math.Max(4, (int)Math.Round(src.Width * f)), h = Math.Max(4, (int)Math.Round(src.Height * f)); Shot s;
                using (Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppRgb)) { using (Graphics g = Graphics.FromImage(b)) { g.InterpolationMode = f < 1 ? InterpolationMode.HighQualityBilinear : InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; using (ImageAttributes a = new ImageAttributes()) { a.SetWrapMode(WrapMode.TileFlipXY); g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, a); } } s = Shot.From(b); }
                double sum = 0, sq = 0; foreach (float v in s.G) sum += v; float mean = (float)(sum / s.G.Length); m = new Mask(); m.W = w; m.H = h; m.V = s.G;
                for (int i = 0; i < m.V.Length; i++) { m.V[i] -= mean; sq += m.V[i] * m.V[i]; } float inv = (float)(1 / Math.Sqrt(Math.Max(1, sq))); for (int i = 0; i < m.V.Length; i++) m.V[i] *= inv;
            }
            cache[key] = m; return m;
        }
    }
    static double Match(Shot s, Mask m, int x, int y)
    {
        if (x < 0 || y < 0 || x + m.W > s.W || y + m.H > s.H) return -1;
        double a = 0, b = 0, c = 0; int k = 0; for (int j = 0; j < m.H; j++) { int o = (y + j) * s.W + x; for (int i = 0; i < m.W; i++, k++) { float g = s.G[o + i]; a += g * m.V[k]; b += g; c += g * g; } }
        double v = c - b * b / m.V.Length; return v < m.V.Length * 9 ? 0 : a / Math.Sqrt(v);
    }
    static Sight Around(Shot s, string name, double scale, int cx, int cy, int d)
    {   // cx, cy : centre suppose
        Mask m = Model(name, scale); Sight r = new Sight(); r.Name = name; r.Scale = scale; r.Score = -1; int x = cx - m.W / 2, y = cy - m.H / 2;
        for (int j = -d; j <= d; j++) for (int i = -d; i <= d; i++) { double v = Match(s, m, x + i, y + j); if (v > r.Score) { r.Score = v; r.At = new Point(cx + i, cy + j); } }
        return r;
    }
    public const double Good = .8;
    // full : balayer l'image si le bouton n'est pas a sa derniere place connue.
    public static Sight Find(Shot s, string name, double scale, bool full)
    {
        string key = name + s.W + "x" + s.H; Sight last; lock (seen) seen.TryGetValue(key, out last);
        if (last != null) { Sight r = Around(s, name, last.Scale, last.At.X, last.At.Y, 2); if (r.Score >= Good) return r; }
        if (!full) return null;
        int K = scale >= 1.8 ? 4 : 2; Shot t = s.Small(K); Mask m = Model(name, scale / K); int x0 = t.W / 10, x1 = t.W * 9 / 10 - m.W, y0 = t.H / 8, y1 = t.H - m.H; if (x1 <= x0 || y1 <= y0) return null;
        object door = new object(); double top = -1; int tx = 0, ty = 0;
        Parallel.For(y0, y1, delegate(int y) { double h = -1; int hx = 0; for (int x = x0; x < x1; x++) { double v = Match(t, m, x, y); if (v > h) { h = v; hx = x; } } lock (door) if (h > top) { top = h; tx = hx; ty = y; } });
        if (top < .45) return null; Sight best = Around(s, name, scale, (tx + m.W / 2) * K, (ty + m.H / 2) * K, K + 2);
        if (name[0] != '@') // taille exacte : on affine autour de l'echelle essayee
            foreach (double q in new double[] { .04, .02 }) if (best.Score > .5 && best.Score < .95) { Sight a = Around(s, name, best.Scale * (1 + q), best.At.X, best.At.Y, 2), b = Around(s, name, best.Scale * (1 - q), best.At.X, best.At.Y, 2); if (a.Score > best.Score) best = a; if (b.Score > best.Score) best = b; }
        if (best.Score < Good) return null;
        lock (seen) seen[key] = best; return best;
    }
}

partial class MainForm
{
    // ---------- Choix du compte ----------
    bool InPlay(Account a, Box not) { foreach (Box b in boxes) if (b != not && (b.Proc != null && b.Acct == a.Id || queue.Contains(b) && Cfg.Acct[b.Index] == a.Id)) return true; return false; }
    void PickAccount(Box b, Control on, Point at, MethodInvoker go)
    {
        ContextMenuStrip m = NewMenu(); Account last = Vault.Get(Cfg.Acct[b.Index]); List<Account> l = new List<Account>(Vault.All); if (last != null) { l.Remove(last); l.Insert(0, last); }
        foreach (Account x in l) { Account a = x; bool used = InPlay(a, b); ToolStripItem i = m.Items.Add(a.Name.Replace("&", "&&") + (used ? "  (déjà en jeu)" : a == last ? "  (dernier utilisé)" : ""), null, delegate { m.Close(); Cfg.Acct[b.Index] = a.Id; Cfg.Save(); go(); }); i.Enabled = !used; if (!used) AddPersos((ToolStripMenuItem)i, a, delegate { m.Close(); Cfg.Acct[b.Index] = a.Id; Cfg.Save(); go(); }); }
        if (l.Count > 0) m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Sans connexion automatique", null, delegate { Cfg.Acct[b.Index] = ""; Cfg.Save(); go(); });
        m.Items.Add("Nouveau compte…", null, delegate { Account a = EditAccount(null, this, true); if (a != null && InPlay(a, b)) { Say("Ce compte est déjà en jeu dans une autre box."); return; } if (a != null) { Cfg.Acct[b.Index] = a.Id; Cfg.Save(); go(); } });
        m.Show(on, at);
    }
    // go : le compte va servir tout de suite. Un login deja connu est mis a jour, jamais en double.
    Account EditAccount(Account a, IWin32Window owner, bool go)
    {
        using (GDialog f = new GDialog(a == null ? "Nouveau compte" : "Modifier le compte", 470, 200))
        {
            string[] old = a == null ? null : a.Open(); f.Text0("Login", 24, 22, 130, 24, Ui.Gold); f.Text0("Mot de passe", 24, 66, 130, 24, Ui.Gold);
            TextBox l = f.Field(old == null ? "" : old[0], 160, 14, 286, 34), p = f.Field("", 160, 58, 286, 34); l.MaxLength = p.MaxLength = 64; p.UseSystemPasswordChar = true;
            f.Text0(old == null ? "Enregistré chiffré, lisible seulement depuis ta session sur ce PC." : "Laisse le mot de passe vide pour garder l'actuel.", 24, 106, 424, 24, Ui.Muted); f.Buttons(go ? "Se connecter" : "Enregistrer", "Annuler"); f.ActiveControl = old == null ? l : p;
            f.FormClosing += delegate(object o, FormClosingEventArgs e)
            {
                if (f.DialogResult != DialogResult.OK) return; bool ok = l.Text.Trim().Length > 0 && (p.Text.Trim().Length > 0 || old != null);
                if (!ok) { e.Cancel = true; Ui.Ask(f, "Il faut un login et un mot de passe.", false); }
            };
            if (f.ShowDialog(owner) != DialogResult.OK) return null;
            // espaces retirees : un copier-coller en ajoute souvent une
            string login = l.Text.Trim(); Account r = a; foreach (Account x in Vault.All) if (x != a && string.Equals(x.Name, login, StringComparison.OrdinalIgnoreCase)) r = r ?? x;
            if (r == null) { r = new Account(); r.Id = Guid.NewGuid().ToString("N"); Vault.All.Add(r); }
            string typed = p.Text.Trim(); r.Set(login, typed.Length > 0 ? typed : old[1]); p.Text = ""; if (!Vault.Save()) Ui.Ask(owner, "Impossible d'enregistrer les comptes.", false); return r;
        }
    }
    void Accounts(IWin32Window owner)
    {
        while (true)
        {
            int n = Vault.All.Count; MethodInvoker act = null;
            using (GDialog f = new GDialog("Comptes", 520, 60 + Math.Max(1, n) * 42 + 66))
            {
                f.Text0(n == 0 ? "Ajoute un compte : tu choisiras son login en lançant une box,\net L2 Hub se connectera jusqu'à la sélection du personnage." : "À choisir au lancement d'une box. L2 Hub se connecte jusqu'à la sélection du personnage.", 24, 12, 480, 44, Ui.Muted);
                for (int i = 0; i < n; i++)
                {
                    Account a = Vault.All[i]; int y = 56 + i * 42; f.Text0(a.Name, 24, y + 6, 240, 24, Ui.Parchment).AutoEllipsis = true;
                    GButton e = f.Btn("Modifier", false, 276, y, 104), d = f.Btn("Supprimer", false, 390, y, 106);
                    e.Click += delegate { act = delegate { EditAccount(a, owner, false); }; f.DialogResult = DialogResult.Retry; };
                    d.Click += delegate { act = delegate { if (Ui.Ask(owner, "Supprimer le compte « " + a.Name + " » de L2 Hub ?", true)) { Vault.All.Remove(a); Vault.Save(); Roster.Forget(a.Id); } }; f.DialogResult = DialogResult.Retry; };
                }
                f.Buttons("Fermer", null); if (Taught.Any) { GButton fo = f.Btn("Oublier les écrans", false, 204, f.Full - 48, 150); fo.Click += delegate { act = delegate { if (Ui.Ask(owner, "Oublier les écrans que tu as montrés à L2 Hub ?", true)) Taught.Forget(); }; f.DialogResult = DialogResult.Retry; }; } GButton add = f.Btn("Ajouter un compte", n == 0, 24, f.Full - 48, 170); add.Click += delegate { act = delegate { EditAccount(null, owner, false); }; f.DialogResult = DialogResult.Retry; };
                f.ShowDialog(owner);
            }
            if (act == null) break; act();
        }
        foreach (Box b in boxes) b.Slot.Invalidate();
    }

    // ---------- Connexion ----------
    public string AccountTag(Box b) { Account a = b.Proc == null ? null : Vault.Get(b.Acct); if (a == null) return ""; return b.Step == 5 ? "   choix du perso…" : b.Step > 0 ? "   connexion…" : string.Equals(a.Name, Cfg.Names[b.Index], StringComparison.OrdinalIgnoreCase) ? "" : "   " + a.Name; }
    void BeginLogin(Box b)
    {
        b.Acct = ""; b.Step = 0; Account a = Vault.Get(Cfg.Acct[b.Index]); if (a == null) return;
        foreach (Box x in boxes) if (x != b && x.Proc != null && x.Acct == a.Id) { Toast.Show(Screen.FromControl(this), Cfg.Names[b.Index], "Compte « " + a.Name + " » déjà en jeu", false, null, null, null); return; }
        b.Acct = a.Id; b.Step = 1; b.Offered = false; b.Known = DateTime.MaxValue; b.StepEnd = DateTime.Now.AddMinutes(4);
    }
    void EndLogin(Box b, string why)
    {
        b.Step = 0; b.Slot.Invalidate(); FarmLog(Cfg.Names[b.Index] + " : connexion, " + (why ?? "termine")); if (why != null) Toast.Show(Screen.FromControl(this), Cfg.Names[b.Index], why, true, null, null, delegate { if (b.Ready) SwitchTo(b); });
    }
    // Chaque box a sa propre connexion, en parallele des autres. Tout passe par des messages envoyes a sa fenetre, meme cachee :
    // la souris, le clavier et la fenetre active du joueur ne sont jamais touches.
    void LoginTick() { foreach (Box b in boxes) if (b.Step > 0 && b.Ready && !b.Looking) LoginRun(b); }
    async void LoginRun(Box b)
    {
        b.Looking = true; IntPtr h = b.Hwnd;
        try { while (!exiting && b.Step > 0 && b.Ready && h == b.Hwnd) { await LoginStep(b, h); await Task.Delay(300); } } catch (Exception x) { FarmLog(x.ToString()); }
        b.Looking = false;
    }
    static readonly double[] Zooms = { 1, 1.25, 1.5, 2, 1.1, 1.75, 2.25, .9, 1.35, .8, 2.5, 1.2, 3 };
    static List<string> Wanted(int step)
    {
        List<string> l = new List<string>(); if (step == 1) { if (Taught.Has("login.png")) l.Add("@login"); l.Add("login"); return l; }
        if (step == 5) { l.Add("start"); return l; } if (step == 4) { l.Add("confirm"); l.Add("start"); return l; }
        l.AddRange(Taught.Next()); l.Add(step == 2 ? "agree" : "confirm"); l.Add(step == 2 ? "confirm" : "agree"); if (step == 2) { if (Taught.Has("login.png")) l.Add("@login"); l.Add("login"); } l.Add("start"); return l;
    }
    async Task LoginStep(Box b, IntPtr h)
    {
        string who = Cfg.Names[b.Index]; if (minimized && !b.Detached || Native.IsIconic(h)) { b.StepEnd = DateTime.Now.AddSeconds(30); b.Known = DateTime.MaxValue; return; } // fenetre masquee : Windows n'en donne plus d'image
        int step = b.Step; CheckDisplay(h);
        Shot s = await Peek(h); if (exiting || h != b.Hwnd || b.Step != step) return;
        bool full = (DateTime.Now - b.Scan).TotalSeconds > 1; if (full) b.Scan = DateTime.Now; double zoom = Cfg.Zoom, other = Zooms[b.Probe++ % Zooms.Length]; bool dark = true; Sight v = null;
        if (s != null) { List<string> l = Wanted(step); v = await Task.Run(delegate
        {
            foreach (float q in s.G) if (q > 40) { dark = false; break; } if (dark) return null;
            foreach (string n in l) { Sight r = Sight.Find(s, n, n[0] == '@' ? 1 : zoom, full); if (r != null) return r; }
            if (full && step == 1 && Math.Abs(other - zoom) > .01) { Sight r = Sight.Find(s, "login", other, true); if (r != null) return r; } // affichage inhabituel : une autre taille a chaque passage
            return null;
        }); if (exiting || h != b.Hwnd || b.Step != step) return; }
        if (b.Known == DateTime.MaxValue && !dark || v != null) b.Known = DateTime.Now; // derniere fois qu'un ecran a ete reconnu, ou premiere image du jeu
        double lost = b.Known == DateTime.MaxValue ? 0 : (DateTime.Now - b.Known).TotalSeconds;
        if (DateTime.Now > b.StepEnd)
        {
            if (step == 5) { EndLogin(b, null); return; } Account a = Vault.Get(b.Acct); EndLogin(b, step == 1 ? "Écran de connexion non reconnu" : step == 2 ? "Connexion refusée ? Vérifie « " + (a == null ? "" : a.Name) + " »" : "Connexion non terminée : continue à la main"); return;
        }
        if (v == null)
        {
            if (step == 4) { if (++b.Gone >= 3) { Cfg.LoginOk = true; Cfg.Save(); b.Gone = 0; Next(b, 5); } }
            else if (step == 5) { if (lost > 30) { FarmLog(who + " : selection du personnage non reconnue"); EndLogin(b, null); } }
            else if (step == 1) { if (lost > 45 && !b.Offered) { b.Offered = true; FarmLog(who + " : ecran de connexion inconnu" + (s == null ? ", pas d'image" : ", image " + s.W + "x" + s.H)); Offer(b, "Écran de connexion non reconnu", true); } }
            else if (lost > (step == 2 ? 15 : 8)) { if (step == 3 && Taught.End) { Cfg.LoginOk = true; Cfg.Save(); EndLogin(b, null); return; } FarmLog(who + " : ecran inconnu apres " + b.Screen); if (step == 2 && Cfg.LoginOk) { Account a = Vault.Get(b.Acct); EndLogin(b, "Connexion refusée ? Vérifie « " + (a == null ? "" : a.Name) + " »"); return; } EndLogin(b, null); Offer(b, step == 2 ? "Mot de passe refusé, ou écran inconnu ?" : "Écran inconnu après le login", false); }
            return;
        }
        b.Gone = 0; string name = v.Name;
        if (name == "start") { Cfg.LoginOk = true; if (step != 5) Next(b, 5); b.StepEnd = DateTime.Now.AddMinutes(3); await PickPerso(b, h); return; }
        if (step == 1)
        {
            FarmLog(who + " : ecran " + name + " en " + v.At + " x" + v.Scale.ToString("0.00") + " score " + v.Score.ToString("0.00") + ", image " + s.W + "x" + s.H + ", affichage " + Cfg.Display); if (name == "login") Learn(v.Scale); Toast.CloseFor(who);
            await Task.Delay(400); string bad = await TypeAccount(b, h, v); if (exiting || h != b.Hwnd) return; if (bad != null) { EndLogin(b, bad); return; }
            Next(b, 2); b.Screen = name; return;
        }
        // meme ecran qu'avant : la facon de valider n'a pas marche, on passe a la suivante apres un delai
        bool login = name == "login" || name == "@login"; if (name != b.Screen) { b.Screen = name; b.Way = 0; b.Clicked = DateTime.MinValue; if (!login) Next(b, name == "confirm" ? 4 : 3); }
        if ((DateTime.Now - b.Clicked).TotalSeconds < (login ? 6 : 2)) return;
        if (login && (b.Way > 0 || Ink(s, v, 1) <= 3)) return; // jamais plus d'une relance, et seulement si le mot de passe est encore dans le champ
        if (b.Way >= 5) { EndLogin(b, "Connexion non terminée : continue à la main"); return; }
        if (login) b.Way = 1; b.Clicked = DateTime.Now;
        FarmLog(who + " : ecran " + name + " en " + v.At + ", validation " + (b.Way + 1)); await Valid(h, b.Way++, v.At);
    }
    void Offer(Box b, string what, bool first) { Toast.Show(Screen.FromControl(this), Cfg.Names[b.Index], what, false, "Montrer", delegate { Teach(b, first); }, null); }
    // Le joueur montre une fois ou cliquer ; L2 Hub garde l'image des boutons.
    async void Teach(Box b, bool first)
    {
        if (!b.Ready) return; Bitmap shot = await Snap(b.Hwnd); if (exiting) return; if (shot == null) { Say("Ouvre d'abord cette box en grand, puis réessaie."); return; }
        string[] ask = first ? new string[] { "1 / 3 : clique au milieu du bouton qui valide la connexion (Log In).", "2 / 3 : clique au milieu du champ du login.", "3 / 3 : clique au milieu du champ du mot de passe." } : new string[] { "Clique au milieu du bouton qui valide cet écran." };
        Rectangle wa = Screen.FromControl(this).WorkingArea; double z = Math.Min(1, Math.Min((wa.Width - Ui.S(120)) / (double)shot.Width, (wa.Height - Ui.S(260)) / (double)shot.Height)); int w = (int)(shot.Width * z / Ui.Scale), h = (int)(shot.Height * z / Ui.Scale), W = Math.Max(640, w + 48); List<Point> got = new List<Point>(); bool end = false;
        using (GDialog f = new GDialog("Montrer l'écran", W, h + 116))
        {
            Label t = f.Text0(ask[0], 24, 12, W - 48, 26, Ui.Light); Canvas c = new Canvas(); f.Put(c, (W - w) / 2, 44, w, h); c.Cursor = Cursors.Cross;
            c.Paint += delegate(object o, PaintEventArgs e) { e.Graphics.InterpolationMode = InterpolationMode.HighQualityBilinear; e.Graphics.DrawImage(shot, c.ClientRectangle); foreach (Point p in got) { float x = p.X * c.Width / (float)shot.Width, y = p.Y * c.Height / (float)shot.Height; using (Pen n = new Pen(FarmButton.Green, 2 * Ui.Scale)) e.Graphics.DrawEllipse(n, x - 9 * Ui.Scale, y - 9 * Ui.Scale, 18 * Ui.Scale, 18 * Ui.Scale); } };
            c.MouseClick += delegate(object o, MouseEventArgs e) { got.Add(new Point(e.X * shot.Width / c.Width, e.Y * shot.Height / c.Height)); c.Invalidate(); if (got.Count >= ask.Length) f.DialogResult = DialogResult.OK; else t.Text = ask[got.Count]; };
            GButton no = f.Btn("Annuler", false, W - 134, f.Full - 48, 110); no.DialogResult = DialogResult.Cancel; f.CancelButton = no; int bx = 24;
            GButton re = f.Btn("Actualiser l'image", false, bx, f.Full - 48, 160); re.Click += async delegate { Bitmap n = await Snap(b.Hwnd); if (n == null || f.IsDisposed) return; if (n.Size != shot.Size) { n.Dispose(); return; } Bitmap old = shot; shot = n; old.Dispose(); got.Clear(); t.Text = ask[0]; c.Invalidate(); };
            if (!first) { GButton ch = f.Btn("C'est déjà la sélection du personnage", false, bx + 170, f.Full - 48, 270); ch.Click += delegate { end = true; f.DialogResult = DialogResult.OK; }; }
            bool ok = f.ShowDialog(this) == DialogResult.OK;
            try
            {
                if (ok && end) { Directory.CreateDirectory(Taught.Dir); File.WriteAllText(Path.Combine(Taught.Dir, "fin.txt"), "1"); }
                else if (ok && first) { Taught.Keep(shot, got[0], "login", 88, 20); Taught.Fields(shot, got[0], got[1], got[2]); b.Known = DateTime.MaxValue; b.StepEnd = DateTime.Now.AddMinutes(4); }
                else if (ok) { int n = 1; while (n < 6 && Taught.Has("suite" + n + ".png")) n++; Taught.Keep(shot, got[0], "suite" + n, 72, 20); if (b.Ready) { b.Screen = ""; b.Known = DateTime.Now; Next(b, 3); } }
            }
            catch (Exception) { Say("Impossible d'enregistrer cet écran."); }
        }
        shot.Dispose();
    }
    void Next(Box b, int step) { b.Step = step; b.StepEnd = DateTime.Now.AddSeconds(30); if (step == 2) { b.Screen = "login"; b.Way = 0; b.Clicked = DateTime.Now; } b.Slot.Invalidate(); }
    // Facons de valider un ecran, essayees l'une apres l'autre.
    async Task Valid(IntPtr h, int way, Point p)
    {
        if (way == 0) Native.PostKey(h, 0x0D);
        else if (way == 1) { Native.Post(h, 0x200, 0, p); await Task.Delay(60); Native.Post(h, 0x201, 1, p); await Task.Delay(80); Native.Post(h, 0x202, 0, p); }
        else if (way == 2) Native.PostKey(h, 0x20);
        else if (way == 3) { Native.PostKey(h, 9); await Task.Delay(120); Native.PostKey(h, 0x0D); }
        else { Native.Post(h, 0x200, 0, p); await Task.Delay(60); Native.Post(h, 0x201, 1, p); Native.Post(h, 0x202, 0, p); Native.Post(h, 0x203, 1, p); Native.Post(h, 0x202, 0, p); }
    }
    // Nombre de colonnes contenant du texte dans un champ. Le seuil suit la luminosite du champ, qui depend du reglage gamma du jeu. Le curseur clignotant n'occupe qu'une ou deux colonnes.
    static int Ink(Shot s, Sight v, int field)
    {
        Rectangle r = Rectangle.Intersect(v.Field(field), new Rectangle(0, 0, s.W, s.H)); if (r.Width < 8 || r.Height < 4) return 0;
        List<float> all = new List<float>(); for (int y = r.Y; y < r.Bottom; y++) for (int x = r.X; x < r.Right; x += 2) all.Add(s.G[y * s.W + x]); all.Sort(); float back = all[all.Count / 3], lim = back + Math.Max(45, (255 - back) * .3f);
        int n = 0; for (int x = r.X; x < r.Right; x++) for (int y = r.Y; y < r.Bottom; y++) if (s.G[y * s.W + x] > lim) { n++; break; }
        return n;
    }
    // Lecture d'un champ une fois l'image stable. want : 1 on attend du texte, -1 on attend un champ vide, 0 peu importe. Un jeu qui charge peut mettre un moment a afficher.
    async Task<int> InkOf(Box b, Sight v, int field, int want)
    {
        int last = -9, n = 0;
        for (int i = 0; i < (want == 0 ? 22 : 34); i++)
        {
            await Task.Delay(130); if (exiting || !b.Ready) return 0; Shot s = await Peek(b.Hwnd); if (s == null) continue; n = Ink(s, v, field);
            if (Math.Abs(n - last) <= 1 && (want == 0 || want > 0 == n > 3)) return n; last = n;
        }
        return n;
    }
    // Attend que le jeu reponde regulierement : quand plusieurs clients chargent, une box peut rester figee longtemps.
    async Task Awake(IntPtr h) { int ok = 0; for (int i = 0; i < 300 && ok < 3 && !exiting && Native.IsWindow(h); i++) { bool up = await Task.Run(delegate { return Native.Responds(h); }); ok = up ? ok + 1 : 0; await Task.Delay(up ? 80 : 300); } }
    async Task Erase(IntPtr h) { Native.PostKey(h, 0x23); for (int i = 0; i < 40; i++) { Native.PostKey(h, 8); if (i % 4 == 3) await Task.Delay(16); } await Awake(h); }
    async Task Write(IntPtr h, string t, bool send) { foreach (char c in t) { if (send) Native.SendChar(h, c); else Native.PostChar(h, c); await Task.Delay(25); } await Awake(h); }
    // Tant que rien n'est valide, recommencer est sans risque : le serveur n'a recu aucune tentative.
    async Task<string> TypeAccount(Box b, IntPtr h, Sight v)
    {
        Account a = Vault.Get(b.Acct); string[] who = a == null ? null : a.Open(); if (who == null) return "Compte illisible : saisis-le à nouveau";
        string last = ""; int refused = 0; for (int t = 0; t < 8 && refused < 4; t++)
        {
            await Awake(h); if (exiting || !b.Ready || h != b.Hwnd) return "Connexion interrompue";
            if (t == 1) { Native.PostKey(h, 9); await Task.Delay(150); } // aucun champ n'avait peut-etre le curseur
            else if (t == 2) { Native.Post(h, 0x1C, 1, Point.Empty); Native.Post(h, 0x86, 1, Point.Empty); Native.Post(h, 0x06, 1, Point.Empty); Native.Post(h, 0x07, 0, Point.Empty); await Task.Delay(200); } // le jeu croit n'avoir jamais eu la main
            else if (t == 4 || t == 6) await Nudge(b, h);
            string bad = await TypeOnce(b, h, v, who, t == 3 || t == 5); if (bad == null) { await Awake(h); FarmLog(Cfg.Names[b.Index] + " : login et mot de passe ecrits, essai " + (t + 1)); Native.PostKey(h, 0x0D); return null; }
            FarmLog(Cfg.Names[b.Index] + " : " + bad + ", essai " + (t + 1)); last = bad; if (bad.StartsWith("mot de passe")) refused++; await Task.Delay(t < 2 ? 700 : 2000);
            Shot s = await Peek(h); if (s != null && Sight.Find(s, v.Name, v.Scale, false) == null) return "Connexion interrompue"; // l'ecran a change, le joueur a peut-etre pris la main
        }
        return last.StartsWith("mot de passe") ? "Mot de passe à vérifier : le jeu l'ignore" : "Le jeu n'a pas reçu la saisie : à toi !";
    }
    async Task<string> TypeOnce(Box b, IntPtr h, Sight v, string[] who, bool send)
    {
        // un login deja affiche est efface, que le curseur soit dans ce champ ou dans l'autre
        for (int t = 0; t < 3 && await InkOf(b, v, 0, 0) > 3; t++) { if (t > 0) Native.PostKey(h, 9); await Erase(h); await InkOf(b, v, 0, -1); }
        await Write(h, who[0], send); int ink = await InkOf(b, v, 0, 1);
        if (ink <= 3)
        {
            if (await InkOf(b, v, 1, 0) <= 3) return "aucun texte recu";
            await Erase(h); Native.PostKey(h, 9); await Task.Delay(150); await Write(h, who[0], send); if (await InkOf(b, v, 0, 1) <= 3) return "curseur dans l'autre champ"; // il etait dans le mot de passe
        }
        Native.PostKey(h, 9); await Task.Delay(200); await Awake(h); if (await InkOf(b, v, 1, 0) > 3) { await Erase(h); await InkOf(b, v, 1, -1); }
        // le premier caractere sert de controle : le reste n'est ecrit que s'il est arrive dans le champ masque
        ink = await InkOf(b, v, 0, 1); await Write(h, who[1].Substring(0, 1), send); int now = 0, dot = 0; for (int i = 0; i < 5 && dot <= 2 && Math.Abs(now - ink) <= 2 || i == 0; i++) { now = await InkOf(b, v, 0, 1); dot = await InkOf(b, v, 1, 0); }
        if (Math.Abs(now - ink) > 2) { Native.PostKey(h, 8); return "le curseur n'a pas change de champ"; } if (dot <= 2) return "mot de passe non recu";
        await Write(h, who[1].Substring(1), send); return await InkOf(b, v, 1, who[1].Length > 1 ? 1 : 0) <= 2 ? "mot de passe non recu" : null;
    }
    // Dernier recours : donne la main a la box un court instant, sous une image figee, sans toucher a la souris.
    bool nudging;
    Task Nudge(Box b, IntPtr h) { return InFront(b, h, null); }
    async Task InFront(Box b, IntPtr h, Func<Task> act)
    {
        for (int i = 0; i < 100 && (farming || nudging || minimized || !Enabled); i++) await Task.Delay(200);
        if (exiting || farming || nudging || minimized || !Enabled || !b.Ready || h != b.Hwnd) return;
        nudging = true; IntPtr front = Native.GetForegroundWindow(); Veil veil = null; FarmLog(Cfg.Names[b.Index] + " : prise de main breve");
        try
        {
            Rectangle z = Bounds; if (WindowState == FormWindowState.Maximized) z.Intersect(Screen.FromControl(this).Bounds); if (!b.Detached) z = Rectangle.Union(z, new Rectangle(area.PointToScreen(Point.Empty), b.Play)); z.Intersect(SystemInformation.VirtualScreen);
            veil = new Veil(z); veil.Show(); veil.Update(); await Task.Delay(30); Native.SetForegroundWindow(h); await Task.Delay(180); if (act != null) { await Task.Delay(120); if (Native.GetForegroundWindow() == h) await act(); else FarmLog("  la box n'a pas pris la main"); }
            if (Native.GetForegroundWindow() == h && front != h) Native.SetForegroundWindow(Native.IsWindow(front) ? front : Handle);
            if (!minimized && !exiting) FixZ(!grid); await Task.Delay(100);
        }
        catch (Exception x) { FarmLog(x.ToString()); }
        if (veil != null) { veil.Close(); veil.Dispose(); } nudging = false;
    }
}
