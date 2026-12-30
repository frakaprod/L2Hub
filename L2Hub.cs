// L2 Hub - lance et regroupe jusqu'a 6 clients Lineage 2 dans une seule fenetre.
// N'injecte rien, ne lit pas la memoire du jeu, n'envoie aucune touche aux clients :
// deplace/redimensionne les fenetres et affiche les miniatures DWM de Windows.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

[assembly: AssemblyTitle("L2 Hub")]
[assembly: AssemblyProduct("L2 Hub")]

static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct WINDOWPOS { public IntPtr hwnd, after; public int x, y, cx, cy; public uint flags; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct THUMB { public int flags; public RECT dest, src; public byte opacity; public int visible, clientOnly; }

    public delegate bool EnumProc(IntPtr h, IntPtr l);
    public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);

    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
    [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int c);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint c);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, WinEventProc p, uint pid, uint th, uint f);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
    [DllImport("dwmapi.dll")] public static extern int DwmRegisterThumbnail(IntPtr dst, IntPtr src, out IntPtr t);
    [DllImport("dwmapi.dll")] public static extern int DwmUnregisterThumbnail(IntPtr t);
    [DllImport("dwmapi.dll")] public static extern int DwmUpdateThumbnailProperties(IntPtr t, ref THUMB p);
    [DllImport("dwmapi.dll")] public static extern int DwmQueryThumbnailSourceSize(IntPtr t, out SIZE s);

    public const uint NOSIZE = 1, NOMOVE = 2, NOZORDER = 4, NOACTIVATE = 0x10, FRAMECHANGED = 0x20, NOOWNERZORDER = 0x200, ASYNC = 0x4000;

    public static bool Responds(IntPtr h)
    {
        IntPtr r;
        return SendMessageTimeout(h, 0, IntPtr.Zero, IntPtr.Zero, 2, 60, out r) != IntPtr.Zero;
    }
    // Un client qui charge ne doit jamais bloquer le logiciel.
    public static void Pos(IntPtr h, IntPtr after, Rectangle r, uint f)
    {
        if (!Responds(h)) f |= ASYNC;
        SetWindowPos(h, after, r.X, r.Y, r.Width, r.Height, f | NOACTIVATE | NOOWNERZORDER);
    }
    public static string ClassOf(IntPtr h)
    {
        StringBuilder s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString();
    }
}

class Config
{
    public string Path = "", Args = "";
    public int Delay = 8, Hotkeys = 0;
    public bool Fit = true, AutoUpdate = true, Configured = false; // Configured : premiere configuration validee
    public string[] Names = { "Box 1", "Box 2", "Box 3", "Box 4", "Box 5", "Box 6" };

    static string FileName
    {
        get
        {
            string d = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "L2Hub");
            Directory.CreateDirectory(d);
            return System.IO.Path.Combine(d, "config.ini");
        }
    }
    public static Config Load()
    {
        Config c = new Config();
        try
        {
            if (!File.Exists(FileName)) return c;
            foreach (string line in File.ReadAllLines(FileName))
            {
                int i = line.IndexOf('='); if (i < 1) continue;
                string k = line.Substring(0, i), v = line.Substring(i + 1); int n;
                if (k == "path") c.Path = v;
                else if (k == "args") c.Args = v;
                else if (k == "fit") c.Fit = v == "1";
                else if (k == "configured") c.Configured = v == "1";
                else if (k == "autoupdate") c.AutoUpdate = v == "1";
                else if (k.StartsWith("name") && int.TryParse(k.Substring(4), out n) && n >= 0 && n < c.Names.Length) c.Names[n] = v;
                else if (int.TryParse(v, out n))
                {
                    if (k == "delay") c.Delay = Math.Max(1, Math.Min(120, n));
                    else if (k == "hotkeys") c.Hotkeys = Math.Max(0, Math.Min(4, n));
                }
            }
        }
        catch (Exception) { }
        return c;
    }
    public void Save()
    {
        List<string> l = new List<string>();
        l.Add("path=" + Path); l.Add("args=" + Args); l.Add("delay=" + Delay);
        l.Add("hotkeys=" + Hotkeys); l.Add("fit=" + (Fit ? "1" : "0")); l.Add("configured=" + (Configured ? "1" : "0")); l.Add("autoupdate=" + (AutoUpdate ? "1" : "0"));
        for (int i = 0; i < Names.Length; i++) l.Add("name" + i + "=" + Names[i]);
        try { File.WriteAllLines(FileName, l.ToArray()); } catch (Exception) { }
    }
}

// Mise a jour : lit la derniere version publiee sur GitHub, telecharge l'installateur,
// verifie son empreinte SHA-256 puis le lance. BuildInfo est genere a la compilation.
class Updater
{
    public Version Latest; public string Url, Sha, Notes = "", Error;
    public static Version Current { get { return new Version(BuildInfo.Version); } }
    public static bool Configured { get { return BuildInfo.Repo.Length > 0; } }

