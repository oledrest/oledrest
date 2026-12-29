// Draws the pictures for the GitHub page and the Store. The game is made up, but what gets dark is decided by the app's own detection.
// Pictures <empty folder for settings> <output folder>
using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.IO; using System.Linq; using System.Reflection; using System.Runtime.InteropServices; using System.Windows.Forms;
using OLEDRest;
static class Pictures
{
    const int W = 1920, H = 1080; static readonly Color Green = Color.FromArgb(62, 178, 148), White = Color.FromArgb(232, 236, 242), Soft = Color.FromArgb(150, 158, 172);
    static Font F(string name, float px) { return new Font(name, px, GraphicsUnit.Pixel); }
    static void Fine(Graphics g) { g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; }

    // ----- a made-up game at night: the land moves, the numbers and bars stay -----
    static Bitmap Game(int step)
    {
        var b = new Bitmap(W, H, PixelFormat.Format32bppRgb); using (var g = Graphics.FromImage(b))
        {
            Fine(g); using (var sky = new LinearGradientBrush(new Rectangle(0, 0, W, H), Color.FromArgb(12, 18, 44), Color.FromArgb(96, 60, 92), 90)) g.FillRectangle(sky, 0, 0, W, H);
            var r = new Random(5); for (int i = 0; i < 120; i++) { int x = (r.Next(W * 2) + step * 23) % (W + 40), y = r.Next(H / 2); using (var s = new SolidBrush(Color.FromArgb(r.Next(60, 200), 210, 220, 255))) g.FillEllipse(s, x, y, 3, 3); }
            for (int k = 0; k < 4; k++)
            {
                var p = new List<PointF> { new PointF(0, H) }; double far = step * (17 + 31 * k), top = 470 + k * 130;
                for (int x = 0; x <= W; x += 8) p.Add(new PointF(x, (float)(top + 90 * Math.Sin((x + far) / (260.0 - k * 40)) + 36 * Math.Sin((x + far) / 71.0 + k * 2) + 9 * Math.Sin((x + far) / 17.0))));
                p.Add(new PointF(W, H)); using (var s = new SolidBrush(Color.FromArgb(54 - k * 12, 48 - k * 9, 82 - k * 15))) g.FillPolygon(s, p.ToArray());
            }
            for (int i = 0; i < 9; i++) { int x = (int)((i * 430 + 4000 - step * 97) % 3870 + 3870) % 3870 - 60; using (var s = new SolidBrush(Color.FromArgb(255, 188, 92))) g.FillRectangle(s, x, 900 + i % 3 * 40, 26, 12); }
            // what never moves
            using (var s = new SolidBrush(Color.FromArgb(236, 240, 246))) using (var red = new SolidBrush(Color.FromArgb(236, 72, 72))) using (var blue = new SolidBrush(Color.FromArgb(76, 160, 250))) using (var back = new SolidBrush(Color.FromArgb(18, 20, 28)))
            using (var big = F("Segoe UI Semibold", 54)) using (var mid = F("Segoe UI Semibold", 34)) using (var pen = new Pen(s, 7))
            {
                g.FillRectangle(back, 70, 948, 520, 34); g.FillRectangle(red, 74, 952, 430, 26); g.FillRectangle(back, 70, 996, 520, 24); g.FillRectangle(blue, 74, 1000, 330, 16); g.DrawString("83", big, s, 600, 930);
                g.DrawString("30 / 120", big, s, 1610, 940); g.DrawString("SCORE  12 480", mid, s, 70, 52); g.DrawString("ROUND 3", mid, s, 878, 52);
                g.FillEllipse(back, 1590, 50, 260, 260); g.DrawEllipse(pen, 1590, 50, 260, 260); g.FillPolygon(s, new[] { new Point(1720, 158), new Point(1738, 200), new Point(1720, 190), new Point(1702, 200) });
                using (var dot = new SolidBrush(Color.FromArgb(255, 188, 92))) { g.FillEllipse(dot, 1650, 120, 18, 18); g.FillEllipse(dot, 1778, 232, 18, 18); }
            }
        }
        return b;
    }
    static byte[] Small(Bitmap b, int w, int h)
    {
        using (var s = new Bitmap(w, h, PixelFormat.Format32bppRgb)) using (var g = Graphics.FromImage(s))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(b, new Rectangle(0, 0, w, h)); var l = s.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            var o = new byte[w * h * 4]; Marshal.Copy(l.Scan0, o, 0, o.Length); s.UnlockBits(l); return o;
        }
    }
    static Bitmap Dimmed(Bitmap pic, List<Zone> zones, int w, double strength)
    {
        var o = new Bitmap(pic); using (var g = Graphics.FromImage(o)) foreach (var z in zones)
        {
            int k = W / w; var at = new Rectangle(z.Cells.X * k, z.Cells.Y * k, z.Cells.Width * k, z.Cells.Height * k);
            using (var m = (Bitmap)typeof(DimPatch).GetMethod("Draw", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { z, at.Size, strength })) g.DrawImage(m, at);
        }
        return o;
    }

    // ----- pages -----
    static Bitmap Page(string title, string text, Action<Graphics> draw)
    {
        var b = new Bitmap(W, H, PixelFormat.Format24bppRgb); using (var g = Graphics.FromImage(b)) using (var t = F("Segoe UI Semibold", 58)) using (var s = F("Segoe UI", 30)) using (var a = new SolidBrush(White)) using (var c = new SolidBrush(Soft))
        {
            Fine(g); g.Clear(Color.FromArgb(9, 10, 13)); Look.Logo(g, new RectangleF(80, 62, 76, 76), Green, true); g.DrawString(title, t, a, 176, 48); g.DrawString(text, s, c, 182, 122); draw(g);
        }
        return b;
    }
    static void Label(Graphics g, string s, float x, float y, float w) { using (var f = F("Segoe UI Semibold", 30)) using (var b = new SolidBrush(White)) using (var m = new StringFormat { Alignment = StringAlignment.Center }) g.DrawString(s, f, b, new RectangleF(x, y, w, 50), m); }
    static void Frame(Graphics g, RectangleF r) { using (var p = new Pen(Look.Line, 2)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height); }
    static Bitmap Inside(Form f) { using (var b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); var c = f.PointToScreen(Point.Empty); return b.Clone(new Rectangle(c.X - f.Left, c.Y - f.Top, f.ClientSize.Width, f.ClientSize.Height), PixelFormat.Format24bppRgb); } }
    static T Get<T>(object o, string n) { return (T)o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o); }
    static void Pump(int ms) { var c = Stopwatch.StartNew(); while (c.ElapsedMilliseconds < ms) { Application.DoEvents(); System.Threading.Thread.Sleep(5); } }

    [STAThread] static int Main(string[] a)
    {
        Application.EnableVisualStyles(); Directory.CreateDirectory(a[0]); Directory.CreateDirectory(a[1]); Action<Bitmap, string> save = (b, n) => b.Save(Path.Combine(a[1], n), ImageFormat.Png);

        const int w = 480, h = 270; var d = new Detector(w, h); var zones = new List<Zone>(); Bitmap pic = null;
        for (int i = 0; i <= 45; i++) { if (pic != null) pic.Dispose(); pic = Game(i); d.Add(Small(pic, w, h), i == 0 ? 0 : 10); var gone = new List<Zone>(); var fresh = Engine.Choose(d, zones, true, z => true, gone); foreach (var z in gone) zones.Remove(z); zones.AddRange(fresh); }
        Console.WriteLine(zones.Count + " patches: " + string.Join("  ", zones.Select(z => (z.Text ? "text " : "logo ") + z.Cells.X * 4 + "," + z.Cells.Y * 4 + " " + z.Cells.Width * 4 + "x" + z.Cells.Height * 4).ToArray()));

        using (var strong = Dimmed(pic, zones, w, 0.45)) using (var normal = Dimmed(pic, zones, w, 0.30)) using (var light = Dimmed(pic, zones, w, 0.20))
        {
            RectangleF l = new RectangleF(80, 260, 860, 484), r = new RectangleF(980, 260, 860, 484);
            Action<Graphics> two = g => { g.DrawImage(pic, l); g.DrawImage(strong, r); Frame(g, l); Frame(g, r); Label(g, "Without", l.X, 760, l.Width); Label(g, "With OLEDRest (Strong)", r.X, 760, r.Width); };
            using (var p = Page("Only what stands still gets darker", "Logos and bars after 3 minutes, text after 5. The moving picture stays as it is.", g => { two(g); using (var f = F("Segoe UI", 28)) using (var c = new SolidBrush(Soft)) g.DrawString("Something moves, or you point at it with the mouse: it is bright again.\nDimming in games is off until you turn it on.", f, c, 80, 880); })) save(p, "store-2-before-after.png");
            using (var p = new Bitmap(1800, 580)) using (var g = Graphics.FromImage(p)) { Fine(g); g.Clear(Color.FromArgb(9, 10, 13)); g.TranslateTransform(-60, -240); two(g); save(p, "before-after.png"); }
            using (var p = Page("You choose how dark", "A change shows right away.", g =>
            {
                var all = new[] { pic, light, normal, strong }; var names = new[] { "Off", "Light: 20% darker", "Normal: 30% darker", "Strong: 45% darker" };
                for (int i = 0; i < 4; i++) { float x = 80 + i % 2 * 900, y = 220 + i / 2 * 400; var at = new RectangleF(x, y, 860, 320); g.DrawImage(all[i], at, new RectangleF(40, 820, 700, 260), GraphicsUnit.Pixel); Frame(g, at); Label(g, names[i], x, y + 326, 860); }
            })) save(p, "store-3-levels.png");
        }

        File.WriteAllText(Path.Combine(a[0], "OLEDRest.settings.ini"), "onMinutes=47\r\nlastSeen=" + DateTime.UtcNow.ToString("o") + "\r\n");
        var f2 = new MainForm(a[0], false) { StartPosition = FormStartPosition.Manual, Location = new Point(-9000, 0), ShowInTaskbar = false }; f2.Show(); f2.Location = new Point(-9000, 0); Pump(2500); typeof(MainForm).GetMethod("ShowBoot", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(f2, new object[] { false });     // off, as on a new PC
        Console.WriteLine("window says: " + Get<Label>(f2, "status").Text + " / " + Get<Label>(f2, "detail").Text);
        using (var win = Inside(f2))
        {
            save(win, "window.png"); float s = 820f / win.Height; var at = new RectangleF((W - win.Width * s) / 2, 200, win.Width * s, 820);
            using (var p = Page("Protection for your OLED screen", "One small window. Everything works by itself.", g => { g.DrawImage(win, at); Frame(g, at); })) save(p, "store-1-window.png");
        }
        f2.QuitForTest();
        using (var i = new Bitmap(300, 300)) using (var g = Graphics.FromImage(i)) { Look.Logo(g, new RectangleF(0, 0, 300, 300), Green, true); save(i, "store-icon-300.png"); }
        pic.Dispose(); return 0;
    }
}
