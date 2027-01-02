// L2 Hub - lance et regroupe jusqu'a 12 clients Lineage 2 dans une seule fenetre.
// N'injecte rien, ne lit pas la memoire du jeu, n'envoie aucune touche aux clients :
// deplace/redimensionne les fenetres et affiche les miniatures DWM de Windows.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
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
    [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUT { public uint size, tick; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUT i);
    public static double IdleMs() { LASTINPUT i = new LASTINPUT(); i.size = 8; return GetLastInputInfo(ref i) ? unchecked((uint)Environment.TickCount - i.tick) : 1e9; }
    [DllImport("user32.dll")] public static extern bool AdjustWindowRectEx(ref RECT r, int style, bool menu, int ex);
    [DllImport("user32.dll")] public static extern bool FlashWindow(IntPtr h, bool on);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int c);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);
    [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, WinEventProc p, uint pid, uint th, uint f);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public int type, dx, dy, data, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT64 { public int type, pad, dx, dy, data, flags, time, pad2; public IntPtr extra; }
    [DllImport("user32.dll", EntryPoint = "SendInput")] static extern uint Send32(uint n, INPUT[] i, int size);
    [DllImport("user32.dll", EntryPoint = "SendInput")] static extern uint Send64(uint n, INPUT64[] i, int size);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref Point p);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint f);
    // Vraie souris : deplacement (0x8001 + 0x4000 = position absolue sur tous les ecrans) ou bouton.
    public static void Mouse(int flags, Point p)
    {
        Rectangle v = SystemInformation.VirtualScreen; int x = 0, y = 0;
        if ((flags & 1) != 0) { x = (int)Math.Ceiling((p.X - v.X) * 65536.0 / v.Width) + 1; y = (int)Math.Ceiling((p.Y - v.Y) * 65536.0 / v.Height) + 1; }
        if (IntPtr.Size == 8) { INPUT64 i = new INPUT64(); i.dx = x; i.dy = y; i.flags = flags; Send64(1, new INPUT64[] { i }, Marshal.SizeOf(typeof(INPUT64))); }
        else { INPUT i = new INPUT(); i.dx = x; i.dy = y; i.flags = flags; Send32(1, new INPUT[] { i }, Marshal.SizeOf(typeof(INPUT))); }
    }
    public const int Move = 0xC001;
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
    // Messages envoyes a une fenetre precise, sans toucher au clavier ni a la souris du joueur.
    public static void PostKey(IntPtr h, int vk) { int l = 1 | (int)MapVirtualKey((uint)vk, 0) << 16; if (vk >= 0x23 && vk <= 0x28) l |= 1 << 24; PostMessage(h, 0x100, new IntPtr(vk), new IntPtr(l)); PostMessage(h, 0x101, new IntPtr(vk), new IntPtr(unchecked((int)0xC0000000) | l)); }
    public static void PostChar(IntPtr h, char c) { PostMessage(h, 0x102, new IntPtr(c), new IntPtr(1)); }
    public static void SendChar(IntPtr h, char c) { IntPtr r; SendMessageTimeout(h, 0x102, new IntPtr(c), new IntPtr(1), 2, 200, out r); }
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] s);
    [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] s);
    // Relie un instant nos entrees a celles du jeu pour y marquer le bouton gauche comme enfonce. Toujours suivi de Hold(h, false).
    public static bool Hold(IntPtr h, bool on)
    {
        uint p, t = GetWindowThreadProcessId(h, out p), me = GetCurrentThreadId(); if (t == 0 || on && !Responds(h)) return false;
        if (!on) { Lift(); AttachThreadInput(me, t, false); return true; }
        if (!AttachThreadInput(me, t, true)) return false; byte[] k = new byte[256]; GetKeyboardState(k); k[1] |= 0x80; SetKeyboardState(k); return true;
    }
    public static void Lift() { byte[] k = new byte[256]; GetKeyboardState(k); k[1] &= 0x7F; SetKeyboardState(k); }
    public static void SendMouse(IntPtr h, uint m, int w, Point p) { IntPtr r; SendMessageTimeout(h, m, new IntPtr(w), new IntPtr(p.Y << 16 | p.X & 0xFFFF), 2, 300, out r); }
    public static void Post(IntPtr h, uint m, int w, Point p) { PostMessage(h, m, new IntPtr(w), new IntPtr(p.Y << 16 | p.X & 0xFFFF)); }
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    // Image d'une fenetre cachee derriere une autre (Windows 8.1 et plus). null si Windows ne la donne pas.
    public static Bitmap Picture(IntPtr h)
    {
        RECT c; if (IsHungAppWindow(h) || !GetClientRect(h, out c) || c.R < 120 || c.B < 120) return null;
        Bitmap b = new Bitmap(c.R, c.B, System.Drawing.Imaging.PixelFormat.Format32bppRgb); bool ok;
        using (Graphics g = Graphics.FromImage(b)) { IntPtr dc = g.GetHdc(); try { ok = PrintWindow(h, dc, 3); } finally { g.ReleaseHdc(dc); } }
        if (!ok) { b.Dispose(); return null; }
        return Real(b, Stretch(h));
    }
    // Ramene l'image a la taille reelle du jeu quand Windows l'agrandit. Selon les versions, Windows donne l'image agrandie, ou l'image d'origine dans un cadre trop grand.
    public static Bitmap Real(Bitmap b, double k)
    {
        if (k <= 1.01) return b; int w = (int)Math.Round(b.Width / k), h = (int)Math.Round(b.Height / k); bool empty = true;
        for (int i = 1; i < 60 && empty; i++) { Color a = b.GetPixel(b.Width - 1 - (b.Width - w) / 2, b.Height * i / 60), c = b.GetPixel(b.Width * i / 60, b.Height - 1 - (b.Height - h) / 2); empty = a.R + a.G + a.B + c.R + c.G + c.B < 12; }
        Bitmap r = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (Graphics g = Graphics.FromImage(r)) { if (empty) g.DrawImage(b, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel); else { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality; g.DrawImage(b, new Rectangle(0, 0, w, h)); } }
        b.Dispose(); return r;
    }
    // Agrandissement applique par Windows a un jeu qui ne gere pas l'echelle d'affichage.
    public static double Stretch(IntPtr h) { try { uint d = GetDpiForWindow(h); return d == 0 ? 1 : Math.Max(1, Ui.Scale * 96.0 / d); } catch (EntryPointNotFoundException) { return 1; } }
    [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);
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
    public int Delay = 5;
    public bool Farm = true; public bool[] FarmOn = new bool[Max]; public double FarmScale = 0; public string Display = ""; public double Zoom = 1; public int PersoWay = -1; public bool LoginOk; // LoginOk : une connexion automatique a deja abouti ; Display : affichage de ce PC lors de la derniere mesure ; Zoom : taille des boutons du jeu constatee avec cet affichage // auto-farm : bouton affiche, box cochees, echelle du bouton trouvee la derniere fois
    public bool AutoRestart = true, Sounds = true, Alerts = true, AutoUpdate = true, Configured = false; // Configured : premiere configuration validee
    public const int Max = 12;
    public string Win = ""; // place de L2 Hub : x,y,largeur,hauteur,agrandi
    public int Bar = 0; // position de la barre : 0 haut, 1 bas, 2 gauche, 3 droite
    public int Count = 6, Cols = 3; // nombre de box et de box par ligne ; le nombre de lignes en decoule
    public int Rows { get { return RowsFor(Count, Cols); } }
    public static int RowsFor(int n, int cols) { return (n + cols - 1) / cols; }
    public string[] Names = new string[Max], Acct = new string[Max]; // Acct : dernier compte choisi pour chaque box
    public Config() { for (int i = 0; i < Max; i++) { Names[i] = "Box " + (i + 1); FarmOn[i] = true; Acct[i] = ""; } }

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
        Config c = new Config(); bool old = false;
        try
        {
            if (!File.Exists(FileName)) return c;
            foreach (string line in File.ReadAllLines(FileName))
            {
                int i = line.IndexOf('='); if (i < 1) continue;
                string k = line.Substring(0, i), v = line.Substring(i + 1); int n;
                if (k == "path") c.Path = v;
                else if (k == "args") c.Args = v;
                else if (k == "win") c.Win = v;
                else if (k == "autofarm") c.Farm = v == "1";
                else if (k == "farmbox") { for (int j = 0; j < Max && j < v.Length; j++) c.FarmOn[j] = v[j] == '1'; }
                else if (k == "display") c.Display = v;
                else if (k == "persochoix") { int q; if (int.TryParse(v, out q) && q >= 0 && q <= 8) c.PersoWay = q; }
                else if (k == "loginok") c.LoginOk = v == "1";
                else if (k == "zoom") { int q; if (int.TryParse(v, out q) && q >= 60 && q <= 400) c.Zoom = q / 100.0; }
                else if (k == "farmscale") { int q; if (int.TryParse(v, out q) && q >= 80 && q <= 200) c.FarmScale = q / 100.0; }
                else if (k == "configured") c.Configured = v == "1";
                else if (k == "autorestart") c.AutoRestart = v == "1";
                else if (k == "sounds") c.Sounds = v == "1";
                else if (k == "alerts") c.Alerts = v == "1";
                else if (k == "autoupdate") c.AutoUpdate = v == "1";
                else if (k.StartsWith("acct") && int.TryParse(k.Substring(4), out n) && n >= 0 && n < Max) c.Acct[n] = v;
                else if (k.StartsWith("name") && int.TryParse(k.Substring(4), out n) && n >= 0 && n < c.Names.Length) c.Names[n] = v;
                else if (int.TryParse(v, out n))
                {
                    if (k == "count") c.Count = Math.Max(1, Math.Min(Max, n));
                    else if (k == "bar") c.Bar = Math.Max(0, Math.Min(3, n));
                    else if (k == "cols") c.Cols = Math.Max(1, Math.Min(Max, n));
                    else if (k == "delay") c.Delay = Math.Max(1, Math.Min(120, n));
                    else if (k == "hotkeys") old = true;
                }
            }
        }
        catch (Exception) { }
        c.Cols = Math.Min(c.Cols, c.Count);
        if (old && c.Delay == 8) c.Delay = 5; // ancien delai par defaut (versions 1.0.0 et 1.0.1)
        return c;
    }
    public void Save()
    {
        List<string> l = new List<string>();
        l.Add("path=" + Path); l.Add("args=" + Args); l.Add("win=" + Win); l.Add("delay=" + Delay); l.Add("count=" + Count); l.Add("cols=" + Cols); l.Add("bar=" + Bar);
        l.Add("configured=" + (Configured ? "1" : "0")); l.Add("autorestart=" + (AutoRestart ? "1" : "0")); l.Add("sounds=" + (Sounds ? "1" : "0")); l.Add("alerts=" + (Alerts ? "1" : "0")); l.Add("autoupdate=" + (AutoUpdate ? "1" : "0"));
        string on = ""; foreach (bool f in FarmOn) on += f ? "1" : "0"; l.Add("autofarm=" + (Farm ? "1" : "0")); l.Add("farmbox=" + on); l.Add("display=" + Display); l.Add("persochoix=" + PersoWay); l.Add("loginok=" + (LoginOk ? "1" : "0")); l.Add("zoom=" + (int)Math.Round(Zoom * 100)); l.Add("farmscale=" + (int)Math.Round(FarmScale * 100));
        for (int i = 0; i < Names.Length; i++) { l.Add("name" + i + "=" + Names[i]); if (Acct[i].Length > 0) l.Add("acct" + i + "=" + Acct[i]); }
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
            if (Latest <= Current) return false;
            if (Url == null || Sha == null || !Url.StartsWith(BuildInfo.Dl + "/" + BuildInfo.Repo + "/releases/download/", StringComparison.OrdinalIgnoreCase))
            { Error = "installateur absent ou invalide dans la version publiée"; return false; }
            Notes = History();
            return true;
        }
        catch (WebException ex)
        {
            HttpWebResponse h = ex.Response as HttpWebResponse;
            Error = h != null && h.StatusCode == HttpStatusCode.NotFound ? "aucune version publiée" : "connexion à GitHub impossible"; return false;
        }
        catch (Exception ex) { Error = ex.Message; return false; }
    }
    // Nouveautes de toutes les versions que le joueur n'a pas encore, la plus recente d'abord. Lignes "# x" : titre de version.
    string History()
    {
        StringBuilder o = new StringBuilder();
        try
        {
            string j;
            using (WebResponse a = Request(BuildInfo.Api + "/repos/" + BuildInfo.Repo + "/releases?per_page=30").GetResponse())
            using (StreamReader sr = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) j = sr.ReadToEnd();
            SortedDictionary<Version, string> all = new SortedDictionary<Version, string>();
            foreach (Match m in Regex.Matches(j, "\"tag_name\"\\s*:\\s*\"v?(\\d+\\.\\d+\\.\\d+)\".*?\"body\"\\s*:\\s*(?:null|\"((?:[^\"\\\\]|\\\\.)*)\")", RegexOptions.Singleline))
            {
                Version v = new Version(m.Groups[1].Value);
                if (v > Current && v <= Latest) all[v] = Regex.Unescape(m.Groups[2].Value.Replace("\\/", "/")).Replace("\r", "").Trim();
            }
            List<Version> l = new List<Version>(all.Keys); l.Reverse();
            foreach (Version v in l) o.Append("# Version " + v + "\n" + (all[v].Length > 0 ? all[v] : "- Améliorations et corrections") + "\n");
        }
        catch (Exception) { }
        return o.Length > 0 ? o.ToString() : "# Version " + Latest + "\n- Améliorations et corrections\n";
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
    public SlotPanel Slot;
    public string Alert; public DateTime AlertAt, Touched, Alive, ConnSince, LastConn, HungSince; public bool Hung, Restart, Extra, Crashed, Adopted, Asked; // Asked : fermeture demandee dans L2 Hub, memorisee jusqu'a la fin du processus // Extra : box ponctuelle, sa case disparait a la fermeture
    public bool Detached, Full; public Rectangle Spot; public int Style; // sortie de L2 Hub : vraie fenetre, ailleurs a l'ecran
    public Size Play; // taille du jeu
    public string Acct = ""; public int Step, Gone, Way; public bool Looking; public string Screen = ""; public bool Offered; public DateTime Known; public int Probe; public DateTime StepEnd, Scan, Clicked; // connexion automatique : 1 attend l'ecran de connexion, 2 identifiants envoyes, 3 conditions acceptees, 4 serveur choisi
    public FarmHit Hit, Back; public int Look; public bool Farming, NoFarm; // auto-farm : place du bouton dans la fenetre, en marche, bouton introuvable au dernier essai
    public DateTime RelaunchAt = DateTime.MaxValue; public readonly List<DateTime> Crashes = new List<DateTime>();
    public bool Ready { get { return Hwnd != IntPtr.Zero && Native.IsWindow(Hwnd); } }
}

