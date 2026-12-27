// The dimming levels: opens the real window outside the screen, chooses every level in its menu and measures how dark a patch really gets on a small white test window.
// LevelTest <empty folder> <picture.png> [file for the results, for a test without a console, such as inside the Store package]
using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.IO; using System.Linq; using System.Reflection; using System.Runtime.InteropServices; using System.Windows.Forms;
using OLEDRest;
static class LevelTest
{
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, int a);
    static int bad; static void Check(bool ok, string s) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + s); if (!ok) bad++; }
    static T Get<T>(object o, string n) { return (T)o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o); }
    static void Pump(int ms) { var c = Stopwatch.StartNew(); while (c.ElapsedMilliseconds < ms) { Application.DoEvents(); System.Threading.Thread.Sleep(5); } }
    static int Bright(Rectangle r) { using (var b = new Bitmap(8, 8)) using (var g = Graphics.FromImage(b)) { g.CopyFromScreen(r.X + r.Width / 2 - 4, r.Y + r.Height / 2 - 4, 0, 0, b.Size); int s = 0; for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) s += b.GetPixel(x, y).G; return s / 64; } }

    [STAThread] static int Main(string[] a)
    {
        if (a.Length < 3) return Test(a);
        using (var o = new StreamWriter(a[2] + ".tmp")) { Console.SetOut(o); try { bad = Test(a); } catch (Exception e) { o.WriteLine(e); bad = 1; } } File.Move(a[2] + ".tmp", a[2]); return bad;
    }
    static int Test(string[] a)
    {
        Application.EnableVisualStyles(); Directory.CreateDirectory(a[0]); string ini = Path.Combine(a[0], "OLEDRest.settings.ini"); File.WriteAllText(ini, "black=0\r\nremind=0\r\nversion=4\r\n");
        var f = new MainForm(a[0], false) { StartPosition = FormStartPosition.Manual, Location = new Point(-9000, 0), ShowInTaskbar = false }; f.Show(); f.Location = new Point(-9000, 0);
        var e = Get<Engine>(f, "engine"); var button = Get<Button>(f, "strength"); var menu = button.ContextMenuStrip;
        for (int i = 0; i < 100 && e.Watches.Count == 0; i++) Pump(50); Check(e.Watches.Count > 0, "the app is running");
        Check(button.Text.StartsWith("Dimming: Normal"), "new people start with Normal: " + button.Text);

        var scr = Screen.PrimaryScreen.WorkingArea; var white = new Rectangle(scr.Right - 260, scr.Top + 60, 240, 160); if (white.Contains(Cursor.Position)) white.X = scr.Left + 20;
        var w = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = white, BackColor = Color.White, TopMost = true, ShowInTaskbar = false }; w.Show(); Pump(400);
        var mask = Enumerable.Repeat(1f, 20 * 10).ToArray(); var z = new Zone { Cells = new Rectangle(0, 0, 20, 10) }; typeof(Zone).GetField("Mask").SetValue(z, mask);
        int plain = Bright(white); Check(plain > 250, "test window is white: " + plain);
        var ps = e.Watches[0].Patches; ps.FadeIn = 0.01; var p = new DimPatch(z, Rectangle.Inflate(white, -30, -30), e.Strength); SetWindowDisplayAffinity(p.Handle, 0); ps.Add(new[] { p }); Pump(900);
        int normal = Bright(white); Check(Math.Abs(normal - 255 * 0.70) < 6, "Normal gives " + normal + " of 255 (30% darker)");

        var want = new[] { 0.80, 0.70, 0.55 }; var names = new[] { "Light", "Normal", "Strong" }; ps.FadeIn = 40;       // the real slow fade: a change must not start it again
        foreach (int i in new[] { 2, 0, 1, 2, 1, 0, 2 })
        {
            var c = Stopwatch.StartNew(); menu.Items[i].PerformClick(); double took = c.Elapsed.TotalMilliseconds; Pump(120); int got = Bright(white);
            Check(Math.Abs(got - 255 * want[i]) < 6 && button.Text.StartsWith("Dimming: " + names[i]) && File.ReadAllText(ini).Contains("strength=" + i) && ps.All.Contains(p) && !p.Leaving,
                string.Format("{0}: {1} of 255, chosen in {2:0} ms, saved, same patch ({3})", names[i], got, took, menu.Items[i].Text));
        }
        menu.Show(-8000, 0); Pump(100); Check(((ToolStripMenuItem)menu.Items[2]).Checked && menu.Items.Cast<ToolStripMenuItem>().Count(m => m.Checked) == 1, "the menu shows a tick at the chosen level"); 
        using (var b = new Bitmap(menu.Width, menu.Height)) { menu.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); b.Save(a[1].Replace(".png", "-menu.png")); } menu.Close();
        // a patch that is only half faded in keeps its place in the fade
        var q = new DimPatch(z, new Rectangle(white.X + 30, white.Y + 30, 100, 100), 0.45); q.Step(20, 40, false); double before = q.Level; q.Repaint(0.2); Check(q.Level == before && Math.Abs(before - 0.5) < 0.01, "a half faded patch goes on where it was"); q.Close();
        // a whole screen full of patches
        var many = Enumerable.Range(0, 24).Select(k => new DimPatch(z, new Rectangle(-9000, 0, 600, 500), 0.3)).ToList(); var t = Stopwatch.StartNew(); foreach (var m in many) m.Repaint(0.45); Console.WriteLine("      24 large patches change in {0} ms", t.ElapsedMilliseconds); foreach (var m in many) m.Close();
        using (var b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); b.Save(a[1]); }
        w.Close(); f.QuitForTest(); f = null;

        // the choice is still there after a restart
        var g2 = new MainForm(a[0], true); var h2 = g2.Handle; Check(Get<Button>(g2, "strength").Text.StartsWith("Dimming: Strong") && Get<Engine>(g2, "engine").Strength == 0.45, "still Strong after a restart"); g2.QuitForTest();
        Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
    }
}
