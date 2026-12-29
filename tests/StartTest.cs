// Starts the real app without its window, asks it the way Windows does before a shutdown, and looks at very small windows. Shows three small dark windows for a moment.
using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.IO; using System.Linq; using System.Reflection; using System.Runtime.InteropServices; using System.Threading; using System.Windows.Forms; using OLEDRest;
static class StartTest
{
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadKeyboardLayout(string id, uint flags);
    [DllImport("user32.dll")] static extern bool UnloadKeyboardLayout(IntPtr l);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint m, uint k);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    /// StartTest keyboards: loads other keyboards for a moment. Meant for a test machine, so that nobody finds a new keyboard in their Windows.
    static int Keyboards()
    {
        foreach (var k in new[] { "0000040e Hungarian yes", "00000405 Czech yes", "0000041b Slovak yes", "0000041a Croatian yes", "00000409 US no", "00000809 British no", "00000407 German no", "0000040c French no", "0000040a Spanish no" })
        {
            var p = k.Split(' '); var l = LoadKeyboardLayout(p[0], 0x80); bool needs = Native.TypesWithAltGr((uint)Keys.B, l); Check(p[1] + " keyboard (" + l.ToString("x") + "): Ctrl+Alt+B " + (needs ? "types a sign, so the shortcut stays off" : "is free"), l != IntPtr.Zero && needs == (p[2] == "yes")); UnloadKeyboardLayout(l);
        }
        // The same while the app runs
        string dir = Path.Combine(Path.GetTempPath(), "pk-keys-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); var look = typeof(MainForm).GetMethod("Shortcut", BindingFlags.NonPublic | BindingFlags.Instance);
        bool taken = RegisterHotKey(IntPtr.Zero, 7, 0x4003, 0x42); var late = new MainForm(dir, true); var h = late.Handle; bool early = (bool)Of(late, "key"); UnregisterHotKey(IntPtr.Zero, 7); look.Invoke(late, null); Check("another program lets go of Ctrl+Alt+B: the app takes it then", taken && !early && (bool)Of(late, "key")); late.Close(); late.Dispose();
        var f = new MainForm(dir, true);
        Func<bool> on = delegate { look.Invoke(f, null); return (bool)Of(f, "key"); }; bool first = on(); var hu = LoadKeyboardLayout("0000040e", 0x80); bool with = on(); UnloadKeyboardLayout(hu); bool after = on();
        Check("a Hungarian keyboard is added and removed while the app runs: shortcut " + (first ? "on" : "off (does another program hold it?)") + ", " + (with ? "on" : "off") + ", " + (after ? "on" : "off"), first && !with && after); f.Close(); try { Directory.Delete(dir, true); } catch (Exception) { }
        Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
    }
    /// StartTest settings: Apply and Undo with the real settings of Windows. Only for GitHub's machine, which is thrown away afterwards.
    /// StartTest settings store: the same in the way of the Store version, which asks Windows instead of writing to the registry.
    static int Settings(bool store)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == null) { Console.WriteLine("Only for GitHub's test machine."); return 1; }
        string dir = Path.Combine(Path.GetTempPath(), "pk-set-" + Guid.NewGuid().ToString("N")), one = Path.Combine(dir, "one.png"), two = Path.Combine(dir, "two.png"); Directory.CreateDirectory(dir);
        foreach (var p in new[] { one, two }) using (var m = new Bitmap(640, 360)) using (var g = Graphics.FromImage(m)) { g.Clear(p == one ? Color.SteelBlue : Color.Peru); m.Save(p); }
        var s = new PcSettings(Path.Combine(dir, "OLEDRest.undo.ini"), "", true); if (store) { typeof(Store).GetField("family", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, "Test"); s = new PcSettings(Path.Combine(dir, "OLEDRest.undo.ini"), "", true); } Console.WriteLine("      asks Windows: " + Of(s, "ask")); Check("the right way is used", (bool)Of(s, "ask") == store); var bar = typeof(PcSettings).GetMethod("GetBar", BindingFlags.NonPublic | BindingFlags.Instance);
        Func<string> tone = delegate { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Colors")) return (string)k.GetValue("Background"); };
        Func<string> all = delegate { Wait(1.5); return Path.GetFileName(Backdrop.Picture()) + ", " + s.GetScreenOff() + " s, " + (PcSettings.IsDark() ? "dark" : "light") + ", taskbar " + ((int)bar.Invoke(s, null) & 1); };
        Backdrop.Everywhere(one, 0x503020); string before = all(), blue = tone(); Console.WriteLine("      before: " + before + ", colour " + blue);
        s.Apply(true, 3, !store, true, true); string set = all(); Check("Apply: " + set, set == ", 180 s, " + (store ? "light" : "dark") + ", taskbar 1");
        s.Undo(); string back = all(); Check("Undo: " + back + ", colour " + tone(), back == before && tone() == blue && !s.CanUndo && !s.Chosen);
        s.Apply(true, 3, !store, true, true); Wait(1); s.Apply(true, 4, !store, true, true); Wait(1); s.Undo(); back = all(); Check("Apply twice, then Undo: " + back, back == before && !s.CanUndo);
        s.Apply(false, 3, false, true, false); Wait(1); Backdrop.Everywhere("", 0x5a5a5a); Wait(1); s.Undo(); back = all(); Check("grey chosen after Apply, then Undo: " + back + ", colour " + tone(), back == before && !s.CanUndo);
        s.Apply(false, 3, false, true, false); Wait(1); Backdrop.Everywhere(two, 0); Wait(1); s.Undo(); back = all(); Check("a new picture chosen after Apply, then Undo: " + back + ", colour behind it " + tone(), back == before.Replace("one.png", "two.png") && tone() != "0 0 0" && s.Chosen && !s.CanUndo);
        Backdrop.Everywhere(one, 0x503020); Wait(1); s.Apply(false, 3, false, true, false); Wait(1); Backdrop.Everywhere("", 0x5a5a5a); Wait(1); s.Apply(false, 4, false, true, false); Wait(1); s.Undo(); back = all(); Check("Apply, grey, Apply again, Undo: " + back + ", colour " + tone(), back == before && tone() == "90 90 90" && !s.CanUndo);
        // How soon does Windows tell the truth, and what if a person is faster?
        Backdrop.Everywhere(one, 0x503020); Wait(1.5); before = all();
        Func<string> says = delegate { return Path.GetFileName(Backdrop.Picture()) + "/" + string.Join(",", Backdrop.Pictures().Select(p => Path.GetFileName(p.Value))); };
        foreach (var step in new[] { "Apply", "Undo", "Apply", "Undo" })
        {
            if (step == "Apply") s.Apply(false, 3, false, true, false); else s.Undo(); string now = says(), last = now; var c = Stopwatch.StartNew(); double at = 0; while (c.ElapsedMilliseconds < 2000) { string x = says(); if (x != last) { last = x; at = c.ElapsedMilliseconds; } Thread.Sleep(5); }
            Console.WriteLine("      after " + step + " Windows says \"" + now + "\"" + (at > 0 ? ", and \"" + last + "\" after " + at + " ms" : " and stays with it"));
        }
        for (int i = 0; i < 5; i++) { s.Apply(false, 3, false, true, false); s.Undo(); } back = all(); Check("Apply and Undo five times without a pause: " + back + ", colour " + tone(), back == before && tone() == blue && !s.CanUndo);
        for (int i = 0; i < 5; i++) { s.Apply(false, 3, false, true, false); s = new PcSettings(Path.Combine(dir, "OLEDRest.undo.ini"), "", true); s.Apply(false, 4, false, true, false); s.Undo(); } back = all(); Check("the same with a second Apply in between: " + back + ", colour " + tone(), back == before && tone() == blue && !s.CanUndo);
        File.SetAttributes(one, FileAttributes.ReadOnly); s.Apply(false, 3, false, true, false); File.SetAttributes(one, FileAttributes.Normal); File.Move(one, one + ".away"); Wait(1); s.Undo(); back = all(); Check("a read-only picture that was moved: " + back + " is used", back.StartsWith("OLEDRest.background0.png") && File.Exists(Backdrop.Picture()) && tone() == blue && !s.CanUndo);
        Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
    }
    static int bad; static void Check(string w, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + w); if (!ok) bad++; }
    static void Wait(double s) { var c = Stopwatch.StartNew(); while (c.Elapsed.TotalSeconds < s) { Application.DoEvents(); Thread.Sleep(5); } }
    static object Of(object o, string name) { return o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o); }
    [STAThread] static int Main(string[] a)
    {
        if (a.Length > 0 && a[0] == "keyboards") return Keyboards();
        if (a.Length > 0 && a[0] == "settings") return Settings(a.Length > 1);
        string dir = Path.Combine(Path.GetTempPath(), "pk-start-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        try
        {
            var f = new MainForm(dir, true); var h = f.Handle; var e = (Engine)Of(f, "engine"); var tray = (NotifyIcon)Of(f, "tray"); var th = (Thread)Of(e, "thread"); bool closed = false; f.FormClosed += delegate { closed = true; }; Wait(2);
            Check("the app runs: " + e.Watches.Count + " screen(s)", th.IsAlive && tray.Visible && e.Watches.Count == Screen.AllScreens.Length);
            e.BlackNow(60); Wait(2.6); var dark = e.Watches.Select(w => w.Black).ToList(); bool was = dark.Count > 0 && dark.All(d => d != null && d.Visible); if (was) SendMessage(dark[0].Handle, 0x201, new IntPtr(1), IntPtr.Zero); Wait(0.6);
            Check("a click on the black screen: gone on every screen, and the app knows it", was && !e.IsBlack);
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