class SlotPanel : Canvas
{
    public Box Box; public MainForm Main; bool hot; public int Spin; Rectangle view; // place exacte de l'image du jeu dans la case
    public Rectangle View { get { return view; } set { if (view != value) { view = value; Invalidate(); } } }
    public SlotPanel() { Cursor = Cursors.Hand; BackColor = Ui.Night; }
    public int HeaderH { get { return Ui.S(38); } }
    public Rectangle ThumbArea
    {
        get { int m = Ui.S(8); return new Rectangle(m, HeaderH, Math.Max(1, Width - 2 * m), Math.Max(1, Height - HeaderH - m)); }
    }
    GButton redo, skip;
    public void Arm(EventHandler again, EventHandler ignore)
    {
        redo = new GButton("Relancer", true); skip = new GButton("Ignorer", false); redo.Visible = skip.Visible = false; redo.Click += again; skip.Click += ignore; Controls.Add(redo); Controls.Add(skip);
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e); if (redo == null) return;
        Rectangle t = ThumbArea; int w = redo.Width + Ui.S(10) + skip.Width, y = Math.Min(t.Bottom - redo.Height - Ui.S(8), SpinArea.Bottom + Ui.S(62));
        redo.Location = new Point(t.X + (t.Width - w) / 2, y); skip.Location = new Point(redo.Right + Ui.S(10), y);
    }
    public void ShowAlert() { skip.Text = Box.RelaunchAt != DateTime.MaxValue ? "Annuler" : "Ignorer"; redo.Visible = skip.Visible = Box.Alert != null; Invalidate(); }
    public Rectangle MenuArea { get { return new Rectangle(Width - Ui.S(40), 0, Ui.S(40), HeaderH); } }
    public Rectangle SpinArea { get { Rectangle t = ThumbArea; int k = Math.Max(Ui.S(24), Math.Min(Ui.S(96), t.Height * 2 / 5)); return new Rectangle(t.X + (t.Width - k) / 2, t.Y + t.Height / 2 - k / 2 - Ui.S(18), k, k); } }
    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; bool act = Main.Active == Box && Box.Ready; // derniere box jouee
        Rectangle all = new Rectangle(0, 0, Width - 1, Height - 1), t = ThumbArea;
        Ui.Leaf(g, ClientRectangle, act ? Color.FromArgb(84, 58, 30) : hot ? Color.FromArgb(66, 47, 30) : Color.FromArgb(50, 36, 24), Color.FromArgb(26, 19, 14));
        using (SolidBrush b = new SolidBrush(Color.FromArgb(12, 8, 6))) g.FillRectangle(b, t);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (Box.Alert != null)
        {
            g.SetClip(t); g.Clear(Ui.AlertBg); double pulse = .5 + .5 * Math.Sin(Environment.TickCount / 260.0);
            Rectangle k = SpinArea; Ui.Glow(g, Rectangle.Inflate(k, Ui.S(90), Ui.S(26)), Color.FromArgb((int)(70 + 110 * pulse), Ui.Alarm)); Ui.Ghost(g, k, .9f);
            TextRenderer.DrawText(g, Box.Alert, Ui.Big, new Rectangle(t.X, k.Bottom + Ui.S(4), t.Width, Ui.S(30)), Ui.Light, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
            bool auto = Box.RelaunchAt != DateTime.MaxValue; string sub = auto ? "Relance dans " + Math.Max(1, (int)Math.Ceiling((Box.RelaunchAt - DateTime.Now).TotalSeconds)) + " s" : "à " + Box.AlertAt.ToString("HH:mm");
            if (k.Bottom + Ui.S(52) <= redo.Top) TextRenderer.DrawText(g, sub, Ui.Body, new Rectangle(t.X, k.Bottom + Ui.S(32), t.Width, Ui.S(24)), Ui.Muted, TextFormatFlags.HorizontalCenter);
            g.ResetClip();
        }
        else if (Box.Ready && !view.IsEmpty)
        {   // l'image garde ses proportions : le reste de la case est habille de cuir, avec un double filet dore
            g.SetClip(t);
            Ui.Leaf(g, t, Color.FromArgb(44, 31, 21), Color.FromArgb(24, 17, 12));
            Ui.Glow(g, new RectangleF(t.X - t.Width * .1f, t.Y - t.Height * .25f, t.Width * 1.2f, t.Height * 1.5f), Color.FromArgb(70, 170, 96, 40)); Ui.Grain(g, t);
            int band = view.Y - t.Y;
            if (band > Ui.S(26)) { Ui.Rule(g, t.X + t.Width / 5, t.Right - t.Width / 5, t.Y + band / 2, true); Ui.Rule(g, t.X + t.Width / 5, t.Right - t.Width / 5, t.Bottom - band / 2, true); }
            g.SmoothingMode = SmoothingMode.None; int k = Math.Max(1, Ui.S(1));
            using (SolidBrush b = new SolidBrush(Ui.Bronze)) g.FillRectangle(b, Rectangle.Inflate(view, 4 * k, 4 * k));
            using (SolidBrush b = new SolidBrush(Color.FromArgb(20, 14, 10))) g.FillRectangle(b, Rectangle.Inflate(view, 3 * k, 3 * k));
            using (SolidBrush b = new SolidBrush(act ? Ui.Light : Ui.Gold)) g.FillRectangle(b, Rectangle.Inflate(view, k, k));
            using (SolidBrush b = new SolidBrush(Color.Black)) g.FillRectangle(b, view);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.ResetClip();
        }
        if (!Box.Ready && Box.Alert == null)
        {
            g.SetClip(t);
            Ui.Glow(g, new RectangleF(t.X - t.Width * .1f, t.Y - t.Height * .25f, t.Width * 1.2f, t.Height * 1.5f), Color.FromArgb(hot ? 130 : 80, 150, 84, 34)); Ui.Grain(g, t);
            Rectangle k = SpinArea; bool wait = Main.Busy(Box);
            Ui.Ghost(g, k, hot || wait ? .95f : .38f);
            if (wait)
                using (Pen p = new Pen(Ui.Gold, 3 * Ui.Scale)) { Rectangle o = Rectangle.Inflate(k, Ui.S(12), Ui.S(12)); g.DrawArc(p, o, Spin, 80); g.DrawArc(p, o, Spin + 180, 80); }
            Rectangle x = new Rectangle(t.X, k.Bottom + Ui.S(16), t.Width, Ui.S(30));
            TextRenderer.DrawText(g, Main.SlotText(Box), Ui.Body, x, hot || wait ? Ui.Light : Ui.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top);
            g.ResetClip();
        }
        using (Pen p = new Pen(Color.FromArgb(70, 50, 30))) g.DrawRectangle(p, t.X - 1, t.Y - 1, t.Width + 1, t.Height + 1);
        using (Pen p = new Pen(Box.Alert != null ? Ui.Alarm : act ? Ui.Gold : hot ? Color.FromArgb(160, 122, 64) : Ui.Bronze, act || Box.Alert != null ? 2 * Ui.Scale : 1)) g.DrawRectangle(p, all);
        Ui.Corners(g, all, act || hot ? Ui.Light : Ui.Gold);
        // numero dans une gemme, puis nom
        float cy = HeaderH / 2f + Ui.S(1), cx = Ui.S(27);
        Ui.Gem(g, cx, cy, Ui.S(13), act ? Color.FromArgb(150, 48, 30) : Color.FromArgb(74, 26, 18), Ui.Gold);
        TextRenderer.DrawText(g, (Box.Index + 1).ToString(), Ui.Body, new Rectangle((int)cx - Ui.S(14), (int)cy - Ui.S(14), Ui.S(29), Ui.S(28)), Ui.Light, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        using (Font f = Ui.Title(15))
        using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
        using (SolidBrush b = new SolidBrush(act ? Ui.Light : Ui.Parchment))
        {
            if (Box.Farming) { FarmButton.Swords(g, Width - Ui.S(54), cy, Ui.S(9)); using (Pen p = new Pen(FarmButton.Green, 2 * Ui.Scale)) g.DrawEllipse(p, Width - Ui.S(65), cy - Ui.S(11), Ui.S(22), Ui.S(22)); }
            sf.Trimming = StringTrimming.EllipsisCharacter; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; float h = f.GetHeight(g);
            g.DrawString(Main.Cfg.Names[Box.Index] + (Box.Detached ? "  (détachée)" : "") + Main.AccountTag(Box), f, b, new RectangleF(Ui.S(46), cy - h / 2, Math.Max(1, Width - Ui.S(46 + (Box.Farming ? 72 : 44))), h + 2), sf);
        }
        using (SolidBrush b = new SolidBrush(hot ? Ui.Light : Ui.Muted)) for (int i = 0; i < 3; i++) g.FillEllipse(b, Width - Ui.S(33) + i * Ui.S(7), cy - Ui.S(2), Ui.S(4), Ui.S(4));
    }
}

