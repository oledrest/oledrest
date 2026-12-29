// Starts the real app without its window, asks it the way Windows does before a shutdown, and looks at very small windows. Shows three small dark windows for a moment.
using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.IO; using System.Linq; using System.Reflection; using System.Runtime.InteropServices; using System.Threading; using System.Windows.Forms; using OLEDRest;
static class StartTest
{
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadKeyboardLayout(string id, uint flags);
    [DllImport("user32.dll")] static extern bool UnloadKeyboardLayout(IntPtr l);
    /// StartTest keyboards: loads other keyboards for a moment. Meant for a test machine, so that nobody finds a new keyboard in their Windows.
    static int Keyboards()
    {
        foreach (var k in new[] { "0000040e Hungarian yes", "00000405 Czech yes", "0000041b Slovak yes", "0000041a Croatian yes", "00000409 US no", "00000809 British no", "00000407 German no", "0000040c French no", "0000040a Spanish no" })
        {
            var p = k.Split(' '); var l = LoadKeyboardLayout(p[0], 0x80); bool needs = Native.TypesWithAltGr((uint)Keys.B, l); Check(p[1] + " keyboard (" + l.ToString("x") + "): Ctrl+Alt+B " + (needs ? "types a sign, so the shortcut stays off" : "is free"), l != IntPtr.Zero && needs == (p[2] == "yes")); UnloadKeyboardLayout(l);
        }
        Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
    }
    static int bad; static void Check(string w, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + w); if (!ok) bad++; }
    static void Wait(double s) { var c = Stopwatch.StartNew(); while (c.Elapsed.TotalSeconds < s) { Application.DoEvents(); Thread.Sleep(5); } }
    static object Of(object o, string name) { return o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o); }
    [STAThread] static int Main(string[] a)
    {
        if (a.Length > 0 && a[0] == "keyboards") return Keyboards();
        string dir = Path.Combine(Path.GetTempPath(), "pk-start-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        try
        {
            var f = new MainForm(dir, true); var h = f.Handle; var e = (Engine)Of(f, "engine"); var tray = (NotifyIcon)Of(f, "tray"); var th = (Thread)Of(e, "thread"); bool closed = false; f.FormClosed += delegate { closed = true; }; Wait(2);
            Check("the app runs: " + e.Watches.Count + " screen(s)", th.IsAlive && tray.Visible && e.Watches.Count == Screen.AllScreens.Length);
            Check("Windows asks to shut down: the app agrees", SendMessage(h, 0x11, IntPtr.Zero, IntPtr.Zero) != IntPtr.Zero); SendMessage(h, 0x16, IntPtr.Zero, IntPtr.Zero); Wait(1);
            Check("the person cancels the shutdown: the app is still at work", !closed && th.IsAlive && tray.Visible && !f.IsDisposed);
            SendMessage(h, 0x11, IntPtr.Zero, IntPtr.Zero); SendMessage(h, 0x16, new IntPtr(1), IntPtr.Zero); Wait(1); Check("a real shutdown: everything is closed", closed && !th.IsAlive && f.IsDisposed);
        }
        finally { try { Directory.Delete(dir, true); } catch (Exception) { } }

        // The black screen goes away with a click even when nothing else works, but not with the second half of a double click.
        using (var black = new BlackScreen(new Rectangle(Screen.PrimaryScreen.Bounds.X + 40, Screen.PrimaryScreen.Bounds.Y + 40, 120, 80)))
        {
            black.Show(); Wait(0.3); SendMessage(black.Handle, 0x201, new IntPtr(1), IntPtr.Zero); bool kept = black.Visible; SendMessage(black.Handle, 0x202, IntPtr.Zero, IntPtr.Zero); Wait(2.2);
            SendMessage(black.Handle, 0x201, new IntPtr(1), IntPtr.Zero); Check("the black screen: a double click keeps it, a later click takes it away", kept && !black.Visible);
        }

        // A mini player on the leave-alone list that lies between the points the app looks at.
        var b = Screen.PrimaryScreen.Bounds; int cw = b.Width / 16, ch = b.Height / 9; string me = Path.GetFileNameWithoutExtension(Application.ExecutablePath).ToLowerInvariant();
        Func<Rectangle, Form> show = delegate(Rectangle r) { var w = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = r, BackColor = Color.FromArgb(20, 20, 24), TopMost = true, ShowInTaskbar = false }; w.Show(); w.Bounds = r; Wait(0.4); return w; };
        Func<List<Rectangle>> left = delegate { return Scene.Scan(new[] { b }, new HashSet<string> { me }, delegate { return false; }).Screens[0].LeaveAreas; };
        var spot = new Rectangle(b.X + 3 * cw + 4, b.Y + 3 * ch + 4, Math.Max(44, cw / 2 - 8), Math.Max(24, ch / 2 - 8));
        using (var small = show(spot)) { Check("a small window on the list is noticed", left().Contains(spot)); using (var big = show(new Rectangle(b.X + 2 * cw, b.Y + 2 * ch, 3 * cw, 3 * ch))) Check("hidden under another window it does not count", !left().Contains(spot)); }

        Check("Ctrl+Alt+B types nothing with a keyboard that has no sign there", !Native.TypesWithAltGr((uint)Keys.B, new IntPtr(0x04090409)));
        Console.WriteLine("      keyboards on this PC: Ctrl+Alt+B is " + (Native.TypesWithAltGr((uint)Keys.B) ? "needed for a sign" : "free")); Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
    }
}
