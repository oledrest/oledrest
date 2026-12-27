// Watches the installed, running app over whatever is open on the main screen, at its real speed. No picture is kept and nothing is shown. Stops when a game opens.
// RealCheck.exe watch <seconds> [ownlight | owndark, x, y, width, height ...] [fullok at the very end: go on when something fills the screen]
// ownlight: a light page that must stay clean. owndark: still things on something dark that must be dimmed. Boards.cs uses the window, the page and the list of patches from here.
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Drawing2D; using System.Linq; using System.Runtime.InteropServices; using System.Text; using System.Windows.Forms; using OLEDRest;

static class RealCheck
{
    delegate bool Cb(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumWindows(Cb c, IntPtr l); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Native.RECT r); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint f);

    public sealed class Board : Form
    {
        public Bitmap Pic; public Board() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true; DoubleBuffered = true; AutoScaleMode = AutoScaleMode.None; Text = "OLEDRest test"; }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80; return p; } }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.CompositingMode = CompositingMode.SourceCopy; e.Graphics.DrawImageUnscaled(Pic, 0, 0); }
        protected override void OnDoubleClick(EventArgs e) { Close(); }
    }

    public static List<Rectangle> Patches()
    {
        var p = new List<Rectangle>(); EnumWindows(delegate(IntPtr h, IntPtr l) { if (!IsWindowVisible(h)) return true; var t = new StringBuilder(64); GetWindowText(h, t, 64); if (t.ToString() == "OLEDRest layer") { Native.RECT q; GetWindowRect(h, out q); p.Add(Rectangle.FromLTRB(q.L, q.T, q.R, q.B)); } return true; }, IntPtr.Zero); return p;
    }
    static readonly string[] Some = "the screen shows a list of names and short lines that stay in one place while someone reads or waits for an answer from a friend about dinner tomorrow at eight".Split(' ');
    public static Bitmap Page(int w, int h, Color back, Color ink, int seed)
    {
        var b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); var r = new Random(seed); using (var g = Graphics.FromImage(b)) using (var f = new Font("Segoe UI", 27, GraphicsUnit.Pixel)) using (var i = new SolidBrush(ink))
        { g.Clear(back); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; for (int y = 14; y < h - 44; y += r.Next(5) == 0 ? 78 : 42) { string s = ""; int n = r.Next(4, 10); for (int k = 0; k < n; k++) s += Some[r.Next(Some.Length)] + " "; g.DrawString(s, f, i, 18, y); } }
        return b;
    }
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
    /// A message from Windows that opens during a test lies on top of the test windows. This lifts them over it again. The message stays open.
    public static void Raise()
    {
        bool under = false; var mine = new List<IntPtr>(); EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            if (!IsWindowVisible(h)) return true; var t = new StringBuilder(64); GetWindowText(h, t, 64); if (t.ToString().StartsWith("PKTest") || t.ToString() == "OLEDRest test") { if (under) mine.Add(h); return true; }
            uint p; GetWindowThreadProcessId(h, out p); try { if (System.Diagnostics.Process.GetProcessById((int)p).ProcessName == "csrss") under = true; } catch (ArgumentException) { } return true;
        }, IntPtr.Zero); foreach (var h in mine) SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x13);
    }
    static int bad; static void Check(string w, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + w); if (!ok) bad++; }

    static int Main(string[] args)
    {
        double end = double.Parse(args[1]), now = 0; var scr = Screen.PrimaryScreen; var none = new HashSet<string>(); if (Scene.Scan(new[] { scr.Bounds }, none, AntiCheat.Is).AntiCheatApp.Length > 0) { Console.WriteLine("NOT RUN: a game with anti-cheat is open"); return 4; }
        if (System.Diagnostics.Process.GetProcessesByName("OLEDRest").Length == 0) { Console.WriteLine("NOT RUN: OLEDRest is not open"); return 5; }
        SetThreadExecutionState(0x80000003); var clock = System.Diagnostics.Stopwatch.StartNew(); var rd = new ScreenReader(scr.DeviceName, scr.Bounds); int W = rd.W, H = rd.H, N = W * H, full = 0, reads = 0, fails = 0, top = 0; var old = new byte[N * 4]; var calm = new double[N]; bool have = false, wasFull = false; var det = new Detector(W, H); var zones = new List<Zone>(); bool filled = false; double lastRead = 0, nextRead = 0, nextList = 0, nextScan = 5; string stopped = "";
        var own = new Dictionary<Rectangle, double[]>(); var note = new Dictionary<Rectangle, string>();       // first seen, last seen, looks, looks with moving content, light part, still part
        Func<int, int> lum = delegate(int i) { return Math.Max(rd.Rgb[i * 4], Math.Max(rd.Rgb[i * 4 + 1], rd.Rgb[i * 4 + 2])); };
        // The outside of the app only shows the rectangle around a patch. Its real shape comes from the same rules, fed with the same pictures here.
        Func<Rectangle, Zone> shape = delegate(Rectangle p) { Zone best = null; double most = 0.6; foreach (var z in zones) { var r = new Rectangle(scr.Bounds.Left + z.Cells.X * scr.Bounds.Width / W, scr.Bounds.Top + z.Cells.Y * scr.Bounds.Height / H, z.Cells.Width * scr.Bounds.Width / W, z.Cells.Height * scr.Bounds.Height / H); var i = Rectangle.Intersect(r, p); double a = i.Width * (double)i.Height, s = a / (r.Width * (double)r.Height + p.Width * (double)p.Height - a); if (s > most) { most = s; best = z; } } return best; };
        Func<Zone, int, bool> dims = delegate(Zone z, int i) { int x = i % W, y = i / W; return z.Cells.Contains(x, y) && z.Mask[(y - z.Cells.Y) * z.Cells.Width + x - z.Cells.X] > 0.5f; };
        while (now < end)
        {
            now = clock.Elapsed.TotalSeconds; if (now >= nextScan) { nextScan = now + 4; var sc = Scene.Scan(new[] { scr.Bounds }, none, AntiCheat.Is); if (sc.AntiCheatApp.Length > 0) { stopped = "a game with anti-cheat was opened"; break; } filled = sc.AnyFull; if (filled) wasFull = true; Raise(); full = sc.AnyFull && !args.Contains("fullok") ? full + 1 : 0; if (full >= 2) { stopped = "a full-screen app was opened"; break; } }
            if (now >= nextRead)
            {
                nextRead = now + 4; if (rd.Read() == Grab.Ok) { reads++; double dt = now - lastRead; lastRead = now; for (int i = 0; i < N; i++) { int k = i * 4; if (have && Math.Abs(rd.Rgb[k] - old[k]) <= 14 && Math.Abs(rd.Rgb[k + 1] - old[k + 1]) <= 14 && Math.Abs(rd.Rgb[k + 2] - old[k + 2]) <= 14) calm[i] += dt; else { calm[i] = 0; old[k] = rd.Rgb[k]; old[k + 1] = rd.Rgb[k + 1]; old[k + 2] = rd.Rgb[k + 2]; } } have = true; det.Add(rd.Rgb, dt); var gone = new List<Zone>(); var more = Engine.Choose(det, zones, filled, z => true, gone); zones.RemoveAll(gone.Contains); zones.AddRange(more); } else fails++;
            }
            if (now >= nextList && have)
            {
                nextList = now + 1; var ps = Patches(); top = Math.Max(top, ps.Count); foreach (var p in ps)
                {
                    double[] o; if (!own.TryGetValue(p, out o)) { own[p] = o = new double[] { now, now, 0, 0, 0, 0, 0 }; note[p] = Scene.ExeOf(Scene.Scan(new[] { scr.Bounds }, none, AntiCheat.Is).FrontPath); }
                    int x0 = Math.Max(0, p.Left * W / scr.Bounds.Width + 3), x1 = Math.Min(W, p.Right * W / scr.Bounds.Width - 3), y0 = Math.Max(0, p.Top * H / scr.Bounds.Height + 3), y1 = Math.Min(H, p.Bottom * H / scr.Bounds.Height - 3), all = 0, br = 0, li = 0, mv = 0, st = 0;
                    var sh = shape(p); if (sh != null) { o[6]++; x0 = sh.Cells.Left; x1 = sh.Cells.Right; y0 = sh.Cells.Top; y1 = sh.Cells.Bottom; }
                    for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) { int i = y * W + x, v = lum(i); if (sh != null && !dims(sh, i)) continue; all++; if (v >= 100) li++; if (v < 70) continue; br++; if (calm[i] < 6 && now > 12) mv++; if (calm[i] >= Math.Min(now - 10, 170)) st++; }
                    o[1] = now; o[2]++; if (br > 0 && mv > 0.5 * br) o[3]++; o[4] = Math.Max(o[4], 100.0 * li / Math.Max(1, all)); o[5] = Math.Max(o[5], 100.0 * st / Math.Max(1, br));
                }
            }
            System.Threading.Thread.Sleep(100);
        }
        // What was still, bright and on something dark for more than 5 minutes: how much of it lies under a patch? Counted per area and for the whole screen.
        var last = Patches().Select(p => new { P = Rectangle.Inflate(p, -20, -20), Z = shape(p) }).ToList(); Func<int, bool> page = delegate(int i) { int x = i % W, y = i / W, c = 0, a = 0; for (int q = Math.Max(0, y - 8); q <= Math.Min(H - 1, y + 8); q++) for (int p = Math.Max(0, x - 8); p <= Math.Min(W - 1, x + 8); p++) { a++; if (lum(q * W + p) >= 100) c++; } return c > 0.4 * a; };
        Action<string, Rectangle, int> count = delegate(string what, Rectangle r, int kind)
        {
            int still = 0, hit = 0, light = 0, stain = 0; for (int i = 0; i < N; i++)
            {
                var c = new Point(scr.Bounds.Left + (int)((i % W + 0.5) * scr.Bounds.Width / W), scr.Bounds.Top + (int)((i / W + 0.5) * scr.Bounds.Height / H)); if (!r.Contains(c) || lum(i) < 70) continue; bool under = last.Any(p => p.Z != null ? dims(p.Z, i) : p.P.Contains(c));
                if (page(i)) { light++; if (under) stain++; } else if (calm[i] >= 315) { still++; if (under) hit++; }
            }
            string s = what + ": still and bright on dark " + still + " spots, " + (100 * hit / Math.Max(1, still)) + "% dimmed | light page " + light + " spots, " + (100.0 * stain / Math.Max(1, light)).ToString("0.0") + "% dimmed"; if (kind == 1) Check(s, stain < 0.01 * light); else if (kind == 2) Check(s, still > 0 && hit > 0.6 * still); else Console.WriteLine("      " + s);
        };
        Console.WriteLine("      watched " + now.ToString("0") + " s, " + reads + " looks, " + fails + " failed, at most " + top + " patches at a time" + (wasFull ? ", something filled the screen" : "") + (stopped.Length > 0 ? ", STOPPED: " + stopped : "")); if (stopped.Length > 0) Console.WriteLine("NOT COMPLETE");
        count("whole screen", scr.Bounds, 0); for (int i = 2; i + 4 < args.Length; i += 5) count(args[i], new Rectangle(int.Parse(args[i + 1]), int.Parse(args[i + 2]), int.Parse(args[i + 3]), int.Parse(args[i + 4])), args[i] == "ownlight" ? 1 : 2); SetThreadExecutionState(0x80000000); rd.Dispose(); int wrong = 0;
        foreach (var o in own.OrderBy(q => q.Value[0])) { bool ok = o.Value[4] <= 60 && o.Value[3] < 14; if (!ok) wrong++; Console.WriteLine("      " + (ok ? "fine " : "LOOK ") + o.Key + " with " + note[o.Key] + " in front, " + o.Value[0].ToString("0") + "-" + o.Value[1].ToString("0") + " s: light part " + o.Value[4].ToString("0") + "%, still part " + o.Value[5].ToString("0") + "%, " + o.Value[3] + " of " + o.Value[2] + " looks with moving content, real shape known in " + o.Value[6]); }
        Check("patches are on still things and not on light pages (" + (own.Count - wrong) + " of " + own.Count + ")", wrong == 0); Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
    }
}
