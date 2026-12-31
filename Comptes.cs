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

// Recherche d'un bouton rectangulaire du jeu (login.png, agree.png, confirm.png).
class Sight
{
    public Point At; public double Scale, Score; // At : centre du bouton dans l'image
    class Mask { public int W, H; public float[] V; }
    static readonly Dictionary<string, Mask> cache = new Dictionary<string, Mask>();
    static readonly Dictionary<string, Sight> seen = new Dictionary<string, Sight>();
    static Mask Model(string name, double f)
    {
        string key = name + f; Mask m;
        lock (cache)
        {
            if (cache.TryGetValue(key, out m)) return m;
            using (Bitmap src = new Bitmap(new MemoryStream(Ui.Res(name + ".png"))))
            {
                int w = Math.Max(4, (int)Math.Round(src.Width * f)), h = Math.Max(4, (int)Math.Round(src.Height * f)); Shot s;
                using (Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppRgb)) { using (Graphics g = Graphics.FromImage(b)) { g.InterpolationMode = f < 1 ? InterpolationMode.HighQualityBilinear : InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; using (ImageAttributes a = new ImageAttributes()) { a.SetWrapMode(WrapMode.TileFlipXY); g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, a); } } s = Shot.From(b); }
                double sum = 0, sq = 0; foreach (float v in s.G) sum += v; float mean = (float)(sum / s.G.Length); m = new Mask(); m.W = w; m.H = h; m.V = s.G;
                for (int i = 0; i < m.V.Length; i++) { m.V[i] -= mean; sq += m.V[i] * m.V[i]; } float inv = (float)(1 / Math.Sqrt(sq)); for (int i = 0; i < m.V.Length; i++) m.V[i] *= inv;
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
    static Sight Around(Shot s, string name, double scale, int x, int y, int d)
    {   // x, y : coin haut gauche suppose
        Mask m = Model(name, scale); Sight r = new Sight(); r.Scale = scale; r.Score = -1; int bx = 0, by = 0;
        for (int j = -d; j <= d; j++) for (int i = -d; i <= d; i++) { double v = Match(s, m, x + i, y + j); if (v > r.Score) { r.Score = v; bx = x + i; by = y + j; } }
        r.At = new Point(bx + m.W / 2, by + m.H / 2); return r;
    }
    // full : balayer le centre de l'image si le bouton n'est pas a sa derniere place connue.
    public static Sight Find(Shot s, string name, double stretch, bool full)
    {
        const double Good = .85; string key = name + s.W + "x" + s.H; Sight last; lock (seen) seen.TryGetValue(key, out last);
        if (last != null) { Mask m = Model(name, last.Scale); Sight r = Around(s, name, last.Scale, last.At.X - m.W / 2, last.At.Y - m.H / 2, 2); if (r.Score >= Good) return r; }
        if (!full) return null;
        const int K = 2; Shot t = s.Small(K); Sight best = null;
        foreach (double scale in stretch > 1.01 ? new double[] { 1, stretch, 1 / stretch } : new double[] { 1 })
        {
            Mask m = Model(name, scale / K); int x0 = t.W / 5, x1 = t.W * 4 / 5 - m.W, y0 = t.H / 8, y1 = t.H - m.H; if (x1 <= x0 || y1 <= y0) continue; object door = new object(); double top = -1; int tx = 0, ty = 0;
            Parallel.For(y0, y1, delegate(int y) { double h = -1; int hx = 0; for (int x = x0; x < x1; x++) { double v = Match(t, m, x, y); if (v > h) { h = v; hx = x; } } lock (door) if (h > top) { top = h; tx = hx; ty = y; } });
            if (top < .5) continue; Sight r = Around(s, name, scale, tx * K, ty * K, 3); if (best == null || r.Score > best.Score) best = r;
        }
        if (best == null || best.Score < Good) return null;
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
        foreach (Account x in l) { Account a = x; bool used = InPlay(a, b); ToolStripItem i = m.Items.Add(a.Name.Replace("&", "&&") + (used ? "  (déjà en jeu)" : a == last ? "  (dernier utilisé)" : ""), null, delegate { Cfg.Acct[b.Index] = a.Id; Cfg.Save(); go(); }); i.Enabled = !used; }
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
                if (f.DialogResult != DialogResult.OK) return; bool ok = l.Text.Trim().Length > 0 && (p.Text.Length > 0 || old != null);
                if (!ok) { e.Cancel = true; Ui.Ask(f, "Il faut un login et un mot de passe.", false); }
            };
            if (f.ShowDialog(owner) != DialogResult.OK) return null;
            string login = l.Text.Trim(); Account r = a; foreach (Account x in Vault.All) if (x != a && string.Equals(x.Name, login, StringComparison.OrdinalIgnoreCase)) r = r ?? x;
            if (r == null) { r = new Account(); r.Id = Guid.NewGuid().ToString("N"); Vault.All.Add(r); }
            r.Set(login, p.Text.Length > 0 ? p.Text : old[1]); p.Text = ""; if (!Vault.Save()) Ui.Ask(owner, "Impossible d'enregistrer les comptes.", false); return r;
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
                    d.Click += delegate { act = delegate { if (Ui.Ask(owner, "Supprimer le compte « " + a.Name + " » de L2 Hub ?", true)) { Vault.All.Remove(a); Vault.Save(); } }; f.DialogResult = DialogResult.Retry; };
                }
                f.Buttons("Fermer", null); GButton add = f.Btn("Ajouter un compte", n == 0, 24, f.Full - 48, 170); add.Click += delegate { act = delegate { EditAccount(null, owner, false); }; f.DialogResult = DialogResult.Retry; };
                f.ShowDialog(owner);
            }
            if (act == null) break; act();
        }
        foreach (Box b in boxes) b.Slot.Invalidate();
    }

    // ---------- Connexion ----------
    public string AccountTag(Box b) { Account a = b.Proc == null ? null : Vault.Get(b.Acct); if (a == null) return ""; return b.Step > 0 ? "   connexion…" : string.Equals(a.Name, Cfg.Names[b.Index], StringComparison.OrdinalIgnoreCase) ? "" : "   " + a.Name; }
    void BeginLogin(Box b)
    {
        b.Acct = ""; b.Step = 0; Account a = Vault.Get(Cfg.Acct[b.Index]); if (a == null) return;
        foreach (Box x in boxes) if (x != b && x.Proc != null && x.Acct == a.Id) { Toast.Show(Screen.FromControl(this), Cfg.Names[b.Index], "Compte « " + a.Name + " » déjà en jeu", false, null, null, null); return; }
        b.Acct = a.Id; b.Step = 1; b.StepEnd = DateTime.Now.AddMinutes(4);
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
    static readonly string[][] Wanted = { null, new string[] { "login" }, new string[] { "agree", "confirm", "login" }, new string[] { "confirm", "agree" }, new string[] { "confirm" } };
    async Task LoginStep(Box b, IntPtr h)
    {
        string who = Cfg.Names[b.Index]; if (minimized && !b.Detached || Native.IsIconic(h)) { b.StepEnd = DateTime.Now.AddSeconds(30); return; } // fenetre masquee : Windows n'en donne plus d'image
        double k = Native.Stretch(h); int step = b.Step;
        if (DateTime.Now > b.StepEnd) { Account a = Vault.Get(b.Acct); EndLogin(b, step == 1 ? "Écran de connexion non reconnu" : step == 2 ? "Connexion refusée ? Vérifie « " + (a == null ? "" : a.Name) + " »" : "Connexion non terminée : continue à la main"); return; }
        Shot s = await Peek(h); if (s == null || exiting || h != b.Hwnd) return;
        bool full = (DateTime.Now - b.Scan).TotalSeconds > 1; if (full) b.Scan = DateTime.Now; string name = null;
        Sight v = await Task.Run(delegate { foreach (string n in Wanted[step]) { Sight r = Sight.Find(s, n, k, full); if (r != null) { name = n; return r; } } return null; });
        if (exiting || h != b.Hwnd) return;
        if (step == 4 && v == null) { if (++b.Gone >= 3) EndLogin(b, null); return; }
        b.Gone = 0; if (v == null) return;
        if (step == 1)
        {
            FarmLog(who + " : ecran login en " + v.At + " x" + v.Scale + " score " + v.Score.ToString("0.00") + ", image " + s.W + "x" + s.H + ", echelle " + k);
            await Task.Delay(400); string bad = await TypeAccount(b, h, v); if (exiting || h != b.Hwnd) return; if (bad != null) { EndLogin(b, bad); return; }
            Next(b, 2); return;
        }
        // meme ecran qu'avant : la facon de valider n'a pas marche, on passe a la suivante apres un delai
        if (name != b.Screen) { b.Screen = name; b.Way = 0; b.Clicked = DateTime.MinValue; if (name != "login") Next(b, name == "agree" ? 3 : 4); }
        if ((DateTime.Now - b.Clicked).TotalSeconds < (name == "login" ? 6 : 2)) return;
        if (name == "login" && (b.Way > 0 || Ink(s, v, 1) <= 3)) return; // jamais plus d'une relance, et seulement si le mot de passe est encore dans le champ
        if (b.Way >= 5) { EndLogin(b, "Connexion non terminée : continue à la main"); return; }
        if (name == "login") b.Way = 1; b.Clicked = DateTime.Now; double f = 1 / v.Scale; Point p = new Point((int)Math.Round(v.At.X * f), (int)Math.Round(v.At.Y * f));
        FarmLog(who + " : ecran " + name + " en " + v.At + ", validation " + (b.Way + 1)); await Valid(h, b.Way++, p);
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
    // Nombre de colonnes contenant du texte clair dans un champ (dy : 0 identifiant, 1 mot de passe). Le curseur clignotant n'en occupe qu'une ou deux.
    static int Ink(Shot s, Sight v, int field)
    {
        int n = 0, y0 = v.At.Y + (int)((field == 0 ? -60 : -38) * v.Scale), y1 = v.At.Y + (int)((field == 0 ? -47 : -25) * v.Scale), x0 = v.At.X + (int)(4 * v.Scale), x1 = v.At.X + (int)(148 * v.Scale);
        for (int x = Math.Max(0, x0); x < x1 && x < s.W; x++) for (int y = Math.Max(0, y0); y < y1 && y < s.H; y++) if (s.G[y * s.W + x] > 130) { n++; break; }
        return n;
    }
    // Lecture d'un champ une fois l'image stable. want : 1 on attend du texte, -1 on attend un champ vide, 0 peu importe. Un jeu qui charge peut mettre un moment a afficher.
    async Task<int> InkOf(Box b, Sight v, int field, int want)
    {
        int last = -9, n = 0;
        for (int i = 0; i < 22; i++)
        {
            await Task.Delay(130); if (exiting || !b.Ready) return 0; Shot s = await Peek(b.Hwnd); if (s == null) continue; n = Ink(s, v, field);
            if (Math.Abs(n - last) <= 1 && (want == 0 || want > 0 == n > 3)) return n; last = n;
        }
        return n;
    }
    async Task Erase(IntPtr h) { Native.PostKey(h, 0x23); for (int i = 0; i < 40; i++) { Native.PostKey(h, 8); if (i % 4 == 3) await Task.Delay(16); } }
    async Task Write(IntPtr h, string t, int way) { foreach (char c in t) { if (way == 0) Native.PostChar(h, c); else Native.SendChar(h, c); await Task.Delay(25); } }
    async Task<string> TypeAccount(Box b, IntPtr h, Sight v)
    {
        Account a = Vault.Get(b.Acct); string[] who = a == null ? null : a.Open(); if (who == null) return "Compte illisible : saisis-le à nouveau";
        const string Lost = "Connexion interrompue", No = "Saisie refusée : connecte-toi à la main"; int ink = 0;
        // un login deja affiche est efface, que le curseur soit dans ce champ ou dans l'autre
        for (int t = 0; t < 3 && await InkOf(b, v, 0, 0) > 3; t++) { if (t > 0) Native.PostKey(h, 9); await Erase(h); await InkOf(b, v, 0, -1); }
        for (int t = 0; t < 4; t++)
        {
            await Write(h, who[0], t / 2); ink = await InkOf(b, v, 0, 1); if (h != b.Hwnd) return Lost; if (ink > 3) { FarmLog("  login ecrit, facon " + (t / 2 + 1)); break; }
            if (await InkOf(b, v, 1, 0) > 3) { FarmLog("  curseur dans l'autre champ"); await Erase(h); Native.PostKey(h, 9); await Task.Delay(150); } else { FarmLog("  login : pas de texte, facon " + (t / 2 + 1)); t |= 1; }
        }
        if (ink <= 3) return No;
        Native.PostKey(h, 9); await Task.Delay(200); if (await InkOf(b, v, 1, 0) > 3) { await Erase(h); await InkOf(b, v, 1, -1); }
        ink = await InkOf(b, v, 0, 1); int way = 0; for (int i = 0; i < 2; i++)
        {   // le premier caractere sert de controle : le reste n'est ecrit que s'il est arrive dans le champ masque
            await Write(h, who[1].Substring(0, 1), i); int now = await InkOf(b, v, 0, 1), dot = await InkOf(b, v, 1, 0); if (h != b.Hwnd) return Lost;
            if (Math.Abs(now - ink) > 2) { Native.PostKey(h, 8); FarmLog("  mot de passe : le curseur n'a pas change de champ"); return No; } if (dot > 2) { way = i; break; }
            if (i == 1) { FarmLog("  mot de passe : pas de texte"); return No; }
        }
        await Write(h, who[1].Substring(1), way); if (await InkOf(b, v, 1, who[1].Length > 1 ? 1 : 0) <= 2 || h != b.Hwnd) return No;
        FarmLog("  mot de passe ecrit, validation"); Native.PostKey(h, 0x0D); return null;
    }
}
