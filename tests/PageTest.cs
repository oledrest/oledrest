// Light pages that are read and scrolled for a long time, as the app sees them. No dark patch may land on them,
// while the still text of a dark app beside the page is still covered. Works like the engine: look, drop, find.
using System; using System.Collections.Generic; using System.Drawing; using System.Linq; using OLEDRest;
static class PageTest
{
    const int W = 480, H = 270; static int bad; static Random rnd; static readonly byte[] pic = new byte[W * H * 4];
    static void Check(string w, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + w); if (!ok) bad++; }
    static void Fill(int x0, int y0, int w, int h, int r, int g, int b) { for (int y = Math.Max(0, y0); y < Math.Min(H, y0 + h); y++) for (int x = Math.Max(0, x0); x < Math.Min(W, x0 + w); x++) { int p = (y * W + x) * 4; pic[p] = (byte)b; pic[p + 1] = (byte)g; pic[p + 2] = (byte)r; } }
    static void Grey(int x, int y, int w, int h, int v) { Fill(x, y, w, h, v, v, v); }

    // One long page: headings, short and long lines, small coloured boxes, blank parts, cards, now and then a picture.
    class Doc { public int Len = 1600; public List<int[]> Items = new List<int[]>(); }
    static Doc Write(Random q, int w, int bg)
    {
        var d = new Doc(); int y = 6;
        while (y < d.Len) { int k = q.Next(10); if (k == 0) { d.Items.Add(new[] { 0, 8, y, q.Next(20, 110), 4, (int)(bg * 0.35) }); y += 12; } else if (k == 1) { d.Items.Add(new[] { 1, 8, y, 5, 5, 0 }); y += 9; } else if (k == 2) y += q.Next(8, 50); else if (k == 3 && q.Next(3) == 0) { d.Items.Add(new[] { 2, 20, y, q.Next(40, Math.Max(41, w - 40)), 40, q.Next(1000) }); y += 46; } else { int n = q.Next(1, 7); for (int l = 0; l < n; l++) { d.Items.Add(new[] { 0, 8, y, l == n - 1 ? q.Next(10, w - 16) : w - 16 - q.Next(12), 2, (int)(bg * 0.7) }); y += 4; } y += 5; } }
        return d;
    }
    static void Draw(Doc d, int x0, int y0, int w, int h, int top, int bg)
    {
        Fill(x0, y0, w, h, bg, bg, Math.Max(0, bg - 6)); foreach (var i in d.Items)
        {
            int y = y0 + i[2] - top; if (y < y0 || y + i[4] > y0 + h) continue; var q = new Random(i[1] * 7 + i[2] * 31 + i[5]);
            if (i[0] == 1) Fill(x0 + i[1], y, 5, 5, 30, 110, 95);
            else if (i[0] == 2) for (int a = 0; a < i[3]; a += 5) for (int b = 0; b < i[4]; b += 5) Fill(x0 + i[1] + a, y + b, 5, 5, q.Next(256), q.Next(256), q.Next(256));
            else for (int a = 0; a < i[3]; a++) if (q.Next(6) != 0) for (int b = 0; b < i[4]; b++) { int v = Math.Max(0, Math.Min(255, i[5] + q.Next(-35, 45))); Grey(x0 + i[1] + a, y + b, 1, 1, v); }
        }
    }
    static void Words(int x0, int y0, int w, int h, int bg, int v) { Grey(x0, y0, w, h, bg); var q = new Random(5); for (int y = y0 + 3; y < y0 + h - 4; y += 6) { int n = q.Next(w / 3, w - 8); for (int x = 0; x < n; x++) if (q.Next(5) != 0) for (int b = 0; b < 2; b++) Grey(x0 + 4 + x, y + b, 1, 1, v + q.Next(-30, 40)); } }

    static double worst, last; static List<Zone> zones;      // share of the light area under a patch: the most at any moment, and at the end
    static void Live(Detector d, double secs, double step, Action<double> draw, Rectangle light)
    {
        worst = 0; for (double t = 0; t < secs; t += step)
        {
            draw(t); for (int i = 0; i < pic.Length; i += 3) pic[i] = (byte)Math.Max(0, Math.Min(255, pic[i] + rnd.Next(-3, 4)));
            d.Add(pic, step); var gone = new List<Zone>(); var more = Engine.Choose(d, zones, false, n => true, gone); zones.RemoveAll(gone.Contains); zones.AddRange(more); last = real ? Stained(light) : Part(light, 0.15f); if (last > 0.3 && last > worst) foreach (var z in zones.Where(o => o.Cells.IntersectsWith(light)).Take(3)) Console.WriteLine("      at " + t + " s: " + (z.Text ? "text " : "logo ") + z.Cells + ", " + z.Bright.Length + " spots, level " + (int)z.Score / z.Bright.Length); worst = Math.Max(worst, last);
        }
    }
    static float[] over = new float[W * H]; static void Lay() { Array.Clear(over, 0, over.Length); foreach (var z in zones) for (int k = 0; k < z.Mask.Length; k++) { int i = (z.Cells.Y + k / z.Cells.Width) * W + z.Cells.X + k % z.Cells.Width; over[i] = Math.Max(over[i], z.Mask[k]); } }
    static double Part(Rectangle r, float from) { Lay(); int n = 0; for (int y = r.Top; y < r.Bottom; y++) for (int x = r.Left; x < r.Right; x++) if (over[y * W + x] > from) n++; return 100.0 * n / (r.Width * r.Height); }
    // Share of a real page that is light itself and lies under a patch. Dark blocks on the page, such as program code, may be covered.
    static double Stained(Rectangle r)
    {
        Lay(); int n = 0; for (int y = r.Top; y < r.Bottom; y++) for (int x = r.Left; x < r.Right; x++)
            { if (over[y * W + x] <= 0.15f) continue; int c = 0, a = 0; for (int j = Math.Max(0, y - 5); j <= Math.Min(H - 1, y + 5); j++) for (int i = Math.Max(0, x - 5); i <= Math.Min(W - 1, x + 5); i++) { a++; if (Math.Max(pic[(j * W + i) * 4], Math.Max(pic[(j * W + i) * 4 + 1], pic[(j * W + i) * 4 + 2])) >= 100) c++; } if (c >= 0.6 * a) n++; }
        return 100.0 * n / (r.Width * r.Height);
    }
    static bool real; static double Letters(Rectangle r) { Lay(); int n = 0, c = 0; for (int y = r.Top; y < r.Bottom; y++) for (int x = r.Left; x < r.Right; x++) if (pic[(y * W + x) * 4 + 1] >= 80) { n++; if (over[y * W + x] > 0.5f) c++; } return 100.0 * c / Math.Max(1, n); }

    // A real page, drawn by a browser at 4K and saved as one long picture. It is scrolled like a person does; browser bars on top.
    static int Real(string file, bool dark)
    {
        real = !dark; int rows; byte[] small; using (var b = new Bitmap(file))
        {
            rows = b.Height / 4 - 1; small = new byte[W * rows * 4]; var l = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb); var row = new byte[8][]; for (int i = 0; i < 8; i++) row[i] = new byte[l.Stride];
            for (int y = 0; y < rows; y++) { for (int i = 0; i < 8; i++) System.Runtime.InteropServices.Marshal.Copy(l.Scan0 + l.Stride * Math.Min(b.Height - 1, y * 4 + i), row[i], 0, l.Stride); for (int x = 0; x < W; x++) for (int c = 0; c < 3; c++) { int t = 0; for (int i = 0; i < 8; i++) for (int j = 0; j < 8; j++) t += row[i][(x * 8 + j) * 4 + c]; small[(y * W + x) * 4 + c] = (byte)(t / 64); } }
            b.UnlockBits(l);
        }
        string name = System.IO.Path.GetFileNameWithoutExtension(file); double most = 0, end = 0; for (int s = 0; s < 4; s++)
        {
            rnd = new Random(s); zones = new List<Zone>(); var q = new Random(50 + s); int top = 0; double next = 40, pause = dark ? 1e9 : s < 2 ? 60 : 400;
            Live(new Detector(), dark ? 400 : 1800, 4, delegate(double t) { if (t > next) { next = t + q.Next(4, (int)pause); top = Math.Max(0, Math.Min(rows - 480, top + q.Next(-90, 200))); } Grey(0, 0, W, 34, 42); if (dark) { if (t == 0) top = q.Next(rows - 480); } for (int y = 34; y < H; y++) Buffer.BlockCopy(small, (top + (y - 34) * 2) * W * 4, pic, y * W * 4, W * 4); }, new Rectangle(0, 35, W, H - 35)); most = Math.Max(most, worst); end += Letters(new Rectangle(0, 34, W, H - 34)) / 4;
        }
        if (dark) Check("real page, " + name + ", left alone for 6 minutes: " + end.ToString("0") + "% of its bright spots covered", end > 60); else Check("real page, " + name + ", read and scrolled for 4 x 30 minutes: at most " + most.ToString("0.00") + "% of it under a patch", most < 0.5);
        return bad;
    }

    // The real screen, four times as fast as in real life: one look a second counts as four seconds. Nothing is shown or saved.
    static int Screen4(double secs)
    {
        var s = System.Windows.Forms.Screen.PrimaryScreen; if (Scene.Scan(new[] { s.Bounds }, new HashSet<string>(), AntiCheat.Is).AntiCheatApp.Length > 0) { Console.WriteLine("an anti-cheat game is open, the screen is not read"); return 0; }
        var r = new ScreenReader(s.DeviceName, s.Bounds); real = true; rnd = new Random(1); zones = new List<Zone>(); var d = new Detector(); int ok = 0, no = 0; double old = 0, cov = 0; long light = 0;
        var fa = typeof(Detector).GetField("age", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); var fs = typeof(Detector).GetField("same", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        Live(d, secs * 4, 4, delegate(double t)
        {
            System.Threading.Thread.Sleep(1000); if (r.Read() == Grab.Ok) { ok++; Buffer.BlockCopy(r.Rgb, 0, pic, 0, pic.Length); } else no++;
            for (int i = 0; i < W * H; i++) if (pic[i * 4 + 1] >= 100) light++;
            if (t > secs * 4 - 40) { Lay(); var age = (float[])fa.GetValue(d); var same = (bool[])fs.GetValue(d); for (int y = 6; y < H - 6; y++) for (int x = 6; x < W - 6; x++) { int i = y * W + x; if (!same[i] || age[i] < 310 || pic[i * 4 + 1] < 70) continue; int c = 0; for (int b = -5; b <= 5; b++) for (int a = -5; a <= 5; a++) if (pic[(i + b * W + a) * 4 + 1] >= 100) c++; if (c > 60) continue; old++; if (over[i] > 0.5f) cov++; } }
        }, new Rectangle(0, 0, W, H));
        Console.WriteLine("looks " + ok + ", failed " + no + ", light part of the screen " + 100 * light / Math.Max(1, (long)(ok + no) * W * H) + "%, patches at the end " + zones.Count + "\n      light areas under a patch: at most " + worst.ToString("0.00") + "%, at the end " + last.ToString("0.00") + "% | still text and icons on dark, over 5 minutes old: " + (old / 10).ToString("0") + " spots, " + (100 * cov / Math.Max(1, old)).ToString("0") + "% covered");
        r.Dispose(); return 0;
    }

    static int Main(string[] args)      // a number: only that light page. "dark": only the rest. Nothing: everything
    {
        var me = System.Diagnostics.Process.GetCurrentProcess(); me.PriorityClass = System.Diagnostics.ProcessPriorityClass.Idle; var core = args.FirstOrDefault(a => a.StartsWith("core")); if (core != null) me.ProcessorAffinity = new IntPtr(1L << int.Parse(core.Substring(4)) % Environment.ProcessorCount);      // never in the way of a game
        if (args.Length > 1 && args[0] == "live") return Screen4(double.Parse(args[1]));
        if (args.Length > 1 && args[0].EndsWith(".png")) return Real(args[0], args[1] == "dark");
        // 1. White, cream and grey pages of a browser, scrolled every now and then, with a fixed row of buttons on top and a fixed list at the left.
        foreach (int bg in new[] { 253, 235, 200, 165, 140 }.Where(b => args.Length == 0 || args[0] == b.ToString()))
        {
            double all = 0, sum = 0; int runs = 5; for (int s = 0; s < runs; s++)
            {
                rnd = new Random(s); zones = new List<Zone>(); var q = new Random(100 + s); var doc = Write(q, 330, bg); var list = Write(q, 110, bg); int top = 0, ltop = 0; double next = 40;
                Live(new Detector(), 1500, 5, delegate(double t) { if (t > next) { next = t + q.Next(5, 140); top = Math.Max(0, Math.Min(1300, top + q.Next(-60, 120))); if (q.Next(4) == 0) ltop = Math.Max(0, Math.Min(1300, ltop + q.Next(-40, 60))); } Grey(0, 0, W, 45, 40); Grey(0, 45, W, H - 45, bg - 8); Draw(list, 12, 98, 112, H - 98, ltop, bg); Draw(doc, 132, 98, 330, H - 98, top, bg); for (int i = 0; i < 9; i++) { Grey(12 + i * 34, 49, 30, 13, bg); Grey(17 + i * 34, 54, 20, 2, bg - 90); } }, new Rectangle(0, 47, W, H - 47)); all = Math.Max(all, worst); sum += last;
            }
            Check("light page (" + bg + "), read and scrolled for 25 minutes: at most " + all.ToString("0.0") + "% of it under a patch, " + (sum / runs).ToString("0.0") + "% at the end", all < 0.5);
        }
        if (args.Length > 0 && args[0] != "dark") return bad;
        // 2. A dark app beside a light page: its side bar is covered, and the patch does not run over onto the page.
        rnd = new Random(9); zones = new List<Zone>(); var dq = new Random(4); var dd = Write(dq, 370, 250); int tp = 0; double nx = 30; var det = new Detector(); Action<double> both = delegate(double t) { if (t > nx) { nx = t + dq.Next(10, 90); tp = Math.Max(0, Math.Min(1300, tp + dq.Next(-60, 120))); } Grey(0, 0, W, H, 25); Words(0, 10, 100, 250, 25, 150); Draw(dd, 102, 0, 378, H, tp, 250); };
        Live(det, 1200, 5, both, new Rectangle(104, 0, 376, H)); double bar = Letters(new Rectangle(0, 10, 100, 250)); Check("dark side bar next to a light page: " + bar.ToString("0") + "% of its letters covered, " + worst.ToString("0.0") + "% of the page", bar > 95 && worst < 0.5);
        // 3. Narrow bar of icons at the edge, light page beside it.
        rnd = new Random(2); zones = new List<Zone>(); tp = 0; nx = 30; Live(new Detector(), 900, 5, delegate(double t) { both(t); Grey(0, 0, 12, H, 25); for (int i = 0; i < 9; i++) Grey(4, 14 + i * 14, 4, 4, 190); Draw(dd, 12, 0, 468, H, tp, 250); }, new Rectangle(15, 0, 465, H)); bar = Letters(new Rectangle(0, 0, 12, H)); Check("narrow bar of icons beside a light page: " + bar.ToString("0") + "% covered, " + worst.ToString("0.0") + "% of the page", bar > 90 && worst < 1);
        // 4. A dark app is replaced by a light page. White logos and text were covered a moment ago.
        rnd = new Random(6); zones = new List<Zone>(); det = new Detector(); Live(det, 700, 5, delegate(double t) { Words(0, 0, W, H, 20, 140); Grey(200, 60, 24, 10, 253); Grey(40, 200, 18, 18, 253); }, new Rectangle(0, 0, W, H)); double was = Letters(new Rectangle(0, 0, W, H)); tp = 0; nx = 1e9;
        Live(det, 15, 5, delegate(double t) { Draw(dd, 0, 0, W, H, 0, 253); }, new Rectangle(0, 0, W, H)); Check("dark app (" + was.ToString("0") + "% covered) replaced by a light page: " + last.ToString("0.0") + "% of it still under a patch after 10 seconds", was > 85 && last < 0.5);
        Live(det, 600, 5, delegate(double t) { Draw(dd, 0, 0, W, H, 0, 253); }, new Rectangle(0, 0, W, H)); Check("and nothing comes back on it in 10 minutes (" + worst.ToString("0.0") + "%)", worst < 0.5);
        // 5. A page opens beside a dark side bar that is covered already.
        rnd = new Random(8); zones = new List<Zone>(); det = new Detector(); Live(det, 600, 5, delegate(double t) { Grey(0, 0, W, H, 25); Words(0, 10, 100, 250, 25, 150); }, new Rectangle(0, 0, 1, 1)); Live(det, 60, 5, delegate(double t) { Grey(0, 0, W, H, 25); Words(0, 10, 100, 250, 25, 150); Draw(dd, 101, 0, 379, H, 0, 250); }, new Rectangle(103, 0, 377, H));
        Check("a light page opens beside a covered side bar: " + last.ToString("0.0") + "% of the page under a patch, side bar " + Letters(new Rectangle(0, 10, 100, 250)).ToString("0") + "%", last < 0.5 && Letters(new Rectangle(0, 10, 100, 250)) > 95);
        Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
    }
}