partial class MainForm : Form
{
    public Config Cfg = Config.Load();
    public Box Active;
    const int N = Config.Max; // cases creees ; seules les Cfg.Count premieres sont affichees
    Box[] boxes = new Box[N];
    bool grid = true; // true : les 6 miniatures ; false : une box en grand
    Queue<Box> queue = new Queue<Box>();
    DateTime lastLaunch = DateTime.MinValue;
    Canvas area; HeaderBar bar; GButton back, plus; List<GButton> buttons = new List<GButton>(); Timer anim = new Timer();
    
    Timer timer = new Timer();
    bool moving, minimized, exiting, settling, wasMax = true;
    Size sizeAtMove;
    IntPtr hook; Native.WinEventProc hookProc;
    static int S(int v) { return Ui.S(v); }

    public MainForm()
    {
        Text = "L2 Hub"; Font = Ui.Body; BackColor = Ui.Night; ForeColor = Ui.Parchment; Ui.DarkTitle(this);
        AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.CenterScreen; MinimumSize = new Size(S(800), S(520));
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        Size = new Size(Math.Min(S(1500), wa.Width - S(40)), Math.Min(S(900), wa.Height - S(40)));

        area = new Canvas(); area.Dock = DockStyle.Fill; area.BackColor = Ui.Night;
        area.Paint += delegate(object o, PaintEventArgs e)
        {
            Ui.Leaf(e.Graphics, area.ClientRectangle, Color.FromArgb(28, 20, 14), Color.FromArgb(11, 8, 6));
            Ui.Glow(e.Graphics, new RectangleF(-area.Width * .1f, -area.Height * .4f, area.Width * 1.2f, area.Height * 1.3f), Color.FromArgb(60, 170, 92, 36)); Ui.Grain(e.Graphics, area.ClientRectangle);
        };
        area.Resize += delegate { LayoutSlots(); if (!moving && !settling && IsHandleCreated) { settling = true; BeginInvoke((MethodInvoker)delegate { settling = false; CheckRoom(); LayoutBoxes(); }); } }; // une fois la mise en page finie : pas de taille intermediaire
        area.MouseDown += delegate { if (!grid && Active != null) SwitchTo(Active); };
        bar = new HeaderBar();
        AddButton("Tout lancer", true, delegate { foreach (Box b in boxes) if (b.Index < Cfg.Count) Enqueue(b); });
        plus = AddButton("+", false, delegate { OpenExtra(); }); plus.Font = Ui.Big; new ToolTip().SetToolTip(plus, "Ouvrir une box en plus, juste pour cette fois");
        back = AddButton("Retour à la grille", false, delegate { ShowGrid(); }); back.Enabled = false;
        AddButton("Réglages", false, delegate { Settings(); });
        AddButton("Tout fermer", false, delegate { if (AnyAlive() && Confirm("Fermer toutes les box ?")) { queue.Clear(); foreach (Box b in boxes) CloseBox(b); } });
        farm = new FarmButton(); farm.Visible = false; farm.Go += delegate { FarmClick(); }; farm.Setup += delegate { FarmBoxes(); }; bar.Controls.Add(farm);
        bar.Resize += delegate { RefreshTabs(); };
        bar.MouseClick += delegate(object o, MouseEventArgs e)
        {
            if (dragging) return;
            Tab t = bar.TabAt(e.Location); if (t == null) return; Box b = boxes[t.Box];
            if (e.Button == MouseButtons.Right) SlotMenu(b, bar, e.Location); else if (e.Button != MouseButtons.Left) return;
            else if (b.Ready) SwitchTo(b); else ShowGrid();
        };
        HookDrag(bar, delegate(Point q) { Tab t = bar.TabAt(q); return t == null ? null : boxes[t.Box]; });
        PlaceBar(); Controls.Add(area); Controls.Add(bar);
        RestorePlace();

        for (int i = 0; i < N; i++)
        {
            Box b = new Box(); b.Index = i; boxes[i] = b;
            SlotPanel p = new SlotPanel(); p.Box = b; p.Main = this; b.Slot = p;
            HookDrag(p, delegate(Point q) { return p.MenuArea.Contains(q) ? null : b; });
            p.MouseClick += delegate(object o, MouseEventArgs e)
            {
                if (dragging) return;
                if (e.Button == MouseButtons.Left) { if (p.MenuArea.Contains(e.Location)) SlotMenu(b, p, new Point(p.Width - S(20), p.HeaderH)); else if (b.Ready) SwitchTo(b); else if (!Busy(b)) PickAccount(b, p, e.Location, delegate { Enqueue(b); }); }
                else if (e.Button == MouseButtons.Right) SlotMenu(b, p, e.Location);
            };
            p.Arm(delegate { Relaunch(b); }, delegate { Dismiss(b); }); area.Controls.Add(p);
        }
        timer.Interval = 400; timer.Tick += delegate { Tick(); };
        anim.Interval = 40; anim.Tick += delegate { beat++; if (grid && !minimized) foreach (Box b in boxes) if (b.Alert != null) { if (beat % 3 == 0) b.Slot.Invalidate(b.Slot.ThumbArea); } else if (!b.Ready && Busy(b)) { b.Slot.Spin = (b.Slot.Spin + 6) % 360; b.Slot.Invalidate(Rectangle.Inflate(b.Slot.SpinArea, S(16), S(16))); } };
        anim.Start();
    }