    static HttpWebRequest Request(string url)
    {
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
        HttpWebRequest q = (HttpWebRequest)WebRequest.Create(url);
        q.UserAgent = "L2Hub/" + BuildInfo.Version; q.Timeout = 15000; q.ReadWriteTimeout = 30000; return q;
    }
    // Renvoie vrai si une version plus recente existe.
    public bool Check()
    {
        try
        {
            string j;
            using (WebResponse a = Request(BuildInfo.Api + "/repos/" + BuildInfo.Repo + "/releases/latest").GetResponse())
            using (StreamReader sr = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) j = sr.ReadToEnd();
            Match t = Regex.Match(j, "\"tag_name\"\\s*:\\s*\"v?(\\d+\\.\\d+\\.\\d+)\"");
            if (!t.Success) { Error = "réponse inattendue de GitHub"; return false; }
            Latest = new Version(t.Groups[1].Value);
            Match f = Regex.Match(j, "\"name\"\\s*:\\s*\"L2Hub-Setup\\.exe\"(.*?)\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Singleline);
            if (f.Success)
            {
                Url = f.Groups[2].Value;
                Match d = Regex.Match(f.Groups[1].Value, "\"digest\"\\s*:\\s*\"sha256:([0-9a-fA-F]{64})\"");
                if (d.Success) Sha = d.Groups[1].Value.ToLowerInvariant();
            }
            Match b = Regex.Match(j, "\"body\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (b.Success) Notes = Regex.Unescape(b.Groups[1].Value.Replace("\\/", "/")).Replace("\r", "").Trim();
            if (Latest <= Current) return false;
            if (Url == null || Sha == null || !Url.StartsWith(BuildInfo.Dl + "/" + BuildInfo.Repo + "/releases/download/", StringComparison.OrdinalIgnoreCase))
            { Error = "installateur absent ou invalide dans la version publiée"; return false; }
            return true;
        }
        catch (WebException ex)
        {
            HttpWebResponse h = ex.Response as HttpWebResponse;
            Error = h != null && h.StatusCode == HttpStatusCode.NotFound ? "aucune version publiée" : "connexion à GitHub impossible"; return false;
        }
        catch (Exception ex) { Error = ex.Message; return false; }
    }
    // Telecharge a cote du programme (dossier protege) et non dans Temp.
    public string Download(Action<int> progress)
    {
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "update"); Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "L2Hub-Setup.exe");
        using (WebResponse a = Request(Url).GetResponse())
        using (Stream i = a.GetResponseStream()) using (FileStream o = File.Create(file))
        {
            byte[] b = new byte[65536]; long done = 0, total = a.ContentLength; int n;
            while ((n = i.Read(b, 0, b.Length)) > 0) { o.Write(b, 0, n); done += n; if (total > 0) progress((int)(done * 100 / total)); }
        }
        string h;
        using (SHA256 x = SHA256.Create()) using (FileStream f = File.OpenRead(file)) h = BitConverter.ToString(x.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
        if (h != Sha) { File.Delete(file); throw new Exception("Le fichier téléchargé est abîmé. Réessaie plus tard."); }
        return file;
    }
}

class Box
{
    public int Index;
    public Process Proc;
    public IntPtr Hwnd, Thumb, Candidate;
    public DateTime Started, CandidateSince, AttachedAt, KillAt = DateTime.MaxValue;
    public Size NativeSize;
    public SlotPanel Slot;
    public bool Ready { get { return Hwnd != IntPtr.Zero && Native.IsWindow(Hwnd); } }
}

class SlotPanel : Panel
{
    public Box Box; public MainForm Main;
    public SlotPanel() { DoubleBuffered = true; ResizeRedraw = true; Cursor = Cursors.Hand; }
    public int HeaderH { get { return Main.S(24); } }
    public Rectangle ThumbArea
    {
        get { int m = Main.S(3); return new Rectangle(m, HeaderH, Math.Max(1, Width - 2 * m), Math.Max(1, Height - HeaderH - m)); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        bool act = Main.Active == Box && Box.Ready; // derniere box jouee
        using (SolidBrush b = new SolidBrush(act ? Color.FromArgb(196, 148, 58) : Color.FromArgb(48, 50, 58))) e.Graphics.FillRectangle(b, ClientRectangle);
        using (SolidBrush b = new SolidBrush(Color.FromArgb(18, 19, 23))) e.Graphics.FillRectangle(b, ThumbArea);
        Color fg = act ? Color.Black : Color.Gainsboro;
        TextFormatFlags f = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(e.Graphics, (Box.Index + 1) + "  " + Main.Cfg.Names[Box.Index], Font, new Rectangle(Main.S(6), 0, Width - Main.S(12), HeaderH), fg, f);
        if (!Box.Ready)
            TextRenderer.DrawText(e.Graphics, Main.SlotText(Box), Font, ThumbArea, Color.Gray, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
    }
}

class MainForm : Form
{
    public Config Cfg = Config.Load();
    public Box Active;
    const int N = 6, Cols = 3, Rows = 2, KeyGrid = 8;
    Box[] boxes = new Box[N];
    bool grid = true; // true : les 6 miniatures ; false : une box en grand
    Queue<Box> queue = new Queue<Box>();
    DateTime lastLaunch = DateTime.MinValue;
    Panel area; FlowLayoutPanel bar; Label status;
    Button bFit;
    Timer timer = new Timer();
    bool moving, minimized, exiting, hotkeysOn;
    Size sizeAtMove;
    IntPtr hook; Native.WinEventProc hookProc;
    float scale = 1f;

    public int S(int v) { return (int)Math.Round(v * scale); }

    public MainForm()
    {
        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
        Text = "L2 Hub"; Font = new Font("Segoe UI", 9f); BackColor = Color.FromArgb(28, 29, 34); ForeColor = Color.Gainsboro;
        AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.CenterScreen; MinimumSize = new Size(S(800), S(520));
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        Size = new Size(Math.Min(S(1500), wa.Width - S(40)), Math.Min(S(900), wa.Height - S(40)));

        area = new Panel(); area.Dock = DockStyle.Fill; area.BackColor = Color.FromArgb(18, 19, 23);
        area.Resize += delegate { LayoutSlots(); if (!moving) LayoutBoxes(); };
        area.MouseDown += delegate { if (!grid && Active != null) SwitchTo(Active); };
        bar = new FlowLayoutPanel(); bar.Dock = DockStyle.Top; bar.Height = S(40); bar.Padding = new Padding(S(4)); bar.WrapContents = false;
        AddButton("▶ Tout lancer", delegate { foreach (Box b in boxes) Enqueue(b); });
        AddButton("Retour à la grille", delegate { ShowGrid(); });
        bFit = AddButton("", delegate { Cfg.Fit = !Cfg.Fit; Cfg.Save(); UpdateFitText(); LayoutBoxes(); if (!grid && Active != null) SwitchTo(Active); });
        AddButton("Réglages", delegate { Settings(); });
        AddButton("Tout fermer", delegate { if (AnyAlive() && Confirm("Fermer toutes les box ?")) { queue.Clear(); foreach (Box b in boxes) CloseBox(b); } });
        status = new Label(); status.AutoSize = true; status.Margin = new Padding(S(10), S(8), 0, 0); status.ForeColor = Color.Gray; bar.Controls.Add(status);
        UpdateFitText();
        Controls.Add(area); Controls.Add(bar);
        WindowState = FormWindowState.Maximized;

        for (int i = 0; i < N; i++)
        {
            Box b = new Box(); b.Index = i; boxes[i] = b;
            SlotPanel p = new SlotPanel(); p.Box = b; p.Main = this; b.Slot = p;
            p.MouseClick += delegate(object o, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) { if (b.Ready) SwitchTo(b); else if (b.Proc == null) Enqueue(b); }
                else if (e.Button == MouseButtons.Right) SlotMenu(b, e.Location);
            };
            area.Controls.Add(p);
        }
        timer.Interval = 400; timer.Tick += delegate { Tick(); };
    }

    Button AddButton(string t, EventHandler h)
    {
        Button b = new Button(); b.Text = t; b.AutoSize = true; b.Height = S(30); b.FlatStyle = FlatStyle.Flat; b.BackColor = Color.FromArgb(48, 50, 58);
        b.FlatAppearance.BorderSize = 0; b.TabStop = false; b.Click += h; bar.Controls.Add(b); return b;
    }
    void UpdateFitText() { bFit.Text = Cfg.Fit ? "Taille : ajustée au cadre" : "Taille : celle du jeu"; }
    bool Confirm(string t) { return MessageBox.Show(this, t, "L2 Hub", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; }
    bool AnyAlive() { foreach (Box b in boxes) if (b.Proc != null) return true; return false; }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        LayoutSlots();
        hookProc = OnForeground;
        hook = Native.SetWinEventHook(3, 3, IntPtr.Zero, hookProc, 0, 0, 0);
        SetHotkeys(true);
        timer.Start();
        if (Cfg.AutoUpdate) CheckUpdate(false);
        if (!Cfg.Configured) Settings(); // une seule fois, au premier lancement
        if (File.Exists(Cfg.Path)) OfferAdopt();
        ready = true;
    }

    // ---------- Mise a jour ----------
    bool ready, checking; Updater pending;
    void CheckUpdate(bool manual)
    {
        if (!Updater.Configured) { if (manual) MessageBox.Show(this, "Les mises à jour ne sont pas encore activées dans cette version.", "L2 Hub"); return; }
        if (checking) return;
        checking = true;
        Thread t = new Thread(delegate()
        {
            Updater u = new Updater(); bool found = u.Check();
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    checking = false;
                    if (found) pending = u;
                    else if (manual) MessageBox.Show(this, u.Error == null ? "Tu as déjà la dernière version (" + BuildInfo.Version + ")." : "Vérification impossible : " + u.Error + ".", "L2 Hub");
                });
            }
            catch (Exception) { }
        });
        t.IsBackground = true; t.Start();
    }
    void ShowUpdate(Updater u)
    {
        using (Form f = Dialog("Mise à jour disponible", 440, 260))
        {
            Label l = new Label(); l.SetBounds(S(16), S(14), S(408), S(58));
            l.Text = "L2 Hub " + u.Latest + " est disponible (tu as la " + BuildInfo.Version + ").\nMets le logiciel à jour pour continuer avec la dernière version." + (AnyAlive() ? "\nTes box ouvertes seront fermées." : "");
            TextBox n = new TextBox(); n.Multiline = true; n.ReadOnly = true; n.ScrollBars = ScrollBars.Vertical; n.TabStop = false; n.SetBounds(S(16), S(78), S(408), S(110));
            n.Text = (u.Notes.Length > 0 ? u.Notes : "Améliorations et corrections.").Replace("\n", Environment.NewLine);
            ProgressBar pb = new ProgressBar(); pb.SetBounds(S(16), S(196), S(408), S(10)); pb.Visible = false;
            Button go = new Button(); go.Text = "Mettre à jour"; go.SetBounds(S(304), S(216), S(120), S(30));
            Button later = new Button(); later.Text = "Plus tard"; later.DialogResult = DialogResult.Cancel; later.SetBounds(S(206), S(216), S(90), S(30));
            bool busy = false; string file = null;
            f.FormClosing += delegate(object o, FormClosingEventArgs e) { if (busy) e.Cancel = true; };
            go.Click += delegate
            {
                busy = true; go.Enabled = later.Enabled = false; go.Text = "Téléchargement…"; pb.Visible = true;
                Thread t = new Thread(delegate()
                {
                    string err = null;
                    try { file = u.Download(delegate(int p) { f.BeginInvoke((MethodInvoker)delegate { pb.Value = Math.Min(100, p); }); }); }
                    catch (Exception ex) { err = ex.Message; }
                    f.BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        if (err == null) { f.DialogResult = DialogResult.OK; return; }
                        go.Enabled = later.Enabled = true; go.Text = "Réessayer"; pb.Visible = false; MessageBox.Show(f, "Mise à jour impossible :\n" + err, "L2 Hub");
                    });
                });
                t.IsBackground = true; t.Start();
            };
            f.Controls.AddRange(new Control[] { l, go, later, n, pb }); f.ActiveControl = go; f.AcceptButton = go; f.CancelButton = later;
            if (f.ShowDialog(this) != DialogResult.OK) return;
            updating = true; setup = file; Close();
        }
    }
    bool updating; string setup;

    // Reprend des clients restes ouverts (ex : apres un plantage du logiciel).
    void OfferAdopt()
    {
        List<Process> l = Unclaimed(DateTime.MinValue);
        if (l.Count == 0 || !Confirm(l.Count + " client(s) L2 déjà ouvert(s). Les reprendre dans le logiciel ?")) return;
        foreach (Process p in l)
            foreach (Box b in boxes) if (b.Proc == null) { b.Proc = p; b.Started = DateTime.Now; b.Slot.Invalidate(); break; }
    }
    List<Process> Unclaimed(DateTime since)
    {
        List<Process> l = new List<Process>();
        if (Cfg.Path.Length == 0) return l;
        foreach (Process p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Cfg.Path)))
        {
            bool ok = true;
            foreach (Box b in boxes) if (b.Proc != null && b.Proc.Id == p.Id) ok = false;
            try { if (ok && p.StartTime < since) ok = false; } catch (Exception) { ok = false; }
            if (ok) l.Add(p);
        }
        return l;
    }

    // ---------- Lancement ----------
    void Enqueue(Box b)
    {
        if (!File.Exists(Cfg.Path)) { Settings(); if (!File.Exists(Cfg.Path)) return; }
        if (b.Proc != null || queue.Contains(b)) return;
        queue.Enqueue(b); b.Slot.Invalidate();
    }
    void Launch(Box b)
    {
        lastLaunch = DateTime.Now;
        try
        {
            ProcessStartInfo si = new ProcessStartInfo(Cfg.Path, Cfg.Args);
            si.WorkingDirectory = Path.GetDirectoryName(Cfg.Path); si.UseShellExecute = false;
            b.Started = DateTime.Now; b.Proc = Process.Start(si);
        }
        catch (Exception ex)
        {
            b.Proc = null; queue.Clear();
            MessageBox.Show(this, "Impossible de lancer le jeu :\n" + ex.Message, "L2 Hub");
        }
        foreach (Box x in boxes) x.Slot.Invalidate();
    }
    public string SlotText(Box b)
    {
        if (b.Proc != null) return "Chargement…";
        if (queue.Contains(b)) return "En attente…";
        return "Clic pour lancer";
    }

    void Tick()
    {
        if (exiting) return;
        if (queue.Count > 0 && (DateTime.Now - lastLaunch).TotalSeconds >= Cfg.Delay) Launch(queue.Dequeue());
        int n = 0;
        foreach (Box b in boxes)
        {
            if (b.Proc == null) continue;
            if (HasExited(b))
            {
                // Certains clients se relancent eux-memes : on recupere le nouveau processus.
                List<Process> l = b.Hwnd == IntPtr.Zero && b.KillAt == DateTime.MaxValue ? Unclaimed(b.Started) : new List<Process>();
                if (l.Count > 0) { b.Proc = l[0]; continue; }
                Release(b); continue;
            }
            if (DateTime.Now > b.KillAt) { try { b.Proc.Kill(); } catch (Exception) { } b.KillAt = DateTime.MaxValue; continue; }
            if (b.Hwnd != IntPtr.Zero && !Native.IsWindow(b.Hwnd)) DropWindow(b);
            if (b.Hwnd == IntPtr.Zero) FindWindow(b);
            if (b.Ready) { n++; UpdateThumb(b); }
        }
        status.Text = n + "/" + N + " box" + (queue.Count > 0 ? "  –  " + queue.Count + " en attente" : "");
        if (!moving && !minimized) LayoutBoxes();
        if (pending != null && ready && Enabled && grid && !minimized) { Updater u = pending; pending = null; BeginInvoke((MethodInvoker)delegate { ShowUpdate(u); }); }
        IntPtr fg = Native.GetForegroundWindow();
        Box fb = ByHwnd(fg);
        if (grid && fb != null && !Settled(fb)) Native.SetForegroundWindow(Handle); // un client qui charge ne vole pas la main
        if (Enabled && !minimized && (fb != null || fg == Handle)) FixZ(false);
        SetHotkeys(fb != null || fg == Handle);
    }
    static bool HasExited(Box b) { try { return b.Proc.HasExited; } catch (Exception) { return true; } }

    void FindWindow(Box b)
    {
        IntPtr sure = IntPtr.Zero, maybe = IntPtr.Zero; int pid = b.Proc.Id;
        Native.EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            uint p; Native.GetWindowThreadProcessId(h, out p);
            if (p != pid || !Native.IsWindowVisible(h)) return true;
            string c = Native.ClassOf(h);
            if (c == "#32770") return true;                       // boite de dialogue
            if (c.IndexOf("Viewport", StringComparison.OrdinalIgnoreCase) >= 0) { sure = h; return false; }
            Native.RECT r; Native.GetClientRect(h, out r);
            if (r.R >= 640 && r.B >= 480) maybe = h;              // evite l'ecran de demarrage
            return true;
        }, IntPtr.Zero);
        if (sure != IntPtr.Zero) { Attach(b, sure); return; }
        if (maybe != b.Candidate) { b.Candidate = maybe; b.CandidateSince = DateTime.Now; }
        else if (maybe != IntPtr.Zero && (DateTime.Now - b.CandidateSince).TotalSeconds > 3) Attach(b, maybe);
    }

    // ---------- Fenetres collees ----------
    void Attach(Box b, IntPtr h)
    {
        b.Hwnd = h; b.AttachedAt = DateTime.Now;
        Native.RECT r; Native.GetClientRect(h, out r); b.NativeSize = new Size(r.R, r.B);
        StripFrame(h);
        if (Native.DwmRegisterThumbnail(Handle, h, out b.Thumb) != 0) b.Thumb = IntPtr.Zero;
        if (minimized) Native.ShowWindowAsync(h, 7);
        else
        {
            LayoutBoxes(); Native.Pos(h, Handle, Rectangle.Empty, Native.NOMOVE | Native.NOSIZE);
            if (Native.GetForegroundWindow() == h) Native.SetForegroundWindow(grid || Active == null ? Handle : Active.Hwnd);
        }
        Prio(b);
        b.Slot.Invalidate();
    }
    static void StripFrame(IntPtr h)
    {
        const int frame = 0x00C00000 | 0x00040000 | 0x00080000 | 0x00010000 | 0x00020000; // titre, bords, menu, boutons
        int s = Native.GetWindowLong(h, -16);
        if ((s & frame) != 0) { Native.SetWindowLong(h, -16, s & ~frame); Native.Pos(h, IntPtr.Zero, Rectangle.Empty, Native.NOMOVE | Native.NOSIZE | Native.NOZORDER | Native.FRAMECHANGED); }
    }
    void DropWindow(Box b)
    {
        if (b.Thumb != IntPtr.Zero) Native.DwmUnregisterThumbnail(b.Thumb);
        b.Thumb = b.Hwnd = b.Candidate = IntPtr.Zero;
        if (Active == b)
        {
            Active = null; if (!grid) ShowGrid();
        }
        b.Slot.Invalidate();
    }
    void Release(Box b) { DropWindow(b); b.Proc = null; b.KillAt = DateTime.MaxValue; b.Slot.Invalidate(); }

    Rectangle Target(Box b)
    {
        Rectangle r = area.RectangleToScreen(area.ClientRectangle);
        if (!Cfg.Fit && b.NativeSize.Width <= r.Width && b.NativeSize.Height <= r.Height)
            r = new Rectangle(r.X + (r.Width - b.NativeSize.Width) / 2, r.Y + (r.Height - b.NativeSize.Height) / 2, b.NativeSize.Width, b.NativeSize.Height);
        return r;
    }
    void LayoutBoxes()
    {
        if (minimized || !IsHandleCreated) return;
        foreach (Box b in boxes)
        {
            if (b == null || !b.Ready || Native.IsIconic(b.Hwnd)) { if (b != null && b.Ready) Native.ShowWindowAsync(b.Hwnd, 4); continue; }
            StripFrame(b.Hwnd);
            Rectangle t = Target(b); Native.RECT r; Native.GetWindowRect(b.Hwnd, out r);
            if (r.L != t.X || r.T != t.Y || r.R - r.L != t.Width || r.B - r.T != t.Height) Native.Pos(b.Hwnd, IntPtr.Zero, t, Native.NOZORDER);
        }
    }
    // Ordre voulu : box active, puis le logiciel, puis les autres box cachees derriere lui.
    void FixZ(bool raise)
    {
        uint f = Native.NOMOVE | Native.NOSIZE;
        if (!grid && Active != null && Active.Ready) RaiseActive(raise, f);
        for (IntPtr n = Native.GetWindow(Handle, 3); n != IntPtr.Zero; )
        {   // une box en arriere-plan passee devant : on la renvoie derriere
            IntPtr prev = Native.GetWindow(n, 3); Box b = ByHwnd(n);
            if (b != null && (grid || b != Active)) Native.Pos(n, Handle, Rectangle.Empty, f);
            n = prev;
        }
    }
    void RaiseActive(bool raise, uint f)
    {
        IntPtr n = Native.GetWindow(Handle, 2);
        while (!raise && n != IntPtr.Zero) { if (n == Active.Hwnd) raise = true; n = Native.GetWindow(n, 2); }
        if (raise)
        {   // aller-retour "toujours visible" : seule facon fiable de remonter la fenetre d'un autre programme
            Native.Pos(Active.Hwnd, new IntPtr(-1), Rectangle.Empty, f);
            Native.Pos(Active.Hwnd, new IntPtr(-2), Rectangle.Empty, f);
        }
        n = Active.Hwnd;
        do n = Native.GetWindow(n, 2); while (n != IntPtr.Zero && !Native.IsWindowVisible(n));
        if (n != Handle) Native.SetWindowPos(Handle, Active.Hwnd, 0, 0, 0, 0, f | Native.NOACTIVATE | Native.NOOWNERZORDER);
    }
    void Prio(Box b)
    {
        try { b.Proc.PriorityClass = grid || b == Active ? ProcessPriorityClass.Normal : ProcessPriorityClass.BelowNormal; } catch (Exception) { }
    }
    static bool Settled(Box b) { return (DateTime.Now - b.AttachedAt).TotalSeconds > 10; }
    void SetView(bool g)
    {
        grid = g;
        foreach (Box x in boxes) { x.Slot.Visible = g; x.Slot.Invalidate(); if (x.Ready) { Prio(x); UpdateThumb(x); } }
        Text = g || Active == null ? "L2 Hub" : "L2 Hub – " + Cfg.Names[Active.Index];
        if (!minimized) LayoutBoxes();
    }
    void SetActive(Box b) { Active = b; SetView(false); if (!minimized) FixZ(true); }
    void ShowGrid()
    {
        SetView(true);
        if (WindowState == FormWindowState.Minimized) return;
        Native.SetForegroundWindow(Handle); FixZ(false);
    }
    void SwitchTo(Box b)
    {
        if (!b.Ready) return;
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Maximized;
        SetActive(b); Native.SetForegroundWindow(b.Hwnd);
    }
    Box ByHwnd(IntPtr h) { if (h != IntPtr.Zero) foreach (Box b in boxes) if (b.Hwnd == h) return b; return null; }

    void OnForeground(IntPtr hk, uint ev, IntPtr h, int obj, int child, uint th, uint time)
    {
        if (exiting) return;
        Box b = ByHwnd(h);
        SetHotkeys(b != null || h == Handle);
        if (b == null || minimized) return;
        if (grid || b != Active) { if (Settled(b)) SetActive(b); else FixZ(false); }
        else FixZ(false);
    }
    protected override void OnActivated(EventArgs e) { base.OnActivated(e); if (minimized || exiting || boxes[N - 1] == null) return;
        FixZ(true);
    }
    protected override void OnMove(EventArgs e) { base.OnMove(e); if (area != null && Size == sizeAtMove) LayoutBoxes(); }
    protected override void OnResizeBegin(EventArgs e) { base.OnResizeBegin(e); moving = true; sizeAtMove = Size; }
    protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); moving = false; LayoutBoxes(); }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        bool m = WindowState == FormWindowState.Minimized;
        if (m == minimized || boxes[N - 1] == null) return;
        minimized = m;
        foreach (Box b in boxes) if (b.Ready) Native.ShowWindowAsync(b.Hwnd, m ? 7 : 4);
        if (!m && !grid) BeginInvoke((MethodInvoker)delegate { if (!grid && Active != null) SwitchTo(Active); });
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x46 && !minimized && !exiting && !grid && Active != null && Active.Ready && !Native.IsIconic(Active.Hwnd))
        {   // WM_WINDOWPOSCHANGING : le logiciel ne passe jamais devant la box active
            Native.WINDOWPOS p = (Native.WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(Native.WINDOWPOS));
            if ((p.flags & Native.NOZORDER) == 0) { p.after = Active.Hwnd; Marshal.StructureToPtr(p, m.LParam, false); }
        }
        else if (m.Msg == 0x312)
        {
            int id = m.WParam.ToInt32();
            if (id >= 1 && id <= N) { if (!grid && boxes[id - 1] == Active) ShowGrid(); else SwitchTo(boxes[id - 1]); }
            else if (id == KeyGrid) ShowGrid();
        }
        base.WndProc(ref m);
    }

    // ---------- Raccourcis : actifs seulement quand L2 ou le logiciel est au premier plan ----------
    public static readonly string[] HotkeyNames = { "Ctrl + Maj + 1…6 (8 : grille)", "Pavé numérique 1…6 (8 : grille)", "Alt + 1…6 (8 : grille)", "Ctrl + 1…6 (8 : grille)", "Aucun" };
    void SetHotkeys(bool on)
    {
        if (on == hotkeysOn) return;
        hotkeysOn = on;
        uint[] mods = { 6, 0, 1, 2 };
        foreach (int id in new int[] { 1, 2, 3, 4, 5, 6, KeyGrid })
        {
            if (!on) Native.UnregisterHotKey(Handle, id);
            else if (Cfg.Hotkeys < 4) Native.RegisterHotKey(Handle, id, mods[Cfg.Hotkeys] | 0x4000, (uint)((Cfg.Hotkeys == 1 ? 0x60 : 0x30) + id));
        }
    }

    // ---------- Miniatures ----------
    void LayoutSlots()
    {
        if (boxes[N - 1] == null) return;
        int g = S(6), w = (area.ClientSize.Width - g * (Cols + 1)) / Cols, h = (area.ClientSize.Height - g * (Rows + 1)) / Rows;
        foreach (Box b in boxes) b.Slot.SetBounds(g + b.Index % Cols * (w + g), g + b.Index / Cols * (h + g), Math.Max(S(60), w), Math.Max(S(60), h));
        foreach (Box b in boxes) if (b.Ready) UpdateThumb(b);
    }
    void UpdateThumb(Box b)
    {
        if (b.Thumb == IntPtr.Zero) return;
        Native.SIZE s;
        if (Native.DwmQueryThumbnailSourceSize(b.Thumb, out s) != 0 || s.W < 1 || s.H < 1) return;
        Rectangle a = b.Slot.ThumbArea; a.Location = PointToClient(b.Slot.PointToScreen(a.Location));
        double k = Math.Min((double)a.Width / s.W, (double)a.Height / s.H);
        int w = (int)(s.W * k), h = (int)(s.H * k), x = a.X + (a.Width - w) / 2, y = a.Y + (a.Height - h) / 2;
        Native.THUMB t = new Native.THUMB(); t.flags = 1 | 4 | 8;
        t.dest.L = x; t.dest.T = y; t.dest.R = x + w; t.dest.B = y + h; t.opacity = 255; t.visible = grid ? 1 : 0;
        Native.DwmUpdateThumbnailProperties(b.Thumb, ref t);
    }
    void SlotMenu(Box b, Point at)
    {
        ContextMenuStrip m = new ContextMenuStrip();
        if (b.Proc == null) m.Items.Add("Lancer", null, delegate { Enqueue(b); });
        else m.Items.Add("Fermer cette box", null, delegate { if (Confirm("Fermer " + Cfg.Names[b.Index] + " ?")) CloseBox(b); });
        m.Items.Add("Renommer…", null, delegate
        {
            using (Form f = Dialog("Renommer", 320, 110))
            {
                TextBox t = new TextBox(); t.Text = Cfg.Names[b.Index]; t.SetBounds(S(12), S(14), S(296), S(24)); f.Controls.Add(t); OkButton(f);
                if (f.ShowDialog(this) == DialogResult.OK && t.Text.Trim().Length > 0) { Cfg.Names[b.Index] = t.Text.Trim(); Cfg.Save(); b.Slot.Invalidate(); }
            }
        });
        m.Show(b.Slot, at);
    }

    // ---------- Reglages ----------
    Form Dialog(string title, int w, int h)
    {
        Form f = new Form(); f.Text = title; f.Font = Font; f.AutoScaleMode = AutoScaleMode.None; f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = f.MinimizeBox = false;
        f.ShowInTaskbar = false; f.StartPosition = FormStartPosition.CenterParent; f.ClientSize = new Size(S(w), S(h)); return f;
    }
    void OkButton(Form f)
    {
        Button ok = new Button(); ok.Text = "OK"; ok.DialogResult = DialogResult.OK; ok.SetBounds(f.ClientSize.Width - S(102), f.ClientSize.Height - S(42), S(90), S(30)); f.Controls.Add(ok); f.AcceptButton = ok;
    }
    void Settings()
    {
        bool first = !Cfg.Configured; int top = first ? 64 : 0;
        using (Form f = Dialog(first ? "Première configuration" : "Réglages", 560, 474))
        {
            string[] labels = { "Fichier L2.exe (dossier system)", "Arguments (facultatif)", "Délai entre 2 lancements (s)", "Raccourcis", "Taille des box", "Noms des box" };
            for (int i = 0; i < labels.Length; i++) { Label l = new Label(); l.Text = labels[i]; l.SetBounds(S(16), S(19 + i * 40), S(200), S(22)); f.Controls.Add(l); }
            TextBox path = new TextBox(); path.Text = Cfg.Path; path.SetBounds(S(220), S(16), S(230), S(24));
            Button br = new Button(); br.Text = "Parcourir"; br.SetBounds(S(456), S(14), S(88), S(28));
            br.Click += delegate
            {
                using (OpenFileDialog d = new OpenFileDialog()) { d.Filter = "Client Lineage 2 (*.exe)|*.exe"; if (d.ShowDialog(f) == DialogResult.OK) path.Text = d.FileName; }
            };
            TextBox args = new TextBox(); args.Text = Cfg.Args; args.SetBounds(S(220), S(56), S(324), S(24));
            NumericUpDown del = new NumericUpDown(); del.Minimum = 1; del.Maximum = 120; del.Value = Cfg.Delay; del.SetBounds(S(220), S(96), S(70), S(24));
            ComboBox hk = new ComboBox(); hk.DropDownStyle = ComboBoxStyle.DropDownList; hk.Items.AddRange(HotkeyNames); hk.SelectedIndex = Cfg.Hotkeys; hk.SetBounds(S(220), S(136), S(324), S(24));
            ComboBox fit = new ComboBox(); fit.DropDownStyle = ComboBoxStyle.DropDownList; fit.Items.AddRange(new object[] { "Ajustée au cadre", "Celle du jeu" }); fit.SelectedIndex = Cfg.Fit ? 0 : 1; fit.SetBounds(S(220), S(176), S(324), S(24));
            TextBox[] names = new TextBox[N];
            for (int i = 0; i < N; i++) { names[i] = new TextBox(); names[i].Text = Cfg.Names[i]; names[i].MaxLength = 40; names[i].SetBounds(S(220 + i % 2 * 166), S(216 + i / 2 * 34), S(158), S(24)); f.Controls.Add(names[i]); }
            Label ver = new Label(); ver.Text = "Version " + BuildInfo.Version; ver.SetBounds(S(16), S(345), S(200), S(22));
            CheckBox au = new CheckBox(); au.Text = "Chercher les mises à jour au démarrage"; au.Checked = Cfg.AutoUpdate; au.SetBounds(S(220), S(342), S(324), S(24));
            Button chk = new Button(); chk.Text = "Vérifier maintenant"; chk.SetBounds(S(220), S(374), S(158), S(30)); bool check = false;
            chk.Click += delegate { check = true; f.DialogResult = DialogResult.OK; };
            chk.Visible = !first;
            f.Controls.AddRange(new Control[] { path, br, args, del, hk, fit, ver, au, chk }); OkButton(f);
            Button no = new Button(); no.Text = "Annuler"; no.DialogResult = DialogResult.Cancel; no.SetBounds(f.ClientSize.Width - S(200), f.ClientSize.Height - S(42), S(90), S(30)); f.Controls.Add(no); f.CancelButton = no; f.ActiveControl = path;
            if (first)
            {
                foreach (Control c in f.Controls) c.Top += S(top);
                f.ClientSize = new Size(f.ClientSize.Width, f.ClientSize.Height + S(top));
                Label hi = new Label(); hi.SetBounds(S(16), S(14), S(528), S(56)); f.Controls.Add(hi);
                hi.Text = "Bienvenue dans L2 Hub ! Indique où se trouve ton jeu et règle le logiciel à ta façon.\nCette fenêtre ne s'affichera plus. Tu pourras tout modifier avec le bouton « Réglages ».";
                no.Text = "Plus tard";
                f.FormClosing += delegate(object o, FormClosingEventArgs e)
                {
                    if (f.DialogResult != DialogResult.OK || File.Exists(path.Text.Trim().Trim('"'))) return;
                    e.Cancel = true; MessageBox.Show(f, "Choisis d'abord le fichier L2.exe de ton jeu (dossier system) avec « Parcourir ».", "L2 Hub"); path.Focus();
                };
            }
            if (f.ShowDialog(this) != DialogResult.OK) return;
            SetHotkeys(false); Cfg.Configured = true;
            Cfg.Path = path.Text.Trim().Trim('"'); Cfg.Args = args.Text.Trim(); Cfg.Delay = (int)del.Value; Cfg.Hotkeys = hk.SelectedIndex; Cfg.Fit = fit.SelectedIndex == 0; Cfg.AutoUpdate = au.Checked;
            for (int i = 0; i < N; i++) if (names[i].Text.Trim().Length > 0) Cfg.Names[i] = names[i].Text.Trim();
            Cfg.Save(); SetHotkeys(true); UpdateFitText(); LayoutBoxes();
            foreach (Box b in boxes) b.Slot.Invalidate();
            if (check) CheckUpdate(true);
        }
    }

    // ---------- Fermeture ----------
    void CloseBox(Box b)
    {
        if (b.Proc == null) return;
        if (b.Ready) { Native.PostMessage(b.Hwnd, 0x10, IntPtr.Zero, IntPtr.Zero); b.KillAt = DateTime.Now.AddSeconds(5); }
        else b.KillAt = DateTime.Now;
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (AnyAlive())
        {
            if (e.CloseReason == CloseReason.UserClosing && !updating && !Confirm("Quitter et fermer toutes les box ?")) { e.Cancel = true; return; }
            exiting = true; timer.Stop(); Hide();
            foreach (Box b in boxes) CloseBox(b);
            DateTime end = DateTime.Now.AddSeconds(5);
            foreach (Box b in boxes)
            {
                if (b.Proc == null) continue;
                try { if (!b.Proc.WaitForExit(Math.Max(0, (int)(end - DateTime.Now).TotalMilliseconds))) b.Proc.Kill(); } catch (Exception) { }
            }
        }
        exiting = true; timer.Stop(); SetHotkeys(false);
        if (hook != IntPtr.Zero) Native.UnhookWinEvent(hook);
        Cfg.Save();
        if (updating)
        {
            try { ProcessStartInfo si = new ProcessStartInfo(setup, "/S /RELAUNCH=1"); si.UseShellExecute = false; Process.Start(si); }
            catch (Exception ex) { MessageBox.Show("Impossible de lancer la mise à jour :\n" + ex.Message, "L2 Hub"); }
        }
    }
}

static class Program
{
    [STAThread]
    static void Main()
    {
        bool first;
        using (System.Threading.Mutex mx = new System.Threading.Mutex(true, "L2Hub-instance", out first))
        {
            if (!first) { MessageBox.Show("L2 Hub est déjà ouvert.", "L2 Hub"); return; }
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
