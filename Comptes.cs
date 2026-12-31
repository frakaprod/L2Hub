// Comptes du jeu : liste chiffree par Windows (DPAPI, liee a la session de l'utilisateur) et connexion automatique au lancement d'une box.
// L2 Hub reconnait a l'image les ecrans de connexion et n'ecrit que dans la box concernee, une seule fois par lancement.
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
    bool logging, looking; int turn; // logging : L2 Hub est en train d'ecrire ou de cliquer ; looking : lecture d'un ecran en cours
    bool Acting { get { return farming || logging; } }
    static bool Waits(Box b) { return b.Step > 0 && b.Ready; }
    public string AccountTag(Box b) { Account a = b.Proc == null ? null : Vault.Get(b.Acct); if (a == null) return ""; return b.Step > 0 ? "   connexion…" : string.Equals(a.Name, Cfg.Names[b.Index], StringComparison.OrdinalIgnoreCase) ? "" : "   " + a.Name; }
    void BeginLogin(Box b)
    {
        b.Acct = ""; b.Step = b.Tries = 0; Account a = Vault.Get(Cfg.Acct[b.Index]); if (a == null) return;
        foreach (Box x in boxes) if (x != b && x.Proc != null && x.Acct == a.Id) { Toast.Show(Screen.FromControl(this), Cfg.Names[b.Index], "Compte « " + a.Name + " » déjà en jeu", false, null, null, null); return; }
        b.Acct = a.Id; b.Step = 1; b.StepEnd = DateTime.Now.AddMinutes(4);
    }
    void EndLogin(Box b, string why)
    {
        b.Step = 0; b.Slot.Invalidate(); FarmLog(Cfg.Names[b.Index] + " : connexion, " + (why ?? "termine")); if (why != null) Toast.Show(Screen.FromControl(this), Cfg.Names[b.Index], why, true, null, null, delegate { if (b.Ready) SwitchTo(b); });
    }
    async void LoginTick()
    {
        if (looking || exiting) return;
        if (Acting || minimized || moving || !Enabled) { foreach (Box b in boxes) if (b.Step > 0 && b.StepEnd < DateTime.Now.AddSeconds(20)) b.StepEnd = DateTime.Now.AddSeconds(20); return; }
        Box w = null; for (int i = 0; i < N && w == null; i++) { turn = (turn + 1) % N; if (Waits(boxes[turn])) w = boxes[turn]; } if (w == null) return;
        looking = true;
        try { await LoginStep(w); } catch (Exception x) { FarmLog(x.ToString()); }
        looking = false;
    }
    async Task LoginStep(Box b)
    {
        IntPtr h = b.Hwnd; if (Native.IsIconic(h)) return; double k = Native.Stretch(h); int step = b.Step;
        if (DateTime.Now > b.StepEnd) { Account a = Vault.Get(b.Acct); EndLogin(b, step == 1 ? "Écran de connexion non reconnu" : "Connexion refusée ? Vérifie « " + (a == null ? "" : a.Name) + " »"); return; }
        Shot s = await Peek(h); if (s == null || exiting || h != b.Hwnd || b.Step != step) return;
        bool full = (DateTime.Now - b.Scan).TotalSeconds > 1.2; if (full) b.Scan = DateTime.Now; string name = null;
        Sight v = await Task.Run(delegate
        {
            foreach (string n in step == 1 ? new string[] { "login" } : step == 2 ? new string[] { "agree", "confirm" } : step == 3 ? new string[] { "confirm", "agree" } : new string[] { "confirm" }) { Sight r = Sight.Find(s, n, k, full); if (r != null) { name = n; return r; } }
            return null;
        });
        if (exiting || h != b.Hwnd || b.Step != step || Acting || minimized || moving || !Enabled) return;
        if (step == 4 && v == null) { if (++b.Gone >= 2) EndLogin(b, null); return; }
        b.Gone = 0; if (v == null) return;
        bool again = step == 3 && name == "agree" || step == 4; if (again && (DateTime.Now - b.Clicked).TotalSeconds < 3) return; // laisser au jeu le temps de reagir
        if (again && ++b.Tries > 3) { EndLogin(b, "Connexion non terminée : continue à la main"); return; }
        if (Native.IdleMs() < 500 && b.Held++ < 10) return; b.Held = 0; // le joueur est en train de taper ou de cliquer : on patiente, 4 s au plus
        FarmLog(Cfg.Names[b.Index] + " : ecran " + name + " en " + v.At + " x" + v.Scale + " score " + v.Score.ToString("0.00") + ", image " + s.W + "x" + s.H + ", echelle " + k);
        string bad = await Behind(b, delegate(Veil veil) { return name == "login" ? TypeAccount(b, v, k, veil) : Press(b, v.At, k / v.Scale, veil); }); if (exiting || h != b.Hwnd) return;
        b.Clicked = DateTime.Now;
        if (bad != null) { FarmLog("  " + bad); if (name == "login" && (b.Typed || ++b.Tries > 3)) EndLogin(b, bad); return; } // rien n'a ete tape : on retentera
        if (step == 1) b.Tries = 0; b.Step = name == "login" ? 2 : name == "agree" ? 3 : 4; b.StepEnd = DateTime.Now.AddSeconds(30); b.Slot.Invalidate();
    }
    // Fige l'image de l'ecran, bloque clavier et souris du joueur, fait agir work sur la box dessous, puis remet tout en place.
    async Task<string> Behind(Box b, Func<Veil, Task<string>> work)
    {
        logging = true; bool wasGrid = grid; Box was = Active; IntPtr front = Native.GetForegroundWindow(); Point mouse = Cursor.Position; Veil veil = null; string r = "Connexion interrompue";
        try
        {
            Rectangle z = Bounds; if (WindowState == FormWindowState.Maximized) z.Intersect(Screen.FromControl(this).Bounds); if (!b.Detached) z = Rectangle.Union(z, new Rectangle(area.PointToScreen(Point.Empty), b.Play));
            z.Intersect(SystemInformation.VirtualScreen); veil = new Veil(z); veil.Show(); veil.Update(); await Task.Delay(30);
            Native.BlockInput(true); r = await work(veil);
        }
        catch (Exception x) { FarmLog(x.ToString()); }
        finally { Native.Mouse(Native.Move, mouse); Native.BlockInput(false); }
        if (!exiting)
        {
            if (!minimized)
            {
                LayoutBoxes(); if (!wasGrid && was != null && was.Ready) { FixZ(true); Native.SetForegroundWindow(front == Handle || !Native.IsWindow(front) ? was.Hwnd : front); } else { Native.SetForegroundWindow(front == Handle || front == b.Hwnd || !Native.IsWindow(front) ? Handle : front); FixZ(false); }
                await Task.Delay(140); if (!exiting && wasGrid) FixZ(false);
            }
        }
        if (veil != null) { veil.Close(); veil.Dispose(); } logging = false; return r;
    }
    // Clic reel sur un point de l'image de la box. Rend null si tout va bien, sinon la raison.
    async Task<string> Press(Box b, Point img, double f, Veil veil)
    {
        IntPtr h = b.Hwnd; uint keep = Native.NOMOVE | Native.NOSIZE; bool fresh = Native.GetForegroundWindow() != h, there = false; Point p = Point.Empty;
        if (fresh) { if (!b.Detached) { Point want = area.PointToScreen(Point.Empty); if (ClientOf(b).Location != want) Native.Pos(h, IntPtr.Zero, new Rectangle(want, Size.Empty), Native.NOZORDER | Native.NOSIZE); } Native.SetForegroundWindow(h); }
        for (int i = 0; i < 20 && !there; i++)
        {
            if (fresh || i > 0) await Task.Delay(50); if (exiting || h != b.Hwnd || !b.Ready) return "Connexion interrompue";
            Rectangle c = ClientOf(b); p = new Point(c.X + (int)Math.Round(img.X * f), c.Y + (int)Math.Round(img.Y * f)); there = Mine(b, p) && Native.GetForegroundWindow() == h;
            if (!there && i % 4 == 3) { Native.Pos(h, veil.Handle, Rectangle.Empty, keep); Native.Pos(h, new IntPtr(-2), Rectangle.Empty, keep); Native.SetForegroundWindow(h); }
        }
        if (!there) return "La box n'a pas pu passer devant"; veil.Raise(); if (fresh) await Task.Delay(120); there = false;
        for (int i = 0; i < 10 && !there; i++) { Native.Mouse(Native.Move, p); await Task.Delay(50); if (exiting || !b.Ready) return "Connexion interrompue"; there = Mine(b, p) && Math.Abs(Cursor.Position.X - p.X) + Math.Abs(Cursor.Position.Y - p.Y) <= 6; }
        if (!there) return "Souris indisponible"; bool sw = SystemInformation.MouseButtonsSwapped;
        Native.Mouse(sw ? 8 : 2, p); await Task.Delay(60); Native.Mouse(sw ? 16 : 4, p); await Task.Delay(90); return null;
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
    async Task<bool> Erase(Box b) { Native.Key(b.Hwnd, 0x23); await Task.Delay(20); for (int i = 0; i < 40; i++) { if (Native.GetForegroundWindow() != b.Hwnd) return false; Native.Key(b.Hwnd, 8); if (i % 4 == 3) await Task.Delay(16); } return true; }
    // Chaque caractere n'est envoye que si la box est toujours devant : le mot de passe ne peut pas partir ailleurs.
    async Task<bool> Write(Box b, string t, bool keys) { foreach (char c in t) { if (exiting || Native.GetForegroundWindow() != b.Hwnd) return false; if (keys) Native.TypeKey(b.Hwnd, c); else Native.TypeChar(c); await Task.Delay(22); } return true; }
    async Task<string> TypeAccount(Box b, Sight v, double k, Veil veil)
    {
        b.Typed = false; Account a = Vault.Get(b.Acct); string[] who = a == null ? null : a.Open(); if (who == null) { b.Typed = true; return "Compte illisible : saisis-le à nouveau"; }
        double f = k / v.Scale; Point id = new Point(v.At.X + (int)(76 * v.Scale), v.At.Y - (int)(54 * v.Scale)), pw = new Point(id.X, v.At.Y - (int)(32 * v.Scale)); string r; bool keys = false; int ink = 0;
        r = await Press(b, id, f, veil); if (r != null) return r;
        for (int t = 0; t < 2; t++)
        {   // deux facons de taper : caracteres directs, puis touches du clavier si le jeu ignore les premiers
            if (await InkOf(b, v, 0, 0) > 3) { if (!await Erase(b)) return "Connexion interrompue"; if (await InkOf(b, v, 0, -1) > 3) { b.Typed = true; return "Identifiant déjà rempli : connecte-toi à la main"; } }
            keys = t == 1; if (!await Write(b, who[0], keys)) return "Connexion interrompue"; ink = await InkOf(b, v, 0, 1); FarmLog("  identifiant, facon " + (t + 1) + " : " + (ink > 3 ? "ecrit" : "pas de texte")); if (ink > 3) break;
        }
        b.Typed = true; if (ink <= 3) return "Saisie refusée : connecte-toi à la main";
        r = await Press(b, pw, f, veil); if (r != null) return r; if (await InkOf(b, v, 1, 0) > 3) { if (!await Erase(b)) return "Connexion interrompue"; await InkOf(b, v, 1, -1); } ink = await InkOf(b, v, 0, 1);
        if (!await Write(b, who[1], keys)) return "Connexion interrompue"; int secret = await InkOf(b, v, 1, 1), now = await InkOf(b, v, 0, 1);
        if (secret <= 3 || Math.Abs(now - ink) > 2) { FarmLog("  mot de passe : champ " + secret + ", identifiant " + ink + " -> " + now); if (Math.Abs(now - ink) > 2) await Erase(b); return "Mot de passe non saisi : connecte-toi à la main"; }
        FarmLog("  mot de passe : ecrit"); return await Press(b, v.At, f, veil);
    }
}