    GButton AddButton(string t, bool primary, EventHandler h)
    {
        GButton b = new GButton(t, primary); b.Tag = b.Width; buttons.Add(b); b.TabStop = false; b.NoFocus(); b.Click += h; bar.Controls.Add(b); return b;
    }
    static readonly DockStyle[] Docks = { DockStyle.Top, DockStyle.Bottom, DockStyle.Left, DockStyle.Right };
    static int BarSize(int side) { return side >= 2 ? S(178) : S(78); }
    void RestorePlace()
    {
        string[] p = Cfg.Win.Split(','); int[] v = new int[5]; bool ok = p.Length == 5;
        for (int i = 0; ok && i < 5; i++) ok = int.TryParse(p[i], out v[i]);
        if (ok)
        {
            Rectangle r = new Rectangle(v[0], v[1], v[2], v[3]); ok = false;
            foreach (Screen c in Screen.AllScreens) { Rectangle x = Rectangle.Intersect(c.WorkingArea, r); if (x.Width >= S(300) && x.Height >= S(200)) ok = true; } // l'ecran existe toujours
            if (ok) { StartPosition = FormStartPosition.Manual; Bounds = r; }
        }
        WindowState = ok && v[4] == 0 ? FormWindowState.Normal : FormWindowState.Maximized;
    }
    void SavePlace()
    {
        Rectangle r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        if (r.Width > 0) Cfg.Win = r.X + "," + r.Y + "," + r.Width + "," + r.Height + "," + (wasMax ? 1 : 0);
    }
    void PlaceBar()
    {
        int side = Cfg.Bar; bar.Side = side; bar.Dock = Docks[side]; if (side >= 2) bar.Width = BarSize(side); else bar.Height = BarSize(side);
        int x = S(190), y = S(80);
        foreach (GButton b in buttons)
        {
            if (side < 2) { b.Width = (int)b.Tag; b.Location = new Point(x, (BarSize(side) - b.Height) / 2); x += b.Width + S(10); }
            else if (b == plus) { b.Width = S(38); b.Location = new Point(S(130), y - b.Height - S(8)); } // a cote de Tout lancer
            else { b.Width = b == buttons[0] ? S(114) : S(158); b.Location = new Point(S(10), y); y += b.Height + S(8); }
        }
        farm.Visible = Cfg.Farm;
        if (Cfg.Farm && side < 2) { farm.Location = new Point(x + S(2), (BarSize(side) - farm.Height) / 2); x = farm.Right + S(8); }
        else if (Cfg.Farm) { farm.Location = new Point((BarSize(side) - farm.Width) / 2 + S(6), y); y = farm.Bottom + S(6); }
        bar.Left0 = side < 2 ? x : y + S(6);
        Toast.Inset = new Size(side == 3 ? BarSize(3) + S(16) : S(16), side == 0 ? S(118) : S(44));
        bar.Invalidate(); RefreshTabs();
    }
    // Zone laissee aux box pour une position de barre donnee (sert a l'apercu des reglages).
    Size ViewFor(int side) { Size c = ClientSize; return side >= 2 ? new Size(Math.Max(1, c.Width - BarSize(side)), c.Height) : new Size(c.Width, Math.Max(1, c.Height - BarSize(side))); }
    int beat;
    bool InUse(Box b) { return b.Index < Cfg.Count || b.Extra; }
    int ShownCount { get { int n = 0; foreach (Box b in boxes) if (InUse(b)) n++; return n; } }
    // Box ponctuelle : utilise la premiere place libre au-dela du nombre choisi dans les reglages, sans modifier ce nombre.
    void OpenExtra()
    {
        if (!File.Exists(Cfg.Path)) { Settings(); if (!File.Exists(Cfg.Path)) return; }
        foreach (Box b in boxes) if (!InUse(b)) { Box x = b; PickAccount(x, plus, new Point(0, plus.Height), delegate { x.Extra = true; LayoutSlots(); Enqueue(x); }); return; }
        Say("Tu as déjà " + N + " box, c'est le maximum.");
    }
    void TidyExtras()
    {
        bool gone = false;
        foreach (Box b in boxes) if (b.Extra && (b.Index < Cfg.Count || !Busy(b) && b.Alert == null)) { b.Extra = false; gone = true; }
        if (gone) LayoutSlots();
    }
    public bool Busy(Box b) { return b.Proc != null || queue.Contains(b); }
    bool Confirm(string t) { return Ui.Ask(this, t, true); }
    void Say(string t) { Ui.Ask(this, t, false); }
    bool AnyAlive() { foreach (Box b in boxes) if (b.Proc != null) return true; return false; }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        LayoutSlots();
        hookProc = OnForeground;
        hook = Native.SetWinEventHook(3, 3, IntPtr.Zero, hookProc, 0, 0, 0);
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
        if (!Updater.Configured) { if (manual) Say("Les mises à jour ne sont pas encore activées dans cette version."); return; }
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
                    else if (manual) Say(u.Error == null ? "Tu as déjà la dernière version (" + BuildInfo.Version + ")." : "Vérification impossible : " + u.Error + ".");
                });
            }
            catch (Exception) { }
        });
        t.IsBackground = true; t.Start();
    }
    void ShowUpdate(Updater u)
    {
        using (GDialog f = new GDialog("Mise à jour disponible", 560, 420))
        {
            f.Text0("L2 Hub " + u.Latest + " est disponible (tu as la " + BuildInfo.Version + ")." + (AnyAlive() ? "\nTes box ouvertes seront fermées pendant la mise à jour." : ""), 24, 10, 512, 42, Ui.Parchment);
            f.Text0("Ce qui change", 24, 56, 512, 24, Ui.Gold); f.Notes(u.Notes, 24, 82, 512, 262);
            GBar pb = new GBar(); f.Put(pb, 24, 352, 512, 10); pb.Visible = false;
            GButton[] bs = f.Buttons("Mettre à jour", "Plus tard"); GButton go = bs[0], later = bs[1]; go.DialogResult = DialogResult.None;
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
                        go.Enabled = later.Enabled = true; go.Text = "Réessayer"; pb.Visible = false; Ui.Ask(f, "Mise à jour impossible :\n" + err, false);
                    });
                });
                t.IsBackground = true; t.Start();
            };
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
            foreach (Box b in boxes) if (b.Proc == null) { if (!InUse(b)) { b.Extra = true; LayoutSlots(); } b.Proc = p; b.Adopted = true; b.Detached = false; b.Started = DateTime.Now; b.Slot.Invalidate(); break; }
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
        ClearAlert(b); queue.Enqueue(b); b.Slot.Invalidate();
    }
    void Launch(Box b)
    {
        lastLaunch = DateTime.Now;
        try
        {
            ProcessStartInfo si = new ProcessStartInfo(Cfg.Path, Cfg.Args);
            si.WorkingDirectory = Path.GetDirectoryName(Cfg.Path); si.UseShellExecute = false;
            b.Started = b.Alive = DateTime.Now; b.Touched = DateTime.MinValue; b.Asked = b.Crashed = false; b.Adopted = false; BeginLogin(b); b.Proc = Process.Start(si);
        }
        catch (Exception ex)
        {
            b.Proc = null; queue.Clear();
            Say("Impossible de lancer le jeu :\n" + ex.Message);
        }
        foreach (Box x in boxes) x.Slot.Invalidate();
    }
    public string SlotText(Box b)
    {
        if (b.Proc != null) return "Chargement…";
        if (queue.Contains(b)) return "En attente…";
        return "Cliquer pour lancer";
    }

    void Tick()
    {
        if (exiting) return;
        if (queue.Count > 0 && (DateTime.Now - lastLaunch).TotalSeconds >= Cfg.Delay) Launch(queue.Dequeue());
        foreach (Box b in boxes) if (b.RelaunchAt <= DateTime.Now) Relaunch(b);
        TidyExtras();
        int n = 0;
        foreach (Box b in boxes)
        {
            if (b.Proc == null) continue;
            if (HasExited(b))
            {
                // Certains clients se relancent eux-memes : on recupere le nouveau processus.
                List<Process> l = b.Hwnd == IntPtr.Zero && !b.Asked && !b.Crashed ? Unclaimed(b.Started) : new List<Process>();
                if (l.Count > 0) { b.Proc = l[0]; continue; }
                bool asked = b.Asked, again = b.Restart, crashed = b.Crashed, loading = b.AttachedAt < b.Started, quit = !loading && Quit(b);
                Release(b); b.Restart = b.Crashed = b.Asked = false;
                if (!again && (asked || quit)) b.Detached = false; // apres un plantage, elle reviendra a la meme place
                if (again) Enqueue(b); else if (!asked && !quit) Fallen(b, loading && !crashed);
                continue;
            }
            if (DateTime.Now > b.KillAt) { try { b.Proc.Kill(); } catch (Exception) { } b.KillAt = DateTime.Now.AddSeconds(5); continue; }
            if (b.Hwnd != IntPtr.Zero && !Native.IsWindow(b.Hwnd)) DropWindow(b);
            if (b.Hwnd == IntPtr.Zero) FindWindow(b);
            if (b.Ready) { n++; UpdateThumb(b); }
        }
        Watch(); RefreshTabs(); FarmTick(); LoginTick(); string bad = "";
        foreach (Box b in boxes) if (b.Alert != null) bad = Cfg.Names[b.Index] + " : " + b.Alert.ToLower();
        List<int> st = new List<int>(); foreach (Box b in boxes) if (InUse(b)) st.Add(b.Alert != null ? 3 : b.Ready ? 2 : Busy(b) ? 1 : 0);
        bar.SetState(st.ToArray(), bad.Length > 0 ? bad : n == 0 && queue.Count == 0 ? "" : n + " / " + st.Count + " en jeu" + (queue.Count > 0 ? ", " + queue.Count + " en attente" : ""));
        if (!moving && !minimized && !farming && !nudging) { CheckRoom(); LayoutBoxes(); }
        if (pending != null && ready && Enabled && grid && !minimized) { Updater u = pending; pending = null; BeginInvoke((MethodInvoker)delegate { ShowUpdate(u); }); }
        IntPtr fg = Native.GetForegroundWindow();
        Box fb = ByHwnd(fg);
        if (!farming && !nudging && grid && fb != null && !fb.Detached && !Settled(fb)) Native.SetForegroundWindow(Handle); // un client qui charge ne vole pas la main
        if (Enabled && !minimized && !farming && !nudging && (fb != null && !fb.Detached || fg == Handle)) FixZ(false);
        foreach (Box b in boxes) if (b.Detached && b.Ready && !Native.IsIconic(b.Hwnd)) { Native.RECT q; if (Native.GetWindowRect(b.Hwnd, out q)) b.Spot = Rectangle.FromLTRB(q.L, q.T, q.R, q.B); }
    }
    // ---------- Alertes ----------
    DateTime lastNet = DateTime.MinValue;
    void Watch()
    {
        IntPtr fg = Native.GetForegroundWindow(); DateTime now = DateTime.Now;
        foreach (Box b in boxes) if (b.Ready && !b.Hung && !Native.IsHungAppWindow(b.Hwnd))
        {
            b.Alive = now; // derniere fois ou le jeu tournait normalement
            if (b.Hwnd == fg) { DateTime t = now.AddMilliseconds(-Native.IdleMs()); if (t > b.Touched) b.Touched = t; } // dernier clic ou touche du joueur dans cette box
        }
        if ((now - lastNet).TotalSeconds < 2) return;
        lastNet = now; HashSet<int> net = Cfg.Alerts ? Net.Connected() : null;
        foreach (Box b in boxes)
        {
            if (b.Proc != null && !HasExited(b)) CheckCrashed(b, now);
            if (b.Proc == null || !b.Ready || !Cfg.Alerts && !Cfg.AutoRestart) { b.ConnSince = b.LastConn = b.HungSince = DateTime.MinValue; b.Hung = false; continue; }
            if (net != null && net.Contains(b.Proc.Id))
            {
                if (b.ConnSince == DateTime.MinValue) b.ConnSince = now;
                b.LastConn = now; if (b.Alert == Lost) ClearAlert(b);
            }
            else if (net != null && b.ConnSince != DateTime.MinValue && (now - b.LastConn).TotalSeconds > 10)
            {   // connecte depuis au moins 30 s puis plus rien : coupe du serveur (et non un passage login -> jeu)
                bool real = (b.LastConn - b.ConnSince).TotalSeconds > 30; b.ConnSince = b.LastConn = DateTime.MinValue;
                if (real) RaiseAlert(b, Lost, true);
            }
            if (!Native.IsHungAppWindow(b.Hwnd)) { b.HungSince = DateTime.MinValue; if (b.Hung) { b.Hung = false; if (b.Alert == Stuck) ClearAlert(b); } }
            else if (b.HungSince == DateTime.MinValue) b.HungSince = now;
            else if (!b.Hung && Cfg.Alerts && (now - b.HungSince).TotalSeconds > 30) { b.Hung = true; RaiseAlert(b, Stuck, true); }
        }
    }
    // Une box s'est fermee sans qu'on l'ait demande. Plantage : relance automatique, avec quelques secondes pour annuler.
    void Fallen(Box b, bool loading)
    {
        DateTime now = DateTime.Now; b.Crashes.RemoveAll(delegate(DateTime t) { return (now - t).TotalMinutes > 10; });
        bool auto = Cfg.AutoRestart && b.Crashes.Count < 3; // trois relances en 10 minutes au plus
        if (auto) { b.Crashes.Add(now); b.RelaunchAt = now.AddSeconds(8); }
        RaiseAlert(b, auto ? "Box plantée" : Cfg.AutoRestart ? "Plante en boucle" : loading ? "Fermée au chargement" : "Box fermée", true);
    }
    // Le joueur a-t-il quitte lui-meme ? L2 plante souvent en se fermant : ni son code de sortie ni ses messages d'erreur ne permettent
    // de le savoir. On regarde donc s'il cliquait ou tapait dans cette box juste avant qu'elle s'arrete.
    static bool Quit(Box b) { return (b.Alive - b.Touched).TotalSeconds < 20; }
    // L2 plante parfois en laissant une fenetre d'erreur ouverte : le processus ne se ferme alors jamais tout seul.
    void CheckCrashed(Box b, DateTime now)
    {
        if (!Cfg.AutoRestart || b.Crashed || b.Asked || b.AttachedAt < b.Started) return;
        bool dead = false; int pid = b.Proc.Id, gone = b.Ready ? 0 : 1;
        Native.EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            uint p; Native.GetWindowThreadProcessId(h, out p);
            if (p != pid || !Native.IsWindowVisible(h) || Native.ClassOf(h) != "#32770") return true;
            StringBuilder t = new StringBuilder(200); Native.GetWindowText(h, t, 200);
            if (gone == 1 || t.ToString().IndexOf("Critical Error", StringComparison.OrdinalIgnoreCase) >= 0) { dead = true; return false; }
            return true;
        }, IntPtr.Zero);
        if (!dead && b.HungSince != DateTime.MinValue && (now - b.HungSince).TotalSeconds > 8) dead = Process.GetProcessesByName("WerFault").Length > 0; // "a cesse de fonctionner"
        if (!dead) return;
        b.Crashed = true; Stop(b);
    }
    const string Lost = "Déconnectée du serveur", Stuck = "Ne répond plus";
    void RaiseAlert(Box b, string what, bool loud)
    {
        bool auto = b.RelaunchAt != DateTime.MaxValue;
        if (!Cfg.Alerts && !auto) return;
        b.Alert = what; b.AlertAt = DateTime.Now; b.Slot.ShowAlert(); if (b.Ready) UpdateThumb(b);
        if (!loud || !Cfg.Alerts) return;
        if (Cfg.Sounds) Sound.Play("alerte.wav");
        Native.FlashWindow(Handle, true);
        if (grid && !minimized && Native.GetForegroundWindow() == Handle) return; // la case rouge est deja sous les yeux du joueur
        Toast.Show(Screen.FromControl(this), Cfg.Names[b.Index], auto ? what + ", relance dans quelques secondes" : what + " à " + b.AlertAt.ToString("HH:mm"), true, auto ? "Annuler" : "Relancer",
            delegate { if (b.Alert == null) return; if (auto) Dismiss(b); else Relaunch(b); }, delegate { if (b.Ready) SwitchTo(b); else ShowGrid(); });
    }
    void ClearAlert(Box b)
    {
        b.RelaunchAt = DateTime.MaxValue;
        if (b.Alert == null) return;
        b.Alert = null; b.Slot.ShowAlert(); Toast.CloseFor(Cfg.Names[b.Index]); if (b.Ready) UpdateThumb(b);
    }
    void Relaunch(Box b)
    {
        ClearAlert(b);
        if (b.Proc == null) Enqueue(b); else { b.Restart = true; CloseBox(b); }
    }

    static bool HasExited(Box b) { try { return b.Proc.HasExited; } catch (Exception) { return true; } }

    void FindWindow(Box b)
    {
        IntPtr sure = IntPtr.Zero, maybe = IntPtr.Zero; int pid = b.Proc.Id;
        Native.EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            uint p; Native.GetWindowThreadProcessId(h, out p);
            if (p != pid || !Native.IsWindowVisible(h) && !b.Adopted) return true; // repris apres un arret brutal : peut etre masquee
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
        b.Play = Size.Empty; Native.RECT cur;
        if (b.Adopted && Native.GetClientRect(h, out cur) && cur.R >= S(300) && cur.B >= S(200)) b.Play = new Size(cur.R, cur.B); // box reprise : on garde sa taille
        b.Style = Native.GetWindowLong(h, -16) & Frame;
        if (!b.Detached) StripFrame(h);
        if (Native.DwmRegisterThumbnail(Handle, h, out b.Thumb) != 0) b.Thumb = IntPtr.Zero;
        if (b.Detached) { PutAt(b, b.Spot, b.Full); Prio(b); b.Slot.Invalidate(); return; }
        if (b.Adopted) Native.ShowWindowAsync(h, 8);
        if (minimized) Native.ShowWindowAsync(h, 0);
        else
        {
            LayoutBoxes(); Native.Pos(h, Handle, Rectangle.Empty, Native.NOMOVE | Native.NOSIZE);
            if (Native.GetForegroundWindow() == h) Native.SetForegroundWindow(grid || Active == null ? Handle : Active.Hwnd);
        }
        Prio(b);
        b.Slot.Invalidate();
    }
    void Rethumb(Box b)
    {
        if (b.Thumb != IntPtr.Zero) Native.DwmUnregisterThumbnail(b.Thumb);
        if (Native.DwmRegisterThumbnail(Handle, b.Hwnd, out b.Thumb) != 0) b.Thumb = IntPtr.Zero;
        UpdateThumb(b);
    }
    // ---------- Box detachees ----------
    const int Frame = 0x00C00000 | 0x00040000 | 0x00080000 | 0x00010000 | 0x00020000; // titre, bords, menu, boutons
    // Sort une box de L2 Hub : elle retrouve son cadre Windows sur l'ecran choisi, sa case et sa miniature restent dans L2 Hub.
    void Detach(Box b, Screen on, Point? cursor)
    {
        if (!b.Ready || b.Detached) return;
        Size c = b.Play; Native.RECT k; if (c.IsEmpty && Native.GetClientRect(b.Hwnd, out k)) c = new Size(k.R, k.B);
        b.Detached = true; b.Full = false; if (Active == b) { Active = null; if (!grid) ShowGrid(); }
        Native.RECT a = new Native.RECT(); a.R = c.Width; a.B = c.Height; Native.AdjustWindowRectEx(ref a, FrameOf(b), false, Native.GetWindowLong(b.Hwnd, -20));
        Rectangle wa = on.WorkingArea, hub = Bounds;
        if (!minimized && on.Equals(Screen.FromControl(this)))
        {   // meme ecran que L2 Hub : on prend la place libre a cote plutot que de le recouvrir
            Rectangle l = Rectangle.FromLTRB(wa.X, wa.Y, Math.Max(wa.X, Math.Min(wa.Right, hub.X)), wa.Bottom), d = Rectangle.FromLTRB(Math.Min(wa.Right, Math.Max(wa.X, hub.Right)), wa.Y, wa.Right, wa.Bottom), side = l.Width > d.Width ? l : d;
            if (side.Width >= S(480)) wa = side; else { c = new Size(Math.Min(c.Width, wa.Width * 2 / 3), Math.Min(c.Height, wa.Height * 2 / 3)); a.L = a.T = 0; a.R = c.Width; a.B = c.Height; Native.AdjustWindowRectEx(ref a, FrameOf(b), false, Native.GetWindowLong(b.Hwnd, -20)); }
        }
        // le jeu garde sa taille si elle tient, pour que ses fenetres internes ne bougent pas
        int w = c.Width <= wa.Width ? a.R - a.L : wa.Width, h = Math.Min(a.B - a.T, wa.Height), x = wa.X + (wa.Width - w) / 2, y = wa.Y + (wa.Height - h) / 2;
        if (cursor.HasValue) { x = Math.Max(Math.Min(wa.X, wa.Right - w), Math.Min(cursor.Value.X - w / 2, Math.Max(wa.X, wa.Right - w))); y = Math.Max(wa.Y, Math.Min(cursor.Value.Y - S(12), wa.Bottom - h)); }
        PutAt(b, new Rectangle(x, y, w, h), false); Native.SetForegroundWindow(b.Hwnd); Prio(b); RefreshTabs(); UpdateThumb(b); b.Slot.Invalidate();
    }
    static int FrameOf(Box b) { return (b.Style & 0x00C00000) == 0x00C00000 ? b.Style : 0x00CA0000; } // cadre d'origine, sinon titre + menu + reduire
    void PutAt(Box b, Rectangle r, bool full)
    {
        b.Full = full; b.Spot = r; int s = Native.GetWindowLong(b.Hwnd, -16) & ~Frame & ~0x01000000;
        Native.SetWindowLong(b.Hwnd, -16, full ? s : s | FrameOf(b)); Native.ShowWindowAsync(b.Hwnd, 8); Native.Pos(b.Hwnd, IntPtr.Zero, r, Native.FRAMECHANGED);
    }
    void FillScreen(Box b) { PutAt(b, Screen.FromHandle(b.Hwnd).Bounds, true); Native.SetForegroundWindow(b.Hwnd); }
    void Unfill(Box b) { Screen on = Screen.FromHandle(b.Hwnd); b.Detached = false; b.Play = new Size(on.WorkingArea.Width * 3 / 4, on.WorkingArea.Height * 3 / 4); Detach(b, on, null); }
    void Reattach(Box b)
    {
        if (!b.Detached) return;
        b.Detached = b.Full = false; if (!b.Ready) return;
        Native.RECT c; if (!Native.IsIconic(b.Hwnd) && Native.GetClientRect(b.Hwnd, out c)) b.Play = new Size(c.R, c.B);
        StripFrame(b.Hwnd); if (minimized) Native.ShowWindowAsync(b.Hwnd, 0); else { LayoutBoxes(); FixZ(false); Activate(); }
        Prio(b); RefreshTabs(); UpdateThumb(b); b.Slot.Invalidate();
    }
    void Dismiss(Box b) { ClearAlert(b); if (b.Proc == null) b.Detached = false; b.Slot.Invalidate(); }

    Box drag; Point dragFrom; bool dragging; Ghost ghost;
    void HookDrag(Control c, Func<Point, Box> at)
    {
        c.MouseDown += delegate(object o, MouseEventArgs e) { dragging = false; drag = null; if (e.Button != MouseButtons.Left) return; Box b = at(e.Location); if (b != null && b.Ready && !b.Detached) { drag = b; dragFrom = Cursor.Position; } };
        c.MouseMove += delegate(object o, MouseEventArgs e)
        {
            if (drag == null || (e.Button & MouseButtons.Left) == 0) return;
            Point q = Cursor.Position; if (!dragging && Math.Abs(q.X - dragFrom.X) + Math.Abs(q.Y - dragFrom.Y) < S(16)) return;
            dragging = true; if (ghost == null) ghost = new Ghost(); ghost.Follow(q, Cfg.Names[drag.Index], !Bounds.Contains(q));
        };
        c.MouseUp += delegate(object o, MouseEventArgs e)
        {
            Box b = drag; bool go = dragging; EndDrag(); if (!go || b == null) return;
            Point q = Cursor.Position; if (!Bounds.Contains(q)) Detach(b, Screen.FromPoint(q), q);
        };
        c.MouseCaptureChanged += delegate { if ((MouseButtons & MouseButtons.Left) != 0) EndDrag(); };
    }
    void EndDrag() { drag = null; dragging = false; if (ghost != null) { ghost.Close(); ghost = null; } }

    static void StripFrame(IntPtr h)
    {
        int s = Native.GetWindowLong(h, -16);
        if ((s & Frame) != 0) { Native.SetWindowLong(h, -16, s & ~Frame); Native.Pos(h, IntPtr.Zero, Rectangle.Empty, Native.NOMOVE | Native.NOSIZE | Native.NOZORDER | Native.FRAMECHANGED); }
    }
    void DropWindow(Box b)
    {
        if (b.Thumb != IntPtr.Zero) Native.DwmUnregisterThumbnail(b.Thumb);
        b.Thumb = b.Hwnd = b.Candidate = IntPtr.Zero; b.Hit = b.Back = null; b.Farming = b.NoFarm = false;
        if (Active == b)
        {
            Active = null; if (!grid) ShowGrid();
        }
        b.Slot.Invalidate();
    }
    void Release(Box b) { DropWindow(b); b.Proc = null; b.Step = 0; b.Acct = ""; b.KillAt = DateTime.MaxValue; b.Slot.Invalidate(); }

    // L2 replace ses fenetres internes des que sa taille change. Chaque box garde donc sa taille (Box.Play) quand L2 Hub est reduit
    // ou rapetisse : seules les miniatures changent d'echelle. Elle n'est ajustee qu'a l'ouverture de la box, a la place dont dispose
    // alors L2 Hub. Celui-ci n'est jamais agrandi de force : le joueur peut avoir autre chose a cote.
    bool Steady { get { return IsHandleCreated && !minimized && !moving && WindowState != FormWindowState.Minimized && area.ClientSize.Width >= S(300) && area.ClientSize.Height >= S(200); } }
    void Fit(Box b) { if (Steady) b.Play = area.ClientSize; }
    void LayoutBoxes()
    {
        if (!Steady && !moving || minimized || WindowState == FormWindowState.Minimized) return;
        Size room = area.ClientSize; Point at = area.PointToScreen(Point.Empty);
        foreach (Box b in boxes)
        {
            if (b != null && b.Detached) continue;
            if (b == null || !b.Ready || Native.IsIconic(b.Hwnd)) { if (b != null && b.Ready) Native.ShowWindowAsync(b.Hwnd, 4); continue; }
            if (b.Play.IsEmpty || !grid && b == Active && b.Play.Width <= room.Width && b.Play.Height <= room.Height) Fit(b); // nouvelle box, ou L2 Hub agrandi
            if (b.Play.IsEmpty) continue;
            Rectangle t = new Rectangle(at, b.Play);
            if (b.Play.Width > room.Width || b.Play.Height > room.Height)
            {
                if (!grid && b == Active) continue; // en cours de redimensionnement : CheckRoom decide a la fin
                t.Location = new Point(SystemInformation.VirtualScreen.Right + 100, SystemInformation.VirtualScreen.Top); // depasserait de L2 Hub : hors de l'ecran, la miniature reste en direct
            }
            StripFrame(b.Hwnd);
            Native.RECT r; Native.GetWindowRect(b.Hwnd, out r);
            uint same = r.R - r.L == t.Width && r.B - r.T == t.Height ? Native.NOSIZE : 0;
            if (same == 0 || r.L != t.X || r.T != t.Y) Native.Pos(b.Hwnd, IntPtr.Zero, t, Native.NOZORDER | same);
        }
    }
    // L2 Hub rapetisse alors qu'une box est ouverte : retour a la grille, sans toucher a la taille du jeu.
    void CheckRoom()
    {
        if (grid || !Steady || Active == null || !Active.Ready || Active.Play.IsEmpty) return;
        if (Active.Play.Width > area.ClientSize.Width || Active.Play.Height > area.ClientSize.Height) ShowGrid();
    }
    // Ordre voulu : box active, puis le logiciel, puis les autres box cachees derriere lui.
    void FixZ(bool raise)
    {
        uint f = Native.NOMOVE | Native.NOSIZE;
        if (!grid && Active != null && Active.Ready) RaiseActive(raise, f);
        for (IntPtr n = Native.GetWindow(Handle, 3); n != IntPtr.Zero; )
        {   // une box en arriere-plan passee devant : on la renvoie derriere
            IntPtr prev = Native.GetWindow(n, 3); Box b = ByHwnd(n);
            if (b != null && !b.Detached && (grid || b != Active)) Native.Pos(n, Handle, Rectangle.Empty, f);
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
        try { b.Proc.PriorityClass = grid || b == Active || b.Detached ? ProcessPriorityClass.Normal : ProcessPriorityClass.BelowNormal; } catch (Exception) { }
    }
    static bool Settled(Box b) { return (DateTime.Now - b.AttachedAt).TotalSeconds > 10; }
    // Onglets de la barre du haut : une miniature par box lancee, pour passer de l'une a l'autre sans la grille.
    void RefreshTabs()
    {
        if (boxes[N - 1] == null) return;
        List<Tab> l = new List<Tab>();
        if (!grid) foreach (Box b in boxes) if (b.Proc != null || b.Alert != null || queue.Contains(b))
        {
            Tab t = new Tab(); t.Box = b.Index; t.Name = (b.Detached ? "→ " : "") + Cfg.Names[b.Index]; t.Active = b == Active; t.State = b.Alert != null ? 3 : b.Ready ? 2 : 1; l.Add(t);
        }
        if (bar.SetTabs(l)) foreach (Box b in boxes) if (b.Ready) UpdateThumb(b);
    }
    void SetView(bool g)
    {
        grid = g; back.Enabled = !g; RefreshTabs();
        foreach (Box x in boxes) { x.Slot.Visible = g && InUse(x); x.Slot.Invalidate(); if (x.Ready) { Prio(x); UpdateThumb(x); } }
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
        if (b.Detached)
        {
            ClearAlert(b); if (Native.IsIconic(b.Hwnd)) Native.ShowWindowAsync(b.Hwnd, 9);
            Native.SetForegroundWindow(b.Hwnd); return;
        }
        if (WindowState == FormWindowState.Minimized) Native.ShowWindow(Handle, 9); // revient a sa taille d'avant, agrandi ou non
        Fit(b);
        ClearAlert(b); SetActive(b); Native.SetForegroundWindow(b.Hwnd);
    }
    Box ByHwnd(IntPtr h) { if (h != IntPtr.Zero) foreach (Box b in boxes) if (b.Hwnd == h) return b; return null; }

    void OnForeground(IntPtr hk, uint ev, IntPtr h, int obj, int child, uint th, uint time)
    {
        if (exiting) return;
        Box b = ByHwnd(h);
        if (b == null || b.Detached || minimized || farming || nudging) return;
        if (grid || b != Active) { if (Settled(b)) SwitchTo(b); else FixZ(false); }
        else FixZ(false);
    }
    protected override void OnActivated(EventArgs e) { base.OnActivated(e); if (minimized || exiting || farming || nudging || boxes[N - 1] == null) return;
        FixZ(true);
    }
    protected override void OnMove(EventArgs e) { base.OnMove(e); if (area != null && Size == sizeAtMove) LayoutBoxes(); }
    protected override void OnResizeBegin(EventArgs e) { base.OnResizeBegin(e); moving = true; sizeAtMove = Size; }
    protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); moving = false; CheckRoom(); LayoutBoxes(); }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        bool m = WindowState == FormWindowState.Minimized;
        if (boxes[N - 1] == null) return;
        if (!m) wasMax = WindowState == FormWindowState.Maximized;
        if (m == minimized) { if (!m && !grid && IsHandleCreated) BeginInvoke((MethodInvoker)CheckRoom); return; }
        minimized = m;
        // masquees et non reduites : une fenetre reduite recoit une taille minuscule, ce qui deplace l'interface du jeu
        foreach (Box b in boxes) if (b.Ready) { if (!b.Detached) Native.ShowWindowAsync(b.Hwnd, m ? 0 : 8); if (!m) Rethumb(b); }
        if (!m && !grid) BeginInvoke((MethodInvoker)delegate { if (!grid && Active != null) SwitchTo(Active); });
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x46 && !minimized && !exiting && !grid && Active != null && Active.Ready && !Native.IsIconic(Active.Hwnd))
        {   // WM_WINDOWPOSCHANGING : le logiciel ne passe jamais devant la box active
            Native.WINDOWPOS p = (Native.WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(Native.WINDOWPOS));
            if ((p.flags & Native.NOZORDER) == 0) { p.after = Active.Hwnd; Marshal.StructureToPtr(p, m.LParam, false); }
        }
        base.WndProc(ref m);
    }

    // ---------- Miniatures ----------
    void LayoutSlots()
    {
        if (boxes[N - 1] == null) return;
        int g = S(12), n = ShownCount, cols = Math.Min(Cfg.Cols, n);
        if (n > Cfg.Count && cols < n && ThumbSize(n, cols + 1, area.ClientSize).Width > ThumbSize(n, cols, area.ClientSize).Width) cols++; // box ponctuelle : on garde les miniatures les plus grandes
        int rows = Config.RowsFor(n, cols), w = Math.Max(S(60), (area.ClientSize.Width - g * (cols + 1)) / cols), h = Math.Max(S(60), (area.ClientSize.Height - g * (rows + 1)) / rows), pos = 0;
        area.SuspendLayout();
        foreach (Box b in boxes)
        {
            if (InUse(b))
            {
                int row = pos / cols, left = (cols - Math.Min(cols, n - row * cols)) * (w + g) / 2; // derniere ligne incomplete : centree
                b.Slot.SetBounds(g + left + pos % cols * (w + g), g + row * (h + g), w, h); pos++;
            }
            b.Slot.Visible = grid && InUse(b);
        }
        area.ResumeLayout();
        foreach (Box b in boxes) if (b.Ready) UpdateThumb(b);
    }
    void UpdateThumb(Box b)
    {
        Native.SIZE s = new Native.SIZE();
        if (b.Thumb == IntPtr.Zero || b.Detached || Native.DwmQueryThumbnailSourceSize(b.Thumb, out s) != 0) { Native.RECT c; Native.GetClientRect(b.Hwnd, out c); s.W = c.R; s.H = c.B; }
        if (s.W < 1 || s.H < 1) return;
        Rectangle a = Rectangle.Inflate(b.Slot.ThumbArea, -S(5), -S(5)); // place pour le filet
        double k = Math.Min((double)a.Width / s.W, (double)a.Height / s.H);
        int w = Math.Max(1, (int)(s.W * k)), h = Math.Max(1, (int)(s.H * k));
        b.Slot.View = new Rectangle(a.X + (a.Width - w) / 2, a.Y + (a.Height - h) / 2, w, h);
        if (b.Thumb == IntPtr.Zero) return;
        Point o = PointToClient(b.Slot.PointToScreen(b.Slot.View.Location)); int x = o.X, y = o.Y; bool show = grid && b.Alert == null;
        if (!grid)
            foreach (Tab tab in bar.Tabs) if (tab.Box == b.Index)
            {
                Rectangle v = tab.View; k = Math.Min((double)v.Width / s.W, (double)v.Height / s.H); w = Math.Max(1, (int)(s.W * k)); h = Math.Max(1, (int)(s.H * k));
                x = bar.Left + v.X + (v.Width - w) / 2; y = bar.Top + v.Y + (v.Height - h) / 2; show = b.Alert == null;
            }
        Native.THUMB t = new Native.THUMB(); t.flags = 1 | 4 | 8 | 16; t.clientOnly = b.Detached ? 1 : 0;
        t.dest.L = x; t.dest.T = y; t.dest.R = x + w; t.dest.B = y + h; t.opacity = 255; t.visible = show ? 1 : 0;
        Native.DwmUpdateThumbnailProperties(b.Thumb, ref t);
    }
    static ContextMenuStrip NewMenu() { ContextMenuStrip m = new ContextMenuStrip(); m.Renderer = new ToolStripProfessionalRenderer(new MenuColors()); m.Font = Ui.Body; m.ForeColor = Ui.Parchment; m.ShowImageMargin = false; return m; }
    void SlotMenu(Box b, Control on, Point at)
    {
        ContextMenuStrip m = NewMenu();
        if (!Busy(b)) m.Items.Add("Lancer…", null, delegate { PickAccount(b, on, at, delegate { Enqueue(b); }); });
        if (b.Ready && !b.Detached)
        {
            Screen here = Screen.FromControl(this); Screen[] all = Screen.AllScreens;
            for (int i = 0; i < all.Length; i++) if (!all[i].Equals(here)) { Screen to = all[i]; m.Items.Add("Détacher sur l'écran " + (i + 1) + " (" + to.Bounds.Width + " × " + to.Bounds.Height + ")", null, delegate { Detach(b, to, null); }); }
            m.Items.Add("Détacher dans une fenêtre", null, delegate { Detach(b, here, null); });
        }
        if (b.Ready && b.Detached)
        {
            m.Items.Add("Ramener dans L2 Hub", null, delegate { Reattach(b); });
            if (b.Full) m.Items.Add("Remettre dans une fenêtre", null, delegate { Unfill(b); }); else if (!Screen.FromHandle(b.Hwnd).Equals(Screen.FromControl(this))) m.Items.Add("Remplir l'écran", null, delegate { FillScreen(b); });
        }
        if (b.Proc != null) m.Items.Add("Fermer cette box", null, delegate { if (Confirm("Fermer " + Cfg.Names[b.Index] + " ?")) CloseBox(b); });
        m.Items.Add("Comptes…", null, delegate { Accounts(this); });
        m.Items.Add("Renommer…", null, delegate
        {
            using (GDialog f = new GDialog("Renommer", 380, 112))
            {
                TextBox t = f.Field(Cfg.Names[b.Index], 24, 14, 332, 34); t.MaxLength = 40; f.Buttons("OK", "Annuler"); f.ActiveControl = t; t.SelectAll();
                if (f.ShowDialog(this) == DialogResult.OK && t.Text.Trim().Length > 0) { Cfg.Names[b.Index] = t.Text.Trim(); Cfg.Save(); b.Slot.Invalidate(); }
            }
        });
        m.Show(on, at);
    }

    // ---------- Reglages ----------
    static int LeastCols(int n, int rows) { int c = 1; while (Config.RowsFor(n, c) > rows) c++; return c; }
    // Taille de l'image du jeu dans une case (le jeu a les proportions de la zone principale).
    static SizeF ThumbSize(int n, int cols, Size v)
    {
        int rows = Config.RowsFor(n, cols), g = S(12); float w = (v.Width - g * (cols + 1f)) / cols - S(26), h = (v.Height - g * (rows + 1f)) / rows - S(56);
        if (w < 1 || h < 1) return new SizeF(1, 1);
        float k = Math.Min(w / v.Width, h / v.Height); return new SizeF(v.Width * k, v.Height * k);
    }
    static int BestCols(int n, Size v)
    {
        int best = 1; for (int c = 2; c <= n; c++) if (ThumbSize(n, c, v).Width > ThumbSize(n, best, v).Width + 1) best = c; return best;
    }
    static void PaintPreview(Graphics g, Rectangle r, Size v, int n, int cols, int side, int bar)
    {
        g.Clear(Ui.Leather); if (v.Width < 1 || v.Height < 1) return;
        bool vert = side >= 2; float tw0 = v.Width + (vert ? bar : 0), th0 = v.Height + (vert ? 0 : bar), k = Math.Min((r.Width - 1f) / tw0, (r.Height - 1f) / th0);
        int W = (int)(v.Width * k), H = (int)(v.Height * k), B = Math.Max(4, (int)(bar * k)), X = (r.Width - (int)(tw0 * k)) / 2, Y = (r.Height - (int)(th0 * k)) / 2;
        Rectangle a = new Rectangle(X + (side == 2 ? B : 0), Y + (side == 0 ? B : 0), W, H), strip = side == 0 ? new Rectangle(X, Y, W, B) : side == 1 ? new Rectangle(X, Y + H, W, B) : new Rectangle(side == 2 ? X : X + W, Y, B, H);
        Ui.Leaf(g, strip, Ui.Gold, Color.FromArgb(150, 104, 44));
        using (SolidBrush b = new SolidBrush(Ui.Night)) g.FillRectangle(b, a);
        int rows = Config.RowsFor(n, cols); float gap = Math.Max(2, S(12) * k), w = (W - gap * (cols + 1)) / cols, h = (H - gap * (rows + 1)) / rows; SizeF t = ThumbSize(n, cols, v); float head = S(38) * k;
        for (int i = 0; i < n; i++)
        {
            int row = i / cols; float x = a.X + gap + (cols - Math.Min(cols, n - row * cols)) * (w + gap) / 2 + i % cols * (w + gap), y = a.Y + gap + row * (h + gap), tw = t.Width * k, th = t.Height * k;
            using (SolidBrush b = new SolidBrush(Ui.Leather2)) g.FillRectangle(b, x, y, w, h);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 108, 52))) g.FillRectangle(b, x + (w - tw) / 2, y + head + (h - head - th) / 2, tw, th);
            using (Pen p = new Pen(Ui.Gold)) g.DrawRectangle(p, x, y, w - 1, h - 1);
            if (h > S(15)) TextRenderer.DrawText(g, (i + 1).ToString(), Ui.Tiny, Rectangle.Round(new RectangleF(x, y + head, w, h - head)), Ui.Light, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        using (Pen p = new Pen(Ui.Bronze)) g.DrawRectangle(p, a);
    }
    void Settings()
    {
        bool first = !Cfg.Configured; int y = first ? 62 : 12;
        using (GDialog f = new GDialog(first ? "Bienvenue" : "Réglages", 720, y + (first ? 556 : 654)))
        {
            if (first) f.Text0("Indique où se trouve ton jeu et règle le logiciel à ta façon.\nCette fenêtre ne s'affichera plus : tout reste modifiable avec le bouton « Réglages ».", 24, 10, 672, 44, Ui.Muted);
            string[] labels = { "Fichier L2.exe (dossier system)", "Arguments (facultatif)", "Délai entre 2 lancements", "Nombre de box", "Nombre de lignes", "Box par ligne", "Position de la barre" };
            for (int i = 0; i < labels.Length; i++) f.Text0(labels[i], 24, y + 8 + i * 44 + (i == 6 ? 38 : 0), 200, 24, Ui.Gold);
            TextBox path = f.Field(Cfg.Path, 230, y, 356, 34);
            GButton br = f.Btn("Parcourir", false, 594, y, 102);
            br.Click += delegate
            {
                using (OpenFileDialog d = new OpenFileDialog()) { d.Filter = "Client Lineage 2 (*.exe)|*.exe"; if (d.ShowDialog(f) == DialogResult.OK) path.Text = d.FileName; }
            };
            TextBox args = f.Field(Cfg.Args, 230, y + 44, 466, 34);
            GButton less = f.Btn("–", false, 230, y + 88, 34); TextBox del = f.Field(Cfg.Delay.ToString(), 270, y + 88, 56, 34); GButton more = f.Btn("+", false, 332, y + 88, 34);
            del.TextAlign = HorizontalAlignment.Center; del.MaxLength = 3; f.Text0("secondes", 374, y + 96, 66, 24, Ui.Muted);
            Func<int> sec = delegate { int v; return int.TryParse(del.Text, out v) ? Math.Max(1, Math.Min(120, v)) : Cfg.Delay; };
            less.Click += delegate { del.Text = Math.Max(1, sec() - 1).ToString(); }; more.Click += delegate { del.Text = Math.Min(120, sec() + 1).ToString(); };
            // disposition : lignes et box par ligne s'ajustent l'une a l'autre pour que toutes les box tiennent
            int count = Cfg.Count, cols = Cfg.Cols; int side = Cfg.Bar; Size view = ViewFor(side); TextBox[] names = new TextBox[N]; Label[] val = new Label[3]; MethodInvoker show = null;
            Canvas pre = new Canvas(); f.Put(pre, 456, y + 92, 240, 160); pre.Paint += delegate(object o, PaintEventArgs e) { PaintPreview(e.Graphics, pre.ClientRectangle, view, count, cols, side, BarSize(side)); };
            Action<int, int> step = delegate(int what, int d)
            {
                int rows = Config.RowsFor(count, cols);
                if (what == 0) { count = Math.Max(1, Math.Min(N, count + d)); if (cols > count) cols = count; else if (d > 0 && rows == 1 && cols == count - 1) cols = count; }
                else if (what == 2) cols = Math.Max(1, Math.Min(count, cols + d));
                else for (int c = cols - d; c >= 1 && c <= count; c -= d) if (Config.RowsFor(count, c) != rows) { cols = d < 0 ? c : LeastCols(count, Config.RowsFor(count, c)); break; }
                show();
            };
            for (int i = 0; i < 3; i++)
            {
                int what = i, yy = y + 132 + i * 44; GButton a = f.Btn("–", false, 230, yy, 34), b = f.Btn("+", false, 332, yy, 34);
                val[i] = f.Text0("", 270, yy + 4, 56, 26, Ui.Light); val[i].Font = Ui.Big; val[i].TextAlign = ContentAlignment.MiddleCenter;
                a.Click += delegate { step(what, -1); }; b.Click += delegate { step(what, 1); };
            }
            GButton best = f.Btn("Idéal pour mon écran", false, 456, y + 258, 240); best.Click += delegate { cols = BestCols(count, view); show(); };
            GButton[] at = new GButton[4]; string[] where = { "Haut", "Bas", "Gauche", "Droite" };
            for (int i = 0; i < 4; i++) { int w = i; at[i] = f.Btn(where[i], i == side, 230 + i * 118, y + 302, 112); at[i].Click += delegate { side = w; view = ViewFor(side); show(); }; }
            f.Text0("Noms des box", 24, y + 346, 200, 24, Ui.Gold);
            for (int i = 0; i < N; i++) { names[i] = f.Field(Cfg.Names[i], 24 + i % 4 * 170, y + 372 + i / 4 * 40, 162, 34); names[i].MaxLength = 40; }
            show = delegate
            {
                val[0].Text = count.ToString(); val[1].Text = Config.RowsFor(count, cols).ToString(); val[2].Text = cols.ToString();
                for (int i = 0; i < N; i++) names[i].Parent.Visible = i < count; for (int i = 0; i < 4; i++) { at[i].Primary = i == side; at[i].Invalidate(); } pre.Invalidate();
            };
            show();
            f.Text0("Version " + BuildInfo.Version, first ? 24 : 206, y + (first ? 516 : 614), 160, 24, Ui.Muted);
            GCheck au = new GCheck("Chercher les mises à jour au démarrage"); au.Checked = Cfg.AutoUpdate; if (!first) f.Put(au, 24, y + 496, 320, 28);
            GCheck al = new GCheck("Me prévenir si une box se ferme ou se déconnecte"); al.Checked = Cfg.Alerts; if (!first) f.Put(al, 352, y + 496, 350, 28);
            GCheck so = new GCheck("Son des alertes"); so.Checked = Cfg.Sounds; if (!first) f.Put(so, 352, y + 528, 350, 28);
            GCheck ar = new GCheck("Relancer toute seule une box qui plante"); ar.Checked = Cfg.AutoRestart; if (!first) f.Put(ar, 24, y + 528, 320, 28);
            GCheck fa = new GCheck("Bouton d'auto-farm pour toutes les box"); fa.Checked = Cfg.Farm; if (!first) f.Put(fa, 24, y + 560, 320, 28);
            if (!first) { GButton ac = f.Btn("Comptes et connexion automatique…", false, 352, y + 558, 280); ac.Click += delegate { Accounts(f); }; }
            bool check = false;
            if (!first) { GButton chk = f.Btn("Vérifier maintenant", false, 24, y + 606, 170); chk.Click += delegate { check = true; f.DialogResult = DialogResult.OK; }; }
            f.Buttons(first ? "Commencer" : "Enregistrer", first ? "Plus tard" : "Annuler"); f.ActiveControl = path;
            if (first)
                f.FormClosing += delegate(object o, FormClosingEventArgs e)
                {
                    if (f.DialogResult != DialogResult.OK || File.Exists(path.Text.Trim().Trim('"'))) return;
                    e.Cancel = true; Ui.Ask(f, "Choisis d'abord le fichier L2.exe de ton jeu (dossier system) avec « Parcourir ».", false); path.Focus();
                };
            if (f.ShowDialog(this) != DialogResult.OK) return;
            Cfg.Configured = true; Cfg.Count = count; Cfg.Cols = cols; Cfg.Bar = side; foreach (Box b in boxes) b.Extra = b.Index >= count && (Busy(b) || b.Alert != null); // une box ouverte en trop reste, le temps de la partie
            Cfg.Path = path.Text.Trim().Trim('"'); Cfg.Args = args.Text.Trim(); Cfg.Delay = sec(); Cfg.AutoUpdate = au.Checked; Cfg.Alerts = al.Checked; Cfg.Sounds = so.Checked; Cfg.AutoRestart = ar.Checked; Cfg.Farm = fa.Checked;
            if (!Cfg.Alerts) foreach (Box b in boxes) ClearAlert(b);
            for (int i = 0; i < N; i++) if (names[i].Text.Trim().Length > 0) Cfg.Names[i] = names[i].Text.Trim();
            Cfg.Save();
            SuspendLayout(); PlaceBar(); ResumeLayout(true); if (!grid && Active != null) Fit(Active); LayoutSlots(); LayoutBoxes(); foreach (Box b in boxes) b.Slot.Invalidate();
            if (check) CheckUpdate(true);
        }
    }

    // ---------- Fermeture ----------
    // L2 plante quand on lui demande de se fermer (messages "a cesse de fonctionner") :
    // on arrete donc directement le processus. La demande classique ne sert que si Windows refuse.
    void CloseBox(Box b) { if (b.Proc != null) { b.Asked = true; Stop(b); } }
    void Stop(Box b)
    {
        b.KillAt = DateTime.Now.AddSeconds(5);
        try { b.Proc.Kill(); }
        catch (Exception)
        {
            if (HasExited(b)) return;
            if (b.Ready) Native.PostMessage(b.Hwnd, 0x10, IntPtr.Zero, IntPtr.Zero);
        }
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e); SavePlace();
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
        exiting = true; timer.Stop();
        if (hook != IntPtr.Zero) Native.UnhookWinEvent(hook);
        Cfg.Save();
        if (updating)
        {
            try { ProcessStartInfo si = new ProcessStartInfo(setup, "/S /RELAUNCH=1"); si.UseShellExecute = false; Process.Start(si); }
            catch (Exception ex) { Ui.Ask(null, "Impossible de lancer la mise à jour :\n" + ex.Message, false); }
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
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Ui.Init(); Vault.Load();
            if (!first) { Ui.Ask(null, "L2 Hub est déjà ouvert.", false); return; }
            Application.Run(new MainForm());
        }
    }
}
