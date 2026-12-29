// Checks the detector with made-up pictures, and the settings backup in a separate test area of the registry.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using OLEDRest;

static class LogicTests
{
    const int W = 480, H = 270; static int bad = 0; static Random rnd = new Random(7);
    static void Check(string what, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); if (!ok) bad++; }

    static void Clear(string dir) { if (!Directory.Exists(dir)) return; foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(dir, true); }
    /// A pretend Windows with up to three screens and a person who does things in a random order. After every Undo each screen must show what the person chose for it last. Pictures are compared by content, because the file may have been moved.
    static string AnyOrder(int seed, string dir, string root, ref int undone)
    {
        const string desk = @"Control Panel\Desktop", cols = @"Control Panel\Colors"; Clear(dir); string themes = Path.Combine(dir, @"Microsoft\Windows\Themes"); Directory.CreateDirectory(themes); var r = new Random(seed); int made = 0; string file = Path.Combine(dir, "home", "OLEDRest.undo.ini"), said = "";
        Func<string, string, string> get = delegate(string k, string n) { using (var q = Registry.CurrentUser.OpenSubKey(root + k)) return q.GetValue(n) as string ?? ""; }; Action<string, string, string> set = delegate(string k, string n, string v) { using (var q = Registry.CurrentUser.CreateSubKey(root + k)) q.SetValue(n, v); };
        string[] ids = new[] { @"\\?\A=1", "B", "C" }.Take(1 + r.Next(3)).ToArray(); var path = new Dictionary<string, string>(); var seen = new Dictionary<string, string>(); var want = new Dictionary<string, string>(); var on = new HashSet<string>(ids); var judged = new HashSet<string>(); var movable = new HashSet<string>(); string tone = "10 20 30"; bool applied = false; var kept = new Dictionary<string, string>();
        Action<string, string> show = delegate(string id, string p) { path[id] = p; seen[id] = p.Length == 0 ? "" : File.Exists(p) ? File.ReadAllText(p) : "missing " + p; };
        // Some pictures are read-only, and Windows uses one and the same file name for some that come from other apps.
        Func<string> picture = delegate { string p = ids.Length == 1 && r.Next(4) == 0 ? Path.Combine(themes, "TranscodedWallpaper") : Path.Combine(dir, "p" + ++made + (r.Next(2) == 0 ? ".png" : ".jpg")); if (File.Exists(p)) File.SetAttributes(p, FileAttributes.Normal); File.WriteAllText(p, "content " + made + " " + r.Next()); if (r.Next(4) == 0) File.SetAttributes(p, FileAttributes.ReadOnly); return p; };
        var twice = new HashSet<string>(); Action rare = delegate { foreach (var i in twice.Where(t => path[t] != get(desk, "WallPaper")).ToArray()) { judged.Remove(i); twice.Remove(i); } };      // an old picture chosen again on one screen, then a new one on another: Windows no longer tells it from the time before
        Action<string, string> choose = delegate(string id, string p) { show(id, p); want[id] = seen[id]; judged.Add(id); twice.Remove(id); if (ids.Length == 1 || r.Next(2) == 0) set(desk, "WallPaper", p); rare(); };
        Func<PcSettings> start = delegate { return new PcSettings(file, root, false) { WindowsCopy = "", Pictures = delegate { return ids.Where(on.Contains).Select(i => new KeyValuePair<string, string>(i, path[i])).ToList(); }, PutPicture = show, Show = delegate(string p, int c) { set(desk, "WallPaper", p); foreach (var i in ids) show(i, p); } }; };
        string first = picture(); set(desk, "WallPaper", first); set(cols, "Background", tone); foreach (var i in ids) { show(i, first); want[i] = seen[i]; } if (ids.Length > 1 && r.Next(2) == 0) choose(ids[1], picture()); judged.Clear(); var s = start();
        for (int step = 0; step < 14; step++)
        {
            int what = r.Next(14); string id = ids[r.Next(ids.Length)];
            if (what < 3) { said += " apply"; if (!applied) { judged.Clear(); foreach (var i in ids.Where(on.Contains)) judged.Add(i); } foreach (var i in ids) if (on.Contains(i)) { movable.Add(path[i]); kept[i] = want[i]; } else if (!kept.ContainsKey(i) || kept[i] != want[i]) judged.Remove(i); if (on.All(i => want[i] == "") && get(desk, "WallPaper") != "") foreach (var i in on) judged.Remove(i);       // plain screens may get the picture of an unplugged one, and a picture that was never there while Apply was pressed cannot be known
                s.Apply(false, 2, false, true, false); applied = true; }
            else if (what < 5) { if (on.Contains(id)) { said += " picture:" + id; choose(id, picture()); } }
            else if (what == 5) { said += " picture:all"; string p = picture(); set(desk, "WallPaper", p); foreach (var i in ids) if (on.Contains(i)) { show(i, p); want[i] = seen[i]; judged.Add(i); twice.Remove(i); } else judged.Remove(i); rare(); }
            else if (what == 6) { said += " colour"; tone = r.Next(1, 200) + " 7 7"; set(cols, "Background", tone); set(desk, "WallPaper", ""); foreach (var i in ids) if (on.Contains(i)) { if (!applied) want[i] = ""; else if (seen[i].Length > 0) judged.Remove(i); show(i, ""); } twice.Clear(); }      // what a screen gets back when its new picture was taken away by hand is a matter of taste
            else if (what == 7) { string p = movable.FirstOrDefault(m => m.StartsWith(Path.Combine(dir, "p")) && File.Exists(m) && File.ReadAllLines(file).Any(l => l.StartsWith("picture") && l.EndsWith("=" + m))); if (applied && p != null) { said += " move:" + Path.GetFileName(p); File.SetAttributes(p, FileAttributes.Normal); File.Delete(p); } }
            else if (what >= 12)
            {
                string p = movable.Where(m => m.StartsWith(Path.Combine(dir, "p")) && File.Exists(m)).OrderBy(m => r.Next()).FirstOrDefault(); if (!applied || p == null || !on.Contains(id)) continue; bool every = what == 13; said += " again:" + (every ? "all" : id) + ":" + Path.GetFileName(p); set(desk, "WallPaper", p);
                foreach (var i in ids) if (on.Contains(i) && (every || i == id)) { show(i, p); want[i] = seen[i]; judged.Add(i); twice.Add(i); } else if (every) judged.Remove(i); rare();
            }
            else if (what == 8) { if (ids.Length > 1 && !(on.Count == 1 && on.Contains(id))) { said += (on.Contains(id) ? " unplug:" : " plug:") + id; if (!on.Remove(id)) on.Add(id); } }
            else if (what == 9) { said += " restart"; s = start(); }
            else if (applied)
            {
                said += " undo"; foreach (var i in ids) if (!on.Contains(i) && (!kept.ContainsKey(i) || kept[i] != want[i])) judged.Remove(i); s.Undo(); undone++; applied = false; movable.Clear(); kept.Clear(); twice.Clear();
                foreach (var i in ids.Where(judged.Contains)) if (seen[i] != want[i]) return " (order " + seed + ":" + said + "; screen " + i + " shows \"" + seen[i] + "\" instead of \"" + want[i] + "\")";
                if (get(cols, "Background") != tone) return " (order " + seed + ":" + said + "; colour " + get(cols, "Background") + " instead of " + tone + ")";
                if (s.CanUndo) return " (order " + seed + ":" + said + "; Undo is still possible)"; foreach (var i in ids) want[i] = seen[i];
                foreach (var i in ids) if (path[i].Length > 0 && !File.Exists(path[i])) show(i, "");
                foreach (var i in ids) want[i] = seen[i];
            }
        }
        return "";
    }
    static string Cut(string root, string key) { return key.Substring(root.Length); }
    static byte[] pic = new byte[W * H * 4];
    static void Fill(Rectangle r, int v) { for (int y = Math.Max(0, r.Top); y < Math.Min(H, r.Bottom); y++) for (int x = Math.Max(0, r.Left); x < Math.Min(W, r.Right); x++) { int p = (y * W + x) * 4; pic[p] = pic[p + 1] = pic[p + 2] = (byte)v; } }
    // A moving scene: blobs of different brightness in new places every time.
    static void Moving(Rectangle r) { Fill(r, rnd.Next(20, 120)); for (int i = 0; i < 260; i++) { var b = new Rectangle(r.X + rnd.Next(r.Width), r.Y + rnd.Next(r.Height), rnd.Next(10, 70), rnd.Next(10, 50)); b.Intersect(r); Fill(b, rnd.Next(0, 256)); } }
    static void Noise() { for (int i = 0; i < pic.Length; i++) pic[i] = (byte)Math.Max(0, Math.Min(255, pic[i] + rnd.Next(-5, 6))); }

    static readonly Rectangle all = new Rectangle(0, 0, W, H), hp = new Rectangle(20, 12, 60, 6), logo = new Rectangle(430, 14, 30, 16), bar = new Rectangle(0, 258, W, 12);
    static List<Zone> Run(Detector d, double seconds, Action draw) { for (double t = 0; t < seconds; t += 10) { draw(); Noise(); d.Add(pic, 10); } return d.Find(); }
    static bool Covers(List<Zone> z, Rectangle r) { return z.Any(o => o.Cells.Contains(r) && r.Width * r.Height > 0.2 * o.Cells.Width * o.Cells.Height); }

    // The limit in games counts everything together. Text comes first here, then logos, as in a game whose bars change.
    static void GameLimit()
    {
        int blocks = 10, bars = 0, high = 0, news = 0; var d = new Detector(); var on = new List<Zone>();
        Action hud = delegate { Fill(all, 12); for (int k = 0; k < blocks; k++) for (int l = 0; l < 2; l++) for (int c = 0; c < 6; c++) Fill(new Rectangle(14 + k % 8 * 58 + c * 4, 40 + k / 8 * 50 + l * 9, 3, 5), 90); for (int k = 0; k < bars; k++) Fill(new Rectangle(14 + k * 50, 240, 20, 4), 200); };
        Action<double, bool> live = delegate(double secs, bool full) { high = news = 0; for (double t = 0; t < secs; t += 10) { hud(); Noise(); d.Add(pic, 10); var gone = new List<Zone>(); var more = Engine.Choose(d, on, full, n => true, gone); foreach (var g in gone) on.Remove(g); on.AddRange(more); news += more.Count + gone.Count; high = Math.Max(high, on.Count); } };
        Func<double> size = delegate { return 100 * on.Where(o => o.Text).Sum(o => (double)o.Mask.Sum()) / (W * H); };
        live(400, true); Check("a game with 10 pieces of still text: " + on.Count + " patches, all text", on.Count == 10 && on.All(o => o.Text));
        bars = 9; live(400, true); Check("then 9 bars appear: never more than 10 patches (" + high + "), the bars go first (" + on.Count(o => !o.Text) + " of 9)", high <= 10 && on.Count(o => !o.Text) == 9 && on.Count == 10);
        live(1200, true); Check("20 minutes later: nothing came or went (" + news + ")", news == 0);
        bars = 0; live(400, true); Check("the bars leave: the text is covered again (" + on.Count + ")", high <= 10 && on.Count == 10 && on.All(o => o.Text));
        blocks = 24; d = new Detector(); on = new List<Zone>(); live(400, false); int desk = on.Count; live(10, true); Check("an app with " + desk + " text patches fills the screen: " + on.Count + " stay, " + size().ToString("0") + "% of the screen", desk == 24 && on.Count <= 10 && on.Count > 0 && size() <= 12.1);
        live(600, true); Check("and it stays calm after that (" + news + " changes)", news == 0);
    }

    static int Main(string[] ask)
    {
        if (ask.Length == 3 && ask[0] == "orders") { string bx = Path.Combine(Path.GetTempPath(), "pk-orders-" + ask[1]), rt = @"Software\OLEDRestTest" + ask[1] + @"\"; int un = 0, bad1 = 0; for (int i = int.Parse(ask[1]); i <= int.Parse(ask[2]); i++) { string w = AnyOrder(i, bx, rt, ref un); if (w.Length > 0) { if (bad1++ < 6) Console.WriteLine(w); } } Console.WriteLine(un + " Undos, " + bad1 + " wrong"); Registry.CurrentUser.DeleteSubKeyTree(rt.TrimEnd('\\'), false); Clear(bx); return bad1; }      // LogicTests orders 1 5000: only the random orders, as many as wanted
        System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.Idle;      // never in the way of a game
        var d = new Detector(); Action game = delegate { Moving(all); Fill(hp, 220); Fill(logo, 200); };
        Check("nothing is dimmed in the first 2 minutes", Run(d, 120, game).Count == 0);
        var z = Run(d, 90, game);
        Check("game: health bar and logo are found", Covers(z, hp) && Covers(z, logo));
        Check("game: nothing else is dimmed (" + z.Count + ")", z.Count == 2);
        var held = z; Moving(all); d.Add(pic, 10);
        Check("logo gone: patches are dropped at the next look", held.All(o => !d.StillThere(o)));
        Run(d, 400, game); Run(d, 60, delegate { Moving(all); }); Run(d, 30, game);
        Check("back from a 1 minute menu: found again within half a minute", Covers(d.Find(), hp));

        Check("film without a logo: nothing", Run(new Detector(), 1200, delegate { Moving(all); }).Count == 0);
        Check("film with black bars: nothing", Run(new Detector(), 600, delegate { Fill(all, 0); Moving(new Rectangle(0, 35, W, 200)); }).Count == 0);
        d = new Detector(); Run(d, 300, delegate { Moving(all); Fill(logo, 190); }); int tvSeen = 0, tvOther = 0; for (int k = 0; k < 20; k++) { var l = Run(d, 10, delegate { Moving(all); Fill(logo, 190); }); if (l.Any(o => o.Cells.Contains(logo))) tvSeen++; if (l.Any(o => !o.Cells.Contains(logo))) tvOther++; }
        Check("film with a channel logo: found in " + tvSeen + " of 20 looks, and never anything else", tvSeen >= 10 && tvOther == 0);
        z = Run(new Detector(), 300, delegate { Moving(all); Fill(bar, 235); });
        Check("bright taskbar under a moving picture is found", Covers(z, bar) && z.Count == 1);
        Check("white page being read: left alone", Run(new Detector(), 600, delegate { Fill(all, 18); Fill(new Rectangle(90, 20, 300, 240), 245); }).Count == 0);
        z = Run(new Detector(), 600, delegate { Fill(all, 18); for (int l = 0; l < 26; l++) for (int c = 0; c < 70; c++) if ((l * 31 + c * 17) % 5 != 0) Fill(new Rectangle(110 + c * 4, 30 + l * 8, 3, 4), 210); });
        Check("bright text on a dark page being read: left alone (" + z.Count + ")", z.Count == 0);
        Check("still bright sky over a moving scene: left alone", Run(new Detector(), 600, delegate { Moving(all); Fill(new Rectangle(0, 0, W, 110), 200); }).Count == 0);
        Check("dark stuck things: left alone", Run(new Detector(), 600, delegate { Moving(all); Fill(logo, 60); }).Count == 0);
        z = Run(new Detector(), 600, delegate { Fill(all, 10); for (int i = 0; i < 60; i++) Fill(new Rectangle(10 + (i % 12) * 39, 12 + (i / 12) * 52, 16, 14), 200); });
        Check("never more than 10 patches or 12% of the screen (" + z.Count + ")", z.Count <= 10 && z.Sum(o => o.Cells.Width * o.Cells.Height) <= 0.12 * W * H);
        var sw = System.Diagnostics.Stopwatch.StartNew(); var q = new Detector(); for (int i = 0; i < 20; i++) { q.Add(pic, 10); q.Find(); }
        Console.WriteLine("      one look costs {0:0.0} ms of processor time", sw.Elapsed.TotalMilliseconds / 20);

        // ----- text, menus and icons that stay -----
        Action<Rectangle, int, int> words = delegate(Rectangle r, int step, int v) { for (int y = r.Y, l = 0; y + 5 <= r.Bottom; y += step, l++) for (int x = r.X, c = 0; x + 3 <= r.Right; x += 4, c++) if ((l * 31 + c * 17) % 5 != 0) Fill(new Rectangle(x, y, 3, 5), v); };
        Func<List<Zone>, Rectangle, double> under = delegate(List<Zone> zs, Rectangle r) { int hit = 0, tot = 0; for (int y = r.Y; y < r.Bottom; y++) for (int x = r.X; x < r.Right; x++) { if (pic[(y * W + x) * 4] < 75) continue; tot++; if (zs.Any(o => o.Cells.Contains(x, y) && o.Mask[(y - o.Cells.Y) * o.Cells.Width + x - o.Cells.X] > 0.5f)) hit++; } return tot == 0 ? 0 : hit / (double)tot; };
        Rectangle side = new Rectangle(6, 20, 56, 230), chat = new Rectangle(112, 16, 200, 200), icons = new Rectangle(400, 30, 60, 12); List<Zone> lg = null; Func<Detector, List<Zone>> text = delegate(Detector t) { lg = t.Find(); return t.FindText(lg, 24, 0.6); };
        Action app = delegate { Fill(all, 12); words(side, 10, 120); words(chat, 9, 170); Fill(new Rectangle(402, 32, 6, 6), 90); Fill(new Rectangle(420, 32, 6, 6), 90); };
        var td = new Detector(); Run(td, 250, app); Check("text of an app: nothing in the first 4 minutes", text(td).Count == 0);
        Run(td, 70, app); z = text(td); var both = lg.Concat(z).ToList(); Check("after 5 minutes: side bar " + (100 * under(both, side)).ToString("0") + "%, main text " + (100 * under(both, chat)).ToString("0") + "%, dark icons " + (100 * under(both, icons)).ToString("0") + "% covered, in " + both.Count + " pieces", under(both, side) > 0.97 && under(both, chat) > 0.97 && under(both, icons) > 0.97 && both.Count <= 12);
        Check("the same place is not covered twice", td.FindText(both, 24, 0.6).Count == 0);
        app(); words(new Rectangle(112, 225, 200, 30), 9, 170); d = td; Noise(); d.Add(pic, 4); Check("a new line below: the old patches stay, the new line is still bright", z.All(o => d.StillThere(o)) && under(both, new Rectangle(112, 232, 200, 22)) < 0.02);
        app(); Fill(new Rectangle(112, 16, 200, 60), 30); d.Add(pic, 4); Check("a menu over a part of it: brightens there, the side bar stays", z.Any(o => !d.StillThere(o) && o.Cells.IntersectsWith(chat)) && z.Where(o => o.Cells.Right < 100).All(o => d.StillThere(o)));
        Action<int> lines = delegate(int from) { Fill(all, 12); words(side, 10, 120); for (int y = from; y + 5 <= 216; y += 9) for (int x = 112; x + 3 <= 312; x += 4) if (rnd.Next(5) != 0) Fill(new Rectangle(x, y, 3, 5), rnd.Next(110, 200)); };
        foreach (bool steps in new[] { false, true })
        {
            bool st = steps; td = new Detector(); Run(td, 900, delegate { lines(16 + (st ? 0 : rnd.Next(9))); }); z = text(td); z = lg.Concat(z).ToList();
            Check((st ? "a chat or terminal where new lines keep coming" : "text you scroll") + " stays bright (" + (100 * under(z, chat)).ToString("0") + "% covered), the side bar is covered (" + (100 * under(z, side)).ToString("0") + "%)", under(z, side) > 0.97 && under(z, chat) < 0.05);
        }
        td = new Detector(); Action white = delegate { Fill(all, 12); words(side, 10, 120); Fill(new Rectangle(90, 20, 300, 240), 245); for (int l = 0; l < 22; l++) for (int c = 0; c < 60; c++) if ((l * 31 + c * 17) % 5 != 0) Fill(new Rectangle(110 + c * 4, 30 + l * 10, 3, 4), 120); }; Run(td, 900, white); z = text(td); Check("white page: untouched (" + (100 * under(z, new Rectangle(90, 20, 300, 240))).ToString("0.0") + "%), the dark side bar beside it is covered", under(z, new Rectangle(90, 20, 300, 240)) < 0.005 && under(z, side) > 0.9);
        rnd = new Random(3); Moving(new Rectangle(100, 40, 260, 180)); var shot = (byte[])pic.Clone(); td = new Detector(); Run(td, 900, delegate { Buffer.BlockCopy(shot, 0, pic, 0, pic.Length); }); z = text(td); Check("a photo that stays: left alone (" + (100 * under(z, new Rectangle(100, 40, 260, 180))).ToString("0") + "% of it)", under(z, new Rectangle(100, 40, 260, 180)) < 0.05);
        td = new Detector(); Run(td, 1200, delegate { Moving(all); }); Check("film in a window: nothing", text(td).Count == 0);
        app(); sw.Restart(); td = new Detector(); Run(td, 320, app); sw.Restart(); for (int i = 0; i < 20; i++) td.FindText(new List<Zone>(), 24, 0.6); Console.WriteLine("      looking for text costs {0:0.0} ms more", sw.Elapsed.TotalMilliseconds / 20);

        td = new Detector(); Run(td, 400, app); z = td.FindText(new List<Zone>(), 6, 0.12); Check("in a game: never more than asked for (" + z.Count + " pieces, " + (100 * z.Sum(o => (double)o.Mask.Sum()) / (W * H)).ToString("0") + "% of the screen)", z.Count <= 6 && z.Sum(o => (double)o.Mask.Sum()) <= 0.12 * W * H && td.FindText(new List<Zone>(), 0, 0.1).Count == 0);

        GameLimit();

        // Real letters in the sizes and colours of dark apps, drawn as on a 4K screen and shrunk like the graphics card does.
        foreach (var kind in new[] { "white,235,34", "light grey,196,34", "soft grey,132,30", "light grey small,196,22", "soft grey small,132,22" })
        {
            var kp = kind.Split(','); var one = new byte[W * H * 4]; double lum = 0;
            using (var bmp = new Bitmap(1920, 1080, System.Drawing.Imaging.PixelFormat.Format32bppRgb)) using (var g = Graphics.FromImage(bmp)) using (var fnt = new Font("Segoe UI", int.Parse(kp[2]), GraphicsUnit.Pixel))
            {
                g.Clear(Color.FromArgb(14, 15, 18)); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit; int v = int.Parse(kp[1]);
                using (var br = new SolidBrush(Color.FromArgb(v, v, v))) for (int y = 40; y < 1000; y += int.Parse(kp[2]) * 2) g.DrawString("New session, plugins and more: a side bar that never changes 123", fnt, br, 40, y);
                var l = bmp.LockBits(new Rectangle(0, 0, 1920, 1080), System.Drawing.Imaging.ImageLockMode.ReadOnly, bmp.PixelFormat); var raw = new byte[1920 * 1080 * 4]; System.Runtime.InteropServices.Marshal.Copy(l.Scan0, raw, 0, raw.Length); bmp.UnlockBits(l);
                for (int y = 0; y < 135; y++) for (int x = 0; x < 240; x++) for (int c = 0; c < 3; c++) { int t = 0; for (int j = 0; j < 8; j++) for (int i = 0; i < 8; i++) t += raw[((y * 8 + j) * 1920 + x * 8 + i) * 4 + c]; one[(y * W + x) * 4 + c] = (byte)(t / 64); }
                int lit = 0, cov = 0; td = new Detector(); Run(td, 330, delegate { Buffer.BlockCopy(one, 0, pic, 0, pic.Length); }); z = text(td); both = lg.Concat(z).ToList();
                for (int y = 0; y < 1080; y++) for (int x = 0; x < 1920; x++) { if (raw[(y * 1920 + x) * 4 + 1] < v * 0.7) continue; lit++; int cx = x / 8, cy = y / 8; if (both.Any(o => o.Cells.Contains(cx, cy) && o.Mask[(cy - o.Cells.Y) * o.Cells.Width + cx - o.Cells.X] > 0.5f)) cov++; }
                lum = 100.0 * cov / Math.Max(1, lit); Check("real letters, " + kp[0] + " at " + kp[2] + " dots: " + lum.ToString("0") + "% of the lit dots are covered", lum > (v > 150 ? 90 : -1));
            }
        }

        // ----- other screen shapes -----
        Func<int, int, Size> grid = delegate(int gw, int gh) { return ScreenReader.GridFor(new Size(gw, gh)); };
        Check("4K and 1080p use 480x270", grid(3840, 2160) == new Size(480, 270) && grid(1920, 1080) == new Size(480, 270));
        foreach (var sz in new[] { new Size(3440, 1440), new Size(5120, 1440), new Size(2160, 3840), new Size(1920, 1200) })
        {
            var g = grid(sz.Width, sz.Height); var det = new Detector(g.Width, g.Height); var buf = new byte[g.Width * g.Height * 4]; var spot = new Rectangle(g.Width - 50, g.Height - 30, 30, 12);
            int seen = 0, other = 0; for (int t = 0; t < 45; t++) { for (int i = 0; i < buf.Length; i++) buf[i] = 0; for (int k = 0; k < 200; k++) { int bx = rnd.Next(g.Width), by = rnd.Next(g.Height), v = rnd.Next(256); for (int y = by; y < Math.Min(g.Height, by + 25); y++) for (int x = bx; x < Math.Min(g.Width, bx + 35); x++) { int p = (y * g.Width + x) * 4; buf[p] = buf[p + 1] = buf[p + 2] = (byte)v; } }
                for (int y = spot.Top; y < spot.Bottom; y++) for (int x = spot.Left; x < spot.Right; x++) { int p = (y * g.Width + x) * 4; buf[p] = buf[p + 1] = buf[p + 2] = 220; } det.Add(buf, 10); if (t < 25) continue; var fz = det.Find(); if (fz.Any(o => o.Cells.Contains(spot))) seen++; if (fz.Any(o => !o.Cells.Contains(spot))) other++; }
            Check("screen " + sz.Width + "x" + sz.Height + " (" + g.Width + "x" + g.Height + "): the stuck spot is found in " + seen + " of 20 looks at a wild picture, and never anything else", seen >= 10 && other == 0);
        }
        // A screen to the left of the main one has negative positions.
        var wt = new Watch { Bounds = new Rectangle(-2560, 100, 2560, 1440), Reader = new ScreenReader("none", new Rectangle(-2560, 100, 2560, 1440)) };
        Check("patches land on the right screen", wt.Pixels(new Rectangle(0, 0, 480, 270)) == wt.Bounds && wt.Pixels(new Rectangle(240, 135, 48, 27)) == new Rectangle(-1280, 820, 256, 144));
        bool turn = true; foreach (int rot in new[] { 1, 2, 3, 4 }) { var used = new HashSet<int>(); int tw = rot % 2 == 0 ? 270 : 480, th = rot % 2 == 0 ? 480 : 270; for (int y = 0; y < 270; y++) for (int x = 0; x < 480; x++) { int sx, sy; ScreenReader.Turn(rot, x, y, 480, 270, out sx, out sy); if (sx < 0 || sy < 0 || sx >= tw || sy >= th || !used.Add(sy * tw + sx)) turn = false; } }
        Check("turned screens: every point is read exactly once", turn);

        // ----- anti-cheat games -----
        string dir = Path.Combine(Path.GetTempPath(), "pk-games-" + Guid.NewGuid().ToString("N"));
        try
        {
            string g1 = Path.Combine(dir, @"common\Safe Game\bin"), g2 = Path.Combine(dir, @"common\Online Game\Binaries\Win64"); Directory.CreateDirectory(g1); Directory.CreateDirectory(g2); Directory.CreateDirectory(Path.Combine(dir, @"common\Online Game\EasyAntiCheat"));
            Check("a game with EasyAntiCheat files is recognised", AntiCheat.Is(Path.Combine(g2, "online.exe"))); Check("the game next to it is not", !AntiCheat.Is(Path.Combine(g1, "safe.exe")));
            Check("known by name, normal apps are not", AntiCheat.Is(@"X:\a\cs2.exe") && AntiCheat.Is(@"X:\a\RobloxPlayerBeta.exe") && AntiCheat.Is(@"X:\a\Diablo IV.exe") && !AntiCheat.Is(@"C:\Windows\System32\notepad.exe") && !AntiCheat.Is(""));
            // BattlEye leaves a folder in "Local". That says nothing about the other apps there.
            foreach (var sub in new[] { @"Users\me\AppData\Local\BattlEye", @"Users\me\AppData\Local\Discord\app-1.0", @"Users\me\AppData\Local\Programs\Editor", @"Users\me\AppData\Roaming\EasyAntiCheat", @"Users\me\AppData\Roaming\Music\bin", @"Users\me\EasyAntiCheat", @"Users\me\tool", @"Downloads\EasyAntiCheat", @"Downloads\Online\bin", @"Downloads\Online\BattlEye" }) Directory.CreateDirectory(Path.Combine(dir, sub));
            Check("chat, editor and music apps in the user folder are not games", !AntiCheat.Is(Path.Combine(dir, @"Users\me\AppData\Local\Discord\app-1.0\Discord.exe")) && !AntiCheat.Is(Path.Combine(dir, @"Users\me\AppData\Local\Programs\Editor\Code.exe")) && !AntiCheat.Is(Path.Combine(dir, @"Users\me\AppData\Roaming\Music\bin\Music.exe")) && !AntiCheat.Is(Path.Combine(dir, @"Users\me\tool\tool.exe")));
            Check("a game with BattlEye inside a download folder still is", AntiCheat.Is(Path.Combine(dir, @"Downloads\Online\bin\online.exe")));
            // Some launchers put a game into a folder that is called like one of Windows' own.
            foreach (var sub in new[] { "appdata", "local", "programs", "temp", "packages", "documents" }) { string g = Path.Combine(dir, @"Launcher\Library\game " + sub, sub); Directory.CreateDirectory(Path.Combine(g, "EasyAntiCheat")); Check("a game in a folder of its own called " + sub + " is recognised", AntiCheat.Is(Path.Combine(g, "play.exe"))); }
            // Unreal Engine packs a game into a folder called "Windows". "Common Files" and a download folder on another drive hold things that do not belong together.
            foreach (var sub in new[] { @"My Game\Windows\EasyAntiCheat", @"My Game\Windows\Project\Binaries\Win64", @"Common Files\BattlEye", @"Common Files\Helper", @"other drive\Downloads\EasyAntiCheat", @"other drive\Downloads\Tool" }) Directory.CreateDirectory(Path.Combine(dir, sub));
            Check("a game inside a folder called Windows is recognised", AntiCheat.Is(Path.Combine(dir, @"My Game\Windows\Project\Binaries\Win64\play-win64.exe"))); Check("apps in Common Files and in a moved download folder are not games", !AntiCheat.Is(Path.Combine(dir, @"Common Files\Helper\helper.exe")) && !AntiCheat.Is(Path.Combine(dir, @"other drive\Downloads\tool.exe")) && !AntiCheat.Is(Path.Combine(dir, @"other drive\Downloads\Tool\tool.exe")));
            // A small window that two others hide together, and one of which a corner looks out.
            var pair = new List<Rectangle> { new Rectangle(0, 0, 500, 900), new Rectangle(500, 0, 500, 900) }; Check("a small window behind two others side by side is hidden, one that looks out is not", !Scene.Peeks(new Rectangle(450, 300, 100, 60), pair) && Scene.Peeks(new Rectangle(950, 300, 100, 60), pair) && Scene.Peeks(new Rectangle(1200, 300, 100, 60), pair));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        var scan = Scene.Scan(System.Windows.Forms.Screen.AllScreens.Select(q1 => q1.Bounds).ToArray(), new HashSet<string>(), delegate { return false; });
        Console.WriteLine("      now in front: " + Scene.ExeOf(scan.FrontPath) + ", full screen: " + scan.AnyFull + ", screens: " + scan.Screens.Length + ", open apps: " + Win.OpenApps().Count);
        Check("the app in front has a real path", scan.FrontPath.Length == 0 || File.Exists(scan.FrontPath));

        // ----- calls, sharing and presentations -----
        const string calls = @"Software\OLEDRestTest\Calls\"; DateTime boot = DateTime.UtcNow.AddHours(-3); long t1 = DateTime.UtcNow.AddMinutes(-5).ToFileTimeUtc(), t0 = DateTime.UtcNow.AddDays(-2).ToFileTimeUtc(); var on = new HashSet<string> { "zoom", "nvidia broadcast" };
        Action<string, long, long> note = delegate(string key, long a, long b) { using (var k = Registry.CurrentUser.CreateSubKey(calls + key)) { k.SetValue("LastUsedTimeStart", a, RegistryValueKind.QWord); k.SetValue("LastUsedTimeStop", b, RegistryValueKind.QWord); } };
        Func<bool> busy = delegate { return Busy.InUse(calls, boot, on.Contains); }; Action wipe = delegate { Registry.CurrentUser.DeleteSubKeyTree(@"Software\OLEDRestTest", false); };
        try
        {
            wipe(); Check("no call when Windows has no notes", !busy()); note(@"microphone\NonPackaged\C:#Apps#Zoom.exe", t1, t1 + 100); Check("a finished call does not count", !busy());
            note(@"microphone\NonPackaged\C:#Apps#Zoom.exe", t1, 0); Check("microphone in use: a call", busy()); on.Remove("zoom"); Check("the app has crashed and is gone: no call", !busy()); on.Add("zoom");
            wipe(); note(@"microphone\NonPackaged\C:#Apps#Zoom.exe", t0, 0); Check("left over from before the last start of the PC: no call", !busy());
            wipe(); note(@"microphone\NonPackaged\C:#Apps#NVIDIA Broadcast.exe", t1, 0); Check("a program that always holds the microphone does not count", !busy());
            wipe(); note(@"webcam\MSTeams_8wekyb3d8bbwe", t1, 0); Check("camera in use by a Store app: a call", busy()); wipe(); note(@"graphicsCaptureProgrammatic\NonPackaged\C:#Apps#Zoom.exe", t1, 0); Check("screen being shared or recorded", busy());
        }
        finally { wipe(); }
        var bw = System.Diagnostics.Stopwatch.StartNew(); bool b0 = Busy.Now("game"); double bm = bw.Elapsed.TotalMilliseconds; bw.Restart(); bool s0 = Native.SoundPlaying();
        Console.WriteLine("      on this PC now: call " + b0 + " (" + bm.ToString("0.0") + " ms), sound " + s0 + " (" + bw.Elapsed.TotalMilliseconds.ToString("0.0") + " ms)"); Check("a PowerPoint slide show counts", Busy.Now("powerpnt"));
        int fine = 0, odd = 0; foreach (var c in new[] { "microphone", "webcam", "graphicsCaptureProgrammatic", "graphicsCaptureWithoutBorder" }) foreach (var sub in new[] { "", @"\NonPackaged" }) using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\" + c + sub)) if (k != null) foreach (var n in k.GetSubKeyNames()) using (var q1 = k.OpenSubKey(n)) { object a = q1.GetValue("LastUsedTimeStart"), b = q1.GetValue("LastUsedTimeStop"); if (a == null) continue; if (a is long && b is long && ((long)b == 0 || (long)b >= (long)a)) fine++; else odd++; }
        Check("Windows' own notes on this PC have the expected form (" + fine + " apps)", odd == 0);

        // ----- PlayStation controllers -----
        Func<int, int, int[], byte[]> rep = delegate(int id, int len, int[] sticks) { var r = new byte[len]; r[0] = (byte)id; foreach (int i in sticks) r[i] = 128; return r; };
        var kinds = new[] { Tuple.Create("DualShock 4, cable", 4, rep(1, 64, new[] { 1, 2, 3, 4 }), 5, 8, new[] { 10, 11, 13, 20 }, 7), Tuple.Create("DualShock 4, Bluetooth", 4, rep(0x11, 78, new[] { 3, 4, 5, 6 }), 7, 10, new[] { 12, 13, 15, 22 }, 9),
            Tuple.Create("DualSense, cable", 5, rep(1, 64, new[] { 1, 2, 3, 4 }), 8, 5, new[] { 7, 12, 16, 28 }, 10), Tuple.Create("DualSense, Bluetooth", 5, rep(0x31, 78, new[] { 2, 3, 4, 5 }), 9, 6, new[] { 1, 8, 13, 17 }, 11), Tuple.Create("DualSense, simple Bluetooth", 5, rep(1, 78, new[] { 1, 2, 3, 4 }), 5, 8, new[] { 12, 30 }, 7) };
        foreach (var k in kinds)
        {
            Func<Action<byte[]>, bool> moved = delegate(Action<byte[]> f) { var r = (byte[])k.Item3.Clone(); f(r); return SonyPads.Moved(SonyPads.Decode(k.Item2, r), SonyPads.Decode(k.Item2, k.Item3)); };
            int stick = Array.IndexOf(k.Item3, (byte)128); bool ok = !moved(delegate { }) && !moved(delegate(byte[] r) { foreach (int i in k.Item6) r[i] ^= 0xFF; r[k.Item7] ^= 0xFC; }) && !moved(delegate(byte[] r) { r[stick] += 9; });
            Check(k.Item1 + ": lying on the table is not a person", ok); Check(k.Item1 + ": button, stick and trigger are", moved(delegate(byte[] r) { r[k.Item4] ^= 0x20; }) && moved(delegate(byte[] r) { r[stick] = 220; }) && moved(delegate(byte[] r) { r[k.Item5] = 200; }));
        }
        Check("other devices are ignored", SonyPads.KindOf(0x045E, 0x0B12) == 0 && SonyPads.KindOf(0x054C, 0x0CE6) == 5 && SonyPads.Decode(4, new byte[3]) == null && SonyPads.Decode(4, rep(0x99, 64, new int[0])) == null);
        using (var sp = new SonyPads()) Check("Windows lets the app listen to controllers and stop again", sp.Listen(true) && sp.Listening && sp.Listen(false) && !sp.Listening);

        // ----- does the picture fit -----
        Func<int, int, int, string, bool, string, Signal> sig = delegate(int sw1, int sh1, int hz, string native, bool hdmi, string rates) { var nv = native.Split('x').Select(int.Parse).ToArray(); var g = new Signal { Now = new Mode(sw1, sh1, hz), Native = new Size(nv[0], nv[1]), Hdmi = hdmi }; foreach (var o in rates.Split(' ')) { var q2 = o.Split('x', '@').Select(int.Parse).ToArray(); g.Offered.Add(new Mode(q2[0], q2[1], q2[2])); } return g; };
        Func<Signal, string> bst = delegate(Signal g) { var o = g.Best(); return o.W + "x" + o.H + "@" + o.Hz; };
        string tv = "4096x2160@120 4096x2160@144 3840x2160@60 3840x2160@119 3840x2160@120 3840x2160@144 1920x1080@60 1920x1080@120", mon = "2560x1440@60 2560x1440@120 2560x1440@240 1920x1080@60 1920x1080@240", mon144 = "2560x1440@60 2560x1440@120 2560x1440@144";
        Check("TV at 1080p 60: full 4K at 120 is better", bst(sig(1920, 1080, 60, "3840x2160", true, tv)) == "3840x2160@120"); Check("TV already right: nothing to change", bst(sig(3840, 2160, 120, "3840x2160", true, tv)) == "3840x2160@120");
        Check("TV at 144 stays at 144, that is your choice", bst(sig(3840, 2160, 144, "3840x2160", true, tv)) == "3840x2160@144"); Check("TV at the too wide 4096 size is corrected", bst(sig(4096, 2160, 120, "3840x2160", true, tv)) == "3840x2160@120");
        Check("119.88 counts as 120", bst(sig(3840, 2160, 119, "3840x2160", true, tv)) == "3840x2160@119"); Check("240 Hz monitor left at 60: 240", bst(sig(2560, 1440, 60, "2560x1440", false, mon)) == "2560x1440@240");
        Check("144 Hz monitor on DisplayPort: 144", bst(sig(2560, 1440, 60, "2560x1440", false, mon144)) == "2560x1440@144"); Check("a turned screen stays turned", bst(sig(1080, 1920, 60, "2560x1440", false, "1440x2560@60 1440x2560@165 1080x1920@60")) == "1440x2560@165");
        Check("best size not on offer: hands off", bst(sig(1920, 1080, 60, "5120x2880", false, mon)) == "1920x1080@60"); Check("screen does not say its size: only the speed", bst(sig(1920, 1080, 60, "0x0", false, mon)) == "1920x1080@240");
        foreach (var sc in System.Windows.Forms.Screen.AllScreens) { var g = Signal.Read(sc.DeviceName); Console.WriteLine("      this screen: now " + g.Now.ToString().Replace("×", "x") + ", own size " + g.Native + ", HDMI " + g.Hdmi + ", maker " + g.Maker + ", best " + bst(g) + ", " + g.Offered.Count + " modes"); if (g.Maker == "MSH" || g.Maker == "@@@") { Console.WriteLine("      a virtual screen or Remote Desktop: its modes are not checked"); continue; } Check("Windows describes this screen, and would accept another size (only asked, not done)", g.Native.Width > 0 && g.Maker.Length == 3 && g.Set(new Mode(1920, 1080, 60), 2) && !g.Set(new Mode(1234, 567, 60), 2)); }

        // ----- settings and undo -----
        const string root = @"Software\OLEDRestTest\"; string themes = root + @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", desk = root + @"Control Panel\Desktop", cols = root + @"Control Panel\Colors";
        string box = Path.Combine(Path.GetTempPath(), "pk-test-" + Guid.NewGuid().ToString("N")), file = Path.Combine(box, "home", "OLEDRest.undo.ini"); Directory.CreateDirectory(box);
        Func<string, string, object> get = delegate(string k, string n) { using (var r = Registry.CurrentUser.OpenSubKey(k)) return r == null ? null : r.GetValue(n); };
        try
        {
            using (var k = Registry.CurrentUser.CreateSubKey(themes)) k.SetValue("AppsUseLightTheme", 1, RegistryValueKind.DWord);     // SystemUsesLightTheme is missing on purpose
            using (var k = Registry.CurrentUser.CreateSubKey(desk)) k.SetValue("WallPaper", @"C:\Pictures\my = photo ü.png");
            using (var k = Registry.CurrentUser.CreateSubKey(cols)) k.SetValue("Background", "10 20 30");
            var s = new PcSettings(file, root, false) { WindowsCopy = "" }; Check("nothing to undo at first", !s.CanUndo);
            s.Apply(true, 2, true, true, true);
            Check("settings applied", (int)get(themes, "AppsUseLightTheme") == 0 && (int)get(themes, "SystemUsesLightTheme") == 0 && (string)get(desk, "WallPaper") == "" && (string)get(cols, "Background") == "0 0 0" && s.GetScreenOff() == 120);
            s.Apply(true, 5, true, true, true);     // a second press must not overwrite the saved originals
            s = new PcSettings(file, root, false); Check("undo survives a restart", s.CanUndo); s.Undo();
            Check("old values are back", (int)get(themes, "AppsUseLightTheme") == 1 && (string)get(desk, "WallPaper") == @"C:\Pictures\my = photo ü.png" && (string)get(cols, "Background") == "10 20 30" && s.GetScreenOff() == 1800);
            Check("values that did not exist are removed again", get(themes, "SystemUsesLightTheme") == null && !s.CanUndo);

            // ----- the person changes things between Apply and Undo -----
            Action<string, string, object> put1 = delegate(string k, string n, object v) { using (var r = Registry.CurrentUser.CreateSubKey(k)) r.SetValue(n, v); }; string wa = Path.Combine(box, "wa.png"), wb = Path.Combine(box, "wb.png"); File.WriteAllText(wa, "a"); File.WriteAllText(wb, "b");
            s = new PcSettings(file, root, false) { WindowsCopy = "" }; put1(desk, "WallPaper", wa); put1(themes, "AppsUseLightTheme", 1); s.Apply(true, 2, true, true, true);
            put1(desk, "WallPaper", wb); s.Apply(true, 2, true, true, true); s = new PcSettings(file, root, false) { WindowsCopy = "", TestPlan = s.TestPlan }; s.Undo(); Check("a new background chosen between two Applies is the one that comes back", (string)get(desk, "WallPaper") == wb);
            s = new PcSettings(file, root, false) { WindowsCopy = "" }; put1(desk, "WallPaper", wa); s.Apply(true, 2, true, true, true); put1(desk, "WallPaper", wb); put1(themes, "AppsUseLightTheme", 1); s.TestOff[s.TestPlan] = 600; s.Undo();
            Check("Undo leaves alone what was changed by hand since", (string)get(desk, "WallPaper") == wb && (int)get(themes, "AppsUseLightTheme") == 1 && s.GetScreenOff() == 600 && !s.CanUndo && Directory.GetFiles(Path.Combine(box, "home"), "OLEDRest.background*").Length == 0);
            var planA = Guid.NewGuid(); var planB = Guid.NewGuid(); s = new PcSettings(file, root, false) { TestPlan = planA }; s.TestOff[planA] = 900; s.TestOff[planB] = 1200; s.Apply(true, 2, false, false, false); s.TestPlan = planB; s.Undo(); Check("another power plan is on: the first one gets its time back, this one keeps its own", s.TestOff[planA] == 900 && s.TestOff[planB] == 1200);
            s.TestPlan = planA; s.Apply(true, 2, false, false, false); s.TestPlan = planB; s.Apply(true, 3, false, false, false); Check("Apply with another plan", s.TestOff[planA] == 900 && s.TestOff[planB] == 180); s.Undo(); Check("and Undo after that", s.TestOff[planA] == 900 && s.TestOff[planB] == 1200 && !s.CanUndo);

            // ----- the power plan of an undo file from version 1.0.0, which did not note it -----
            File.WriteAllLines(file, new[] { "screenoff=900" }); s = new PcSettings(file, root, false) { TestPlan = planA }; s.TestOff[planA] = 120; s.TestOff[planB] = 1200; s.Apply(true, 2, false, false, false); s.TestPlan = planB; s.Undo(); Check("Apply again over an undo file from 1.0.0, then another power plan: the first one still gets its time back", s.TestOff[planA] == 900 && s.TestOff[planB] == 1200 && !s.CanUndo);

            // ----- Windows refuses one step, for example because of a company rule -----
            s = new PcSettings(file, root, false) { WindowsCopy = "", TestRefuse = true }; put1(desk, "WallPaper", wa); string said = ""; try { s.Apply(true, 2, true, true, true); } catch (Exception e) { said = e.Message; }
            Check("one refused step: the others are applied, and it is said", said == "refused" && (string)get(desk, "WallPaper") == "" && (int)get(themes, "AppsUseLightTheme") == 0 && s.CanUndo);
            said = ""; try { s.Undo(); } catch (Exception e) { said = e.Message; } Check("Undo then brings all of it back without a complaint", said == "" && (string)get(desk, "WallPaper") == wa && (int)get(themes, "AppsUseLightTheme") == 1 && !s.CanUndo);
            s.TestRefuse = false; s.Apply(true, 2, true, true, true); s.TestRefuse = true; try { s.Undo(); } catch (Exception e) { said = e.Message; } bool rest = (string)get(desk, "WallPaper") == wa && s.CanUndo; s.TestRefuse = false; s.Undo(); Check("refused during Undo: the rest is back, and the open step can be tried again", said == "refused" && rest && s.GetScreenOff() == 1800 && !s.CanUndo);

            // ----- an undo file written by version 1.0.0 -----
            File.WriteAllLines(file, new[] { "screenoff=1500", "taskbar=2", Cut(root, themes) + "|AppsUseLightTheme=d:1", Cut(root, desk) + "|WallPaper=s:" + wa, Cut(root, cols) + "|Background=s:1 2 3", "picture0=" + wa }); s = new PcSettings(file, root, false) { WindowsCopy = "" }; put1(desk, "WallPaper", ""); put1(cols, "Background", "0 0 0"); put1(themes, "AppsUseLightTheme", 0); s.Undo();
            Check("an undo file from version 1.0.0 still works", (string)get(desk, "WallPaper") == wa && (string)get(cols, "Background") == "1 2 3" && (int)get(themes, "AppsUseLightTheme") == 1 && s.GetScreenOff() == 1500 && !s.CanUndo);
            Check("screen-off time can be read from Windows: " + new PcSettings(file, "", true).GetScreenOff() + " s", new PcSettings(file, "", true).GetScreenOff() < 1000000);

            // ----- the desktop background comes back, also when the picture was moved -----
            string photo = Path.Combine(box, "photo.png"), photo2 = Path.Combine(box, "second = two.jpg"), copy = Path.Combine(box, "home", "OLEDRest.background0.png"); Action<string> wall = delegate(string p) { using (var k = Registry.CurrentUser.CreateSubKey(desk)) k.SetValue("WallPaper", p); };
            File.WriteAllText(photo, "one"); File.WriteAllText(photo2, "two"); wall(photo); s = new PcSettings(file, root, false); s.Apply(false, 2, false, true, false); Check("a copy of the picture is kept", File.ReadAllText(copy) == "one");
            s.Undo(); Check("picture still there: it is used again, and the copy is gone", (string)get(desk, "WallPaper") == photo && !File.Exists(copy));
            s.Apply(false, 2, false, true, false); File.Delete(photo); s = new PcSettings(file, root, false); s.Undo(); Check("picture was moved: the copy is used and stays", (string)get(desk, "WallPaper") == copy && File.ReadAllText(copy) == "one");
            s.Apply(false, 2, false, true, false); s.Undo(); Check("again, starting from our copy: it is not lost", (string)get(desk, "WallPaper") == copy && File.ReadAllText(copy) == "one");
            string winCopy = Path.Combine(box, "TranscodedWallpaper"); File.WriteAllText(winCopy, "windows"); wall(photo); File.Delete(copy); s = new PcSettings(file, root, false) { WindowsCopy = winCopy }; s.Apply(false, 2, false, true, false); s.Undo();
            Check("picture was gone before: the copy Windows keeps is used", (string)get(desk, "WallPaper") == copy && File.ReadAllText(copy) == "windows");
            File.WriteAllText(photo, "one"); wall(photo); var two = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(@"\\?\DISPLAY#A=1", photo), new KeyValuePair<string, string>(@"\\?\DISPLAY#B", photo2) }; var put = new List<string>();
            s = new PcSettings(file, root, false) { Pictures = delegate { return two; } }; s.Apply(false, 2, false, true, false); File.Delete(photo2);
            s = new PcSettings(file, root, false) { PutPicture = delegate(string id, string p) { put.Add(id + ">" + p); } }; s.Undo();
            Check("two screens, two pictures: each gets its own back", put.Count == 2 && put[0] == two[0].Key + ">" + photo && put[1] == two[1].Key + ">" + Path.Combine(box, "home", "OLEDRest.background1.jpg") && !s.CanUndo);
            s = new PcSettings(file, root, false) { WindowsCopy = "" }; s.Apply(false, 2, false, true, false); put.Clear(); var other = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("A", Path.Combine(box, "new.png")) }; s.Pictures = delegate { return other; }; s.PutPicture = delegate(string id, string p) { put.Add(id); }; s.Undo(); Check("a new picture on one of two screens is the person's choice: left alone", (string)get(desk, "WallPaper") == "" && put.Count == 0 && !s.CanUndo); wall(photo); using (var k = Registry.CurrentUser.CreateSubKey(cols)) k.SetValue("Background", "10 20 30");
            // Only a part of the background was changed since Apply
            s = new PcSettings(file, root, false) { WindowsCopy = "" }; s.Apply(false, 2, false, true, false); using (var k = Registry.CurrentUser.CreateSubKey(cols)) k.SetValue("Background", "90 90 90"); s.Undo(); Check("another colour instead of black: Undo still brings the picture back", (string)get(desk, "WallPaper") == photo && (string)get(cols, "Background") == "90 90 90" && !s.Chosen && !s.CanUndo);
            using (var k = Registry.CurrentUser.CreateSubKey(cols)) k.SetValue("Background", "10 20 30"); string fresh = Path.Combine(box, "new.png"); File.WriteAllText(fresh, "new"); File.WriteAllText(photo2, "two"); var mix = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("A", ""), new KeyValuePair<string, string>("B", fresh) }; var pics = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("A", photo2), new KeyValuePair<string, string>("B", photo) }; var black = pics.Select(q2 => new KeyValuePair<string, string>(q2.Key, "")).ToList();
            s = new PcSettings(file, root, false) { WindowsCopy = "", Pictures = delegate { return pics; } }; s.Apply(false, 2, false, true, false); put.Clear(); s.Pictures = delegate { return mix; }; s.PutPicture = delegate(string id, string p) { put.Add(id + ">" + p); }; s.Undo();
            Check("a new picture on screen 2 only: it stays, and screen 1 gets its old one back", string.Join(" ", put) == "A>" + photo2 && s.Chosen && !s.CanUndo); wall(photo);
            s = new PcSettings(file, root, false) { WindowsCopy = "", Pictures = delegate { return pics; } }; s.Apply(false, 2, false, true, false); s.Pictures = delegate { return mix; }; s.Apply(false, 2, false, true, false); s.Pictures = delegate { return black; }; put.Clear(); s.PutPicture = delegate(string id, string p) { put.Add(id + ">" + p); }; s.Undo();
            Check("the same, but Apply is pressed again before Undo: both screens are right", string.Join(" ", put) == "A>" + photo2 + " B>" + fresh && !s.CanUndo); wall(photo);
            s = new PcSettings(file, root, false) { WindowsCopy = "", Pictures = delegate { return two.Take(1).ToList(); } }; s.Apply(false, 2, false, true, false); s.Undo(); Check("Windows still names the old picture after Apply: Undo works all the same", (string)get(desk, "WallPaper") == photo && !s.CanUndo);
            s = new PcSettings(file, root, false) { Changing = delegate { return "slideshow"; } }; s.Apply(false, 2, true, true, false); Check("a slideshow is left alone, the rest is applied", (string)get(desk, "WallPaper") == photo && (int)get(themes, "AppsUseLightTheme") == 0 && s.LeftAlone == "slideshow"); s.Undo(); Check("and Undo does not touch it", (string)get(desk, "WallPaper") == photo);
            Console.WriteLine("      this PC: " + Backdrop.Pictures().Count + " connected screen(s), background that changes by itself: " + (Backdrop.Changing().Length == 0 ? "no" : Backdrop.Changing())); Check("Windows tells the background of every connected screen", Backdrop.Pictures().Count == System.Windows.Forms.Screen.AllScreens.Length);

            // ----- any order of things a person can do -----
            string wrong = ""; int undone = 0; for (int seed = 1; seed <= 1500 && wrong.Length == 0; seed++) wrong = AnyOrder(seed, Path.Combine(box, "order"), root, ref undone);
            Check("1500 random orders of Apply, new and old pictures, other colour, moved and read-only files, unplugged screen, restart, Undo: after each of " + undone + " Undos every screen has the right picture" + wrong, wrong.Length == 0 && undone > 1000); Clear(Path.Combine(box, "order"));

            // ----- the app's own folder -----
            string zipHome = Path.Combine(box, "zip"), storeHome = Path.Combine(box, "store"); Directory.CreateDirectory(zipHome); Directory.CreateDirectory(storeHome); foreach (var n in new[] { "OLEDRest.settings.ini", "OLEDRest.undo.ini", "OLEDRest.background0.png", "other.txt" }) File.WriteAllText(Path.Combine(zipHome, n), "old");
            Home.Bring(zipHome, storeHome); Check("from the zip to the Store version: settings, list and Undo come along", Directory.GetFiles(storeHome).Length == 3 && File.Exists(Path.Combine(zipHome, "OLEDRest.undo.ini"))); File.WriteAllText(Path.Combine(storeHome, "OLEDRest.settings.ini"), "new"); Home.Bring(zipHome, storeHome); Home.Bring(Path.Combine(box, "nothing"), storeHome); Check("only once", File.ReadAllText(Path.Combine(storeHome, "OLEDRest.settings.ini")) == "new");
            string local = Path.Combine(box, "local"), beside = Path.Combine(box, "app"), home = Home.Folder(local, beside); Check("settings live in the person's own folder", !Store.On && home == Path.Combine(local, "OLEDRest") && Directory.Exists(home));
            File.WriteAllText(Path.Combine(box, "blocked"), ""); Check("no own folder possible: next to the app", Home.Folder(Path.Combine(box, "blocked"), beside) == beside && Home.Folder("", beside) == beside);
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(@"Software\OLEDRestTest", false); Directory.Delete(box, true); }
        Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
    }
}
