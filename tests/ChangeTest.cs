// What happens when something that was still for a long time starts to move, and the other way round. Real letters, simulated time, nothing is shown.
// Compile together with RealCheck.cs (it draws the pages).
using System; using System.Collections.Generic; using System.Drawing; using System.Linq; using OLEDRest;
static class ChangeTest
{
    const int W = 480, H = 270; static int bad; static void Check(string w, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + w); if (!ok) bad++; }
    static byte[] pic = new byte[W * H * 4]; static Random rnd = new Random(5);
    static void Fill(Rectangle r, int v) { r.Intersect(new Rectangle(0, 0, W, H)); for (int y = r.Top; y < r.Bottom; y++) for (int x = r.Left; x < r.Right; x++) { int p = (y * W + x) * 4; pic[p] = pic[p + 1] = pic[p + 2] = (byte)v; } }
    // A page of real letters, kept as sums so that any scroll position shrinks 8x8 dots to one spot like the graphics card does.
    sealed class Sheet
    {
        readonly int w, h; readonly int[] sum; public Sheet(int pw, int ph, Color back, Color ink, int seed)
        {
            w = pw; h = ph; sum = new int[(w + 1) * (h + 1)]; using (var b = RealCheck.Page(w, h, back, ink, seed)) { var l = b.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); var row = new byte[l.Stride]; for (int y = 0; y < h; y++) { System.Runtime.InteropServices.Marshal.Copy(l.Scan0 + y * l.Stride, row, 0, l.Stride); int t = 0; for (int x = 0; x < w; x++) { t += row[x * 4 + 1]; sum[(y + 1) * (w + 1) + x + 1] = sum[y * (w + 1) + x + 1] + t; } } b.UnlockBits(l); }
        }
        public void Draw(Rectangle at, int top) { top = Math.Max(0, Math.Min(h - at.Height * 8 - 1, top)); for (int y = 0; y < at.Height; y++) for (int x = 0; x < at.Width; x++) { int a = x * 8, b = top + y * 8, v = (sum[(b + 8) * (w + 1) + a + 8] - sum[b * (w + 1) + a + 8] - sum[(b + 8) * (w + 1) + a] + sum[b * (w + 1) + a]) / 64, p = ((at.Y + y) * W + at.X + x) * 4; pic[p] = pic[p + 1] = pic[p + 2] = (byte)v; } }
    }
    static readonly Rectangle page = new Rectangle(150, 20, 180, 220), side = new Rectangle(12, 20, 90, 220), logo = new Rectangle(420, 24, 24, 9);
    static double Part(List<Zone> on, Rectangle r, int from) { int n = 0, c = 0; for (int y = r.Top; y < r.Bottom; y++) for (int x = r.Left; x < r.Right; x++) { if (pic[(y * W + x) * 4] < from) continue; n++; if (on.Any(z => z.Cells.Contains(x, y) && z.Mask[(y - z.Cells.Y) * z.Cells.Width + x - z.Cells.X] > 0.5f)) c++; } return 100.0 * c / Math.Max(1, n); }

    // Runs one story. "after" is called at every look with the time since the change.
    static void Story(double before, double then, bool full, Action<double> draw, Action<double, List<Zone>, List<Zone>> look)
    {
        var d = new Detector(); var on = new List<Zone>(); double step = full ? 10 : 4; for (double t = 0; t < before + then; t += step)
        { Fill(new Rectangle(0, 0, W, H), 12); draw(t); for (int i = 0; i < pic.Length; i += 3) pic[i] = (byte)Math.Max(0, Math.Min(255, pic[i] + rnd.Next(-3, 4))); d.Add(pic, step); var gone = new List<Zone>(); var more = Engine.Choose(d, on, full, n => true, gone); on.RemoveAll(gone.Contains); on.AddRange(more); look(t - before, on, more); }
    }
    static void Film(Rectangle r, double t, int lo, int hi) { var q = new Random((int)(t * 10)); Fill(r, q.Next(lo, hi)); for (int i = 0; i < 60; i++) { var b = new Rectangle(r.X + q.Next(r.Width), r.Y + q.Next(r.Height), q.Next(8, 60), q.Next(8, 45)); b.Intersect(r); Fill(b, q.Next(lo, hi)); } }

    static int Main(string[] args)
    {
        try { System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.Idle; } catch (Exception) { }
        var text = new Sheet(1440, 26000, Color.FromArgb(24, 24, 28), Color.FromArgb(205, 205, 210), 2); var menu = new Sheet(720, 1800, Color.FromArgb(24, 24, 28), Color.FromArgb(205, 205, 210), 3); var all = new Rectangle(0, 0, W, H); bool talk = args.Contains("talk");
        foreach (int rest in new[] { 350, 900 })
            foreach (string how in new[] { "scrolls slowly without a stop", "scrolls quickly", "is scrolled now and then" })
            {
                double most = 0, sum = 0, sideLow = 100, bright = -1, before = 0; int looks = 0, news = 0, hop = 0, top = 0; double next = 0; string h2 = how; int rest2 = rest;
                Story(rest, 300, false, delegate(double t)
                {
                    double a = t - rest2; if (a >= 0) { if (h2[8] == 's' && h2[0] == 's') top = (int)(a * 25); else if (h2[0] == 's') top = (int)(a * 83) % 20000; else if (a >= next) { next = a + rnd.Next(6, 40); top += rnd.Next(90, 700); hop++; } }
                    menu.Draw(side, 0); text.Draw(page, top);
                }, delegate(double a, List<Zone> on, List<Zone> more)
                {
                    double c = Part(on, page, 70); if (a < 0) { before = c; return; } if (a < 8) return; looks++; sum += c; most = Math.Max(most, c); if (c < 1 && bright < 0) bright = a; news += more.Count(z => z.Cells.IntersectsWith(page)); sideLow = Math.Min(sideLow, Part(on, side, 70));
                    if (talk && a < 120) Console.WriteLine("        " + a + " s: " + c.ToString("0") + "% (" + on.Count(z => z.Cells.IntersectsWith(page)) + " patches, " + more.Count + " new)");
                });
                Check("dark text, still for " + (rest / 60) + " min (" + before.ToString("0") + "% dimmed), then " + how + ": at most " + most.ToString("0") + "% dimmed after 8 s, on average " + (sum / looks).ToString("0.0") + "%, " + news + " new patches in 5 min; the side bar beside it keeps " + sideLow.ToString("0") + "%", before > 80 && most <= 3 && sideLow > 80);
            }
        foreach (bool full in new[] { false, true })
            foreach (string kind in new[] { "dark", "light" })
            {
                bool f2 = full; int lo = kind == "dark" ? 10 : 60, hi = kind == "dark" ? 90 : 210; double has = 0, last = -1, back = -1, played = 0; int looks = 0, film = 0; Rectangle where = full ? all : new Rectangle(330, 10, 140, 110);
                // plays 5 minutes, paused 5 minutes, plays again
                Story(600, 400, full, delegate(double t) { Film(where, t < 300 ? t : t < 600 ? 300 : t, lo, hi); Fill(logo, 235); }, delegate(double a, List<Zone> on, List<Zone> more) { double c = Part(on, logo, 200); if (a < 0) { if (a < -300) played = Math.Max(played, c); last = c; return; } if (talk && a < 200) Console.WriteLine("        " + a + " s: logo " + c.ToString("0") + "%, others: " + string.Join("; ", on.Where(z => !z.Cells.IntersectsWith(logo)).Select(z => (z.Text ? "text " : "logo ") + z.Cells + " " + z.Bright.Length).ToArray())); looks++; if (c > 60) { has++; if (back < 0) back = a; } film += on.Count(z => !z.Cells.IntersectsWith(logo)) > 0 && a >= 20 ? 1 : 0; });
                Check("a " + kind + " film" + (full ? " or game that fills the screen" : " in a window") + ": its logo is " + (played > 60 ? "" : "NOT ") + "dimmed while it plays. Paused for 5 min (" + last.ToString("0") + "%), plays again: dimmed " + (100 * has / looks).ToString("0") + "% of the time (first after " + back + " s), other patches in " + film + " of " + looks + " looks", has >= 0.5 * looks && film <= looks / 10);
            }
        // The same dark page over the whole screen, with a wide side bar that stays and a page beside it that is scrolled.
        var wide = new Sheet(960, 2200, Color.FromArgb(27, 27, 29), Color.FromArgb(216, 216, 216), 12); double cover = 0, stray = 0, much = 0; int wt = 0, patches = 0; double wn = 0;
        Story(500, 0, true, delegate(double t) { if (t > wn) { wn = t + rnd.Next(4, 30); wt += rnd.Next(100, 700); } wide.Draw(new Rectangle(0, 0, 112, H - 1), 0); text.Draw(new Rectangle(140, 0, 180, H), wt); }, delegate(double a, List<Zone> on, List<Zone> more) { cover = Part(on, new Rectangle(0, 0, 112, H - 1), 70); stray = Math.Max(stray, Part(on, new Rectangle(140, 0, 180, H), 70)); patches = Math.Max(patches, on.Count); much = Math.Max(much, 100 * on.Sum(z => (double)z.Mask.Sum()) / (W * H)); });
        Check("a dark app over the whole screen: " + cover.ToString("0") + "% of its still side bar dimmed, " + stray.ToString("0") + "% of the page being scrolled, " + patches + " patches, " + much.ToString("0") + "% of the screen", cover > 80 && stray <= 3 && patches <= 10);
        double away = -1, again = -1; Story(500, 200, false, delegate(double t) { text.Draw(page, 0); if (t >= 500 && t < 512) Fill(new Rectangle(170, 60, 90, 80), 45); }, delegate(double a, List<Zone> on, List<Zone> more) { double c = Part(on, new Rectangle(170, 60, 90, 80), 70); if (a >= 0 && a < 12 && c < 5 && away < 0) away = a; if (a >= 12 && c > 80 && again < 0) again = a - 12; });
        Check("a menu opens for 12 s over dimmed text: the text under it is dimmed again after " + again + " s", again >= 0 && again <= 30);
        // Dark bars right against a light page: a title bar above it and a side bar beside it. The page must stay clean up to its edge.
        var paper = new Sheet(2400, 26000, Color.FromArgb(252, 248, 238), Color.FromArgb(45, 42, 38), 6); var tl = new Rectangle(4, 0, 60, 12); var pg = new Rectangle(70, 13, 290, 240); var sb = new Rectangle(4, 40, 60, 200); double worstRow = 0, bars = 0, depth = 0; int pt = 0; double nx = 0;
        Story(900, 0, false, delegate(double t) { if (t > nx) { nx = t + rnd.Next(6, 60); pt += rnd.Next(60, 500); } Fill(new Rectangle(0, 0, W, 13), 30); Fill(new Rectangle(0, 13, 70, H), 26); menu.Draw(tl, 4); menu.Draw(sb, 0); paper.Draw(pg, pt); }, delegate(double a, List<Zone> on, List<Zone> more)
        {
            if (a < -500) return; bars = Math.Min(Part(on, tl, 70), Part(on, sb, 70)); int stain = 0, n = 0; double sum = 0;
            foreach (var z in on) for (int k = 0; k < z.Mask.Length; k++) { int x = z.Cells.X + k % z.Cells.Width, y = z.Cells.Y + k / z.Cells.Width; if (!pg.Contains(x, y) || z.Mask[k] < 0.25f) continue; stain++; sum += z.Mask[k]; depth = Math.Max(depth, Math.Min(x - pg.X, y - pg.Y) + 1); } n = pg.Width * pg.Height; worstRow = Math.Max(worstRow, 100.0 * stain / n);
        });
        Check("dark bars right against a light page: " + bars.ToString("0") + "% of their letters dimmed, " + worstRow.ToString("0.00") + "% of the page, at most " + depth * 8 + " dots deep at 4K", bars > 90 && depth <= 1);
        Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
    }
}
