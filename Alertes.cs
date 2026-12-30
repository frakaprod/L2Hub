// Alertes de box et notifications.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Lit la table des connexions de Windows (comme le Moniteur de ressources) : quels processus ont une connexion ouverte.
static class Net
{
    [DllImport("iphlpapi.dll")] static extern int GetExtendedTcpTable(IntPtr t, ref int size, bool order, int family, int cls, int res);
    public static HashSet<int> Connected()
    {
        int n = 0; GetExtendedTcpTable(IntPtr.Zero, ref n, false, 2, 5, 0); n += 4096;
        IntPtr p = Marshal.AllocHGlobal(n);
        try
        {
            if (GetExtendedTcpTable(p, ref n, false, 2, 5, 0) != 0) return null;
            HashSet<int> s = new HashSet<int>(); int c = Marshal.ReadInt32(p);
            for (int i = 0; i < c; i++)
            {   // etat, adresse et port locaux, adresse et port distants, processus
                int o = 4 + i * 24;
                if (Marshal.ReadInt32(p, o) == 5 && (Marshal.ReadInt32(p, o + 12) & 0xFF) != 127) s.Add(Marshal.ReadInt32(p, o + 20));
            }
            return s;
        }
        catch (Exception) { return null; }
        finally { Marshal.FreeHGlobal(p); }
    }
}

static class Sound
{
    static readonly Dictionary<string, SoundPlayer> cache = new Dictionary<string, SoundPlayer>();
    public static void Play(string res)
    {
        try
        {
            SoundPlayer p;
            if (!cache.TryGetValue(res, out p)) { p = new SoundPlayer(new MemoryStream(Ui.Res(res))); p.Load(); cache[res] = p; }
            p.Play();
        }
        catch (Exception) { }
    }
}

// Notification par-dessus le jeu, sans prendre le clavier.
class Toast : Form
{
    static readonly List<Toast> open = new List<Toast>();
    readonly string head, text; readonly bool alert; readonly Timer life = new Timer(); readonly MethodInvoker click;
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { CreateParams c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x80 | 0x8; return c; } }
    Toast(string h, string t, bool a, string button, MethodInvoker act, MethodInvoker body)
    {
        head = h; text = t; alert = a; click = body; AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true; BackColor = a ? Ui.AlertBg : Ui.Leather; Size = new Size(Ui.S(370), Ui.S(116)); Cursor = Cursors.Hand;
        int x = Width - Ui.S(16);
        GButton no = new GButton("OK", button == null); no.Click += delegate { Close(); }; x -= no.Width; no.Location = new Point(x, Height - no.Height - Ui.S(12)); Controls.Add(no);
        if (button != null) { GButton b = new GButton(button, true); b.Click += delegate { Close(); act(); }; b.Location = new Point(x - Ui.S(8) - b.Width, no.Top); Controls.Add(b); }
        MouseClick += delegate { Close(); if (click != null) click(); };
        life.Interval = a ? 60000 : 45000; life.Tick += delegate { Close(); }; life.Start();
    }
    public static void Show(Screen s, string head, string text, bool alert, string button, MethodInvoker act, MethodInvoker body)
    {
        while (open.Count >= 5) open[0].Close();
        Toast t = new Toast(head, text, alert, button, act, body); open.Add(t); Stack(s); t.Show();
        t.FormClosed += delegate { t.life.Stop(); open.Remove(t); Stack(s); };
    }
    public static void CloseFor(string head) { foreach (Toast t in open.ToArray()) if (t.head == head) t.Close(); }
    public static Size Inset; // place laissee a la barre de L2 Hub, en haut et a droite
    static void Stack(Screen s)
    {
        int y = s.WorkingArea.Top + Inset.Height;
        foreach (Toast t in open) { t.Location = new Point(s.WorkingArea.Right - t.Width - Inset.Width, y); y += t.Height + Ui.S(8); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1); Color c = alert ? Ui.Alarm : Ui.Gold;
        Ui.Grain(g, ClientRectangle); g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(Ui.Emblem, new Rectangle(Ui.S(14), Ui.S(16), Ui.S(44), Ui.S(44)));
        using (Font f = Ui.Title(16)) Ui.GoldText(g, head, f, Ui.S(66), Ui.S(13));
        TextRenderer.DrawText(g, text, Ui.Body, new Rectangle(Ui.S(68), Ui.S(38), Width - Ui.S(82), Ui.S(24)), Ui.Parchment, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        using (Pen p = new Pen(c, Math.Max(1, Ui.S(1)))) g.DrawRectangle(p, r); Ui.Corners(g, r, alert ? Ui.Ember : Ui.Light);
    }
}

// Etiquette qui suit la souris quand on fait glisser une box hors de L2 Hub.
class Ghost : Form
{
    string name = ""; bool ok;
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { CreateParams c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x80 | 0x8; return c; } }
    public Ghost() { AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; DoubleBuffered = true; BackColor = Ui.Leather; Size = new Size(Ui.S(300), Ui.S(60)); }
    public void Follow(Point p, string n, bool outside)
    {
        Location = new Point(p.X + Ui.S(16), p.Y + Ui.S(16)); if (n != name || outside != ok) { name = n; ok = outside; Invalidate(); }
        if (!Visible) Show();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; Ui.Grain(g, ClientRectangle); g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(Ui.Emblem, new Rectangle(Ui.S(10), Ui.S(11), Ui.S(38), Ui.S(38)));
        using (Font f = Ui.Title(15)) Ui.GoldText(g, name, f, Ui.S(56), Ui.S(9));
        TextRenderer.DrawText(g, ok ? "Relâche pour la détacher ici" : "Glisse-la hors de L2 Hub", Ui.Body, new Point(Ui.S(57), Ui.S(33)), ok ? Ui.Light : Ui.Muted);
        using (Pen p = new Pen(ok ? Ui.Light : Ui.Bronze, Math.Max(1, Ui.S(ok ? 2 : 1)))) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}
