// Measures what overlays and screen sampling do to a full-screen flip-model "game" on this PC.
// It renders a moving colour, then repeats that under different conditions.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class EngineTest
{
    [StructLayout(LayoutKind.Sequential)]
    struct SCD
    {
        public uint W, H, RN, RD, Fmt, Scan, Scaling, SC, SQ, Usage, Count;
        public IntPtr Hwnd; public int Windowed; public uint Effect, Flags;
    }
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    struct FSM
    {
        [FieldOffset(0)] public uint PresentCount; [FieldOffset(4)] public uint PresentRefresh; [FieldOffset(8)] public uint SyncRefresh;
        [FieldOffset(16)] public long SyncQpc; [FieldOffset(24)] public long SyncGpu; [FieldOffset(32)] public int Mode; [FieldOffset(36)] public uint Dur;
    }
    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDeviceAndSwapChain(IntPtr ad, int type, IntPtr sw, uint flags, IntPtr fl, uint nfl, uint sdk, ref SCD d, out IntPtr sc, out IntPtr dev, out int lvl, out IntPtr ctx);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint k, byte a, uint f);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int s);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int QI(IntPtr t, ref Guid g, out IntPtr o);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int PresentFn(IntPtr t, uint sync, uint flags);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetBufferFn(IntPtr t, uint i, ref Guid g, out IntPtr o);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int StatsFn(IntPtr t, out FSM s);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateRtv(IntPtr t, IntPtr res, IntPtr desc, out IntPtr rtv);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void ClearFn(IntPtr t, IntPtr rtv, float[] c);
    static T V<T>(IntPtr o, int i) where T : class
    { return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), i * IntPtr.Size), typeof(T)); }

    class GameWin : Form { protected override void OnPaintBackground(PaintEventArgs e) { } }

    static Form ui; static Rectangle scr; static readonly Stopwatch clock = Stopwatch.StartNew(); static int bad = 0;
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void ClearViewFn(IntPtr t, IntPtr view, float[] c, int[] rects, uint n);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p); [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, IntPtr e);
    static void Check(string w, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + w); if (!ok) bad++; }

    [STAThread]
    static int Main(string[] args)
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        int q; SHQueryUserNotificationState(out q);
        if (q == 2 || q == 3 || q == 4) { Console.WriteLine("A full-screen app is open, not running. state=" + q); return 2; }
        scr = Screen.PrimaryScreen.Bounds; Console.WriteLine("screen " + scr);

        var ready = new ManualResetEvent(false);
        var t = new Thread(delegate() { ui = new Form(); var h = ui.Handle; ready.Set(); Application.Run(); });
        t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start(); ready.WaitOne();
        var w = new GameWin { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = scr, Text = "OLEDRest test", TopMost = false };
        w.Show(); w.Activate(); Application.DoEvents();
        if (OLEDRest.Win.GetForegroundWindow() != w.Handle)      // right after a key or a mouse movement Windows lets no new program come to the front. A click on the own window does.
        {
            var back = Cursor.Position; var at = new Point(scr.Left + 300, scr.Bottom - 400); w.TopMost = true; Application.DoEvents(); Cursor.Position = at; Thread.Sleep(50);
            if (WindowFromPoint(at) == w.Handle) { mouse_event(2, 0, 0, 0, IntPtr.Zero); mouse_event(4, 0, 0, 0, IntPtr.Zero); } for (int i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(10); } w.TopMost = false; Cursor.Position = back; Application.DoEvents();
        }
        if (OLEDRest.Win.GetForegroundWindow() != w.Handle) { Console.WriteLine("NOT RUN: the test window does not get to the front"); return 3; }
        Cursor.Hide();
        var d0 = new SCD { W = (uint)scr.Width, H = (uint)scr.Height, Fmt = 28, SC = 1, Usage = 0x20, Count = 3, Hwnd = w.Handle, Windowed = 1, Effect = 4, Flags = 2048 };
        IntPtr sc, dev, ctx; int lvl;
        int hr = D3D11CreateDeviceAndSwapChain(IntPtr.Zero, 1, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, ref d0, out sc, out dev, out lvl, out ctx);
        if (hr != 0) { Console.WriteLine("device failed 0x" + hr.ToString("X")); return 1; }
        var gT = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); IntPtr tex, rtv, media = IntPtr.Zero;
        V<GetBufferFn>(sc, 9)(sc, 0, ref gT, out tex); V<CreateRtv>(dev, 9)(dev, tex, IntPtr.Zero, out rtv);
        var gM = new Guid("dd95b90b-f05f-4f6a-bd65-25bfb264bd84"); int hm = V<QI>(sc, 0)(sc, ref gM, out media);
        var present = V<PresentFn>(sc, 8); var clear = V<ClearFn>(ctx, 50); var stats = hm == 0 ? V<StatsFn>(media, 3) : null;

        string[] mn = { "COMPOSED", "OVERLAY-PLANE", "NONE", "FAIL" };
        var g1 = new Guid("bb2c6faa-b5fb-4082-8e6b-388b8cfa90e1"); IntPtr ctx1; if (V<QI>(ctx, 0)(ctx, ref g1, out ctx1) != 0) { Console.WriteLine("no context1"); return 1; }
        var clearView = V<ClearViewFn>(ctx1, 132);
        var hp = new Rectangle(160, 100, 520, 50); var map = new Rectangle(scr.Width - 420, 100, 260, 150);

        var still = new List<Rectangle> { hp, map };
        double idle = 0, touchAt = 0; bool sound = false, call = false, liveIdle = false; OLEDRest.Engine e = null;
        ui.Invoke((Action)delegate { e = new OLEDRest.Engine(ui); });
        e.Idle = delegate { return liveIdle ? clock.Elapsed.TotalSeconds - touchAt : idle; }; e.InCall = delegate { return call; }; e.QuietFor = 1.5; e.Sound = delegate { return sound; };
        e.NeedSeconds = 4; e.GameEvery = 1; e.DesktopEvery = 1; e.BlackAfter = 4; e.BlackAfterWithSound = 600; e.FadeIn = 1.5; string anti = ""; e.HasAntiCheat = delegate(string p2) { return anti.Length > 0 && p2.ToLowerInvariant().Contains(anti); }; e.Paused = true; e.Start();
        Func<List<OLEDRest.DimPatch>> live = delegate { List<OLEDRest.DimPatch> l = null; ui.Invoke((Action)delegate { l = e.Watches.SelectMany(w2 => w2.Patches.All).Where(q2 => !q2.Leaving).ToList(); }); return l; };

        var rnd = new Random(3); int nn = 0; var cols = Enumerable.Range(0, 60).Select(i => new[] { (float)rnd.NextDouble(), (float)rnd.NextDouble(), (float)rnd.NextDouble(), 1f }).ToArray();
        var pos = Enumerable.Range(0, 60).Select(i => new[] { rnd.Next(scr.Width), rnd.Next(scr.Height), rnd.Next(200, 700), rnd.Next(150, 500), rnd.Next(3, 14) }).ToArray();
        Func<string, double, bool, bool, Func<bool>, double> play = delegate(string name, double secs, bool moving, bool hud, Func<bool> until)
        {
            var fr = new List<double>(); var modes = new Dictionary<string, int>(); double start = clock.Elapsed.TotalMilliseconds, last = start, hit = -1;
            while (clock.Elapsed.TotalMilliseconds - start < secs * 1000)
            {
                if (moving) nn++;
                clear(ctx, rtv, new[] { 0.15f, 0.2f, 0.25f, 1f });
                for (int i = 0; i < 60; i++) { int x = (pos[i][0] + nn * pos[i][4]) % (scr.Width + 700) - 700, y = pos[i][1]; clearView(ctx1, rtv, cols[i], new[] { Math.Max(0, x), y, Math.Max(1, Math.Min(scr.Width, x + pos[i][2])), Math.Min(scr.Height, y + pos[i][3]) }, 1); }
                if (hud) foreach (var r in still) clearView(ctx1, rtv, new[] { 0.86f, 0.86f, 0.86f, 1f }, new[] { r.Left, r.Top, r.Right, r.Bottom }, 1);
                present(sc, 1, 0); double now = clock.Elapsed.TotalMilliseconds;
                if (now - start > 400) { fr.Add(now - last); FSM f; if (stats != null && stats(media, out f) == 0) { string k = mn[Math.Min(3, Math.Max(0, f.Mode))]; int cn; modes.TryGetValue(k, out cn); modes[k] = cn + 1; } }
                last = now; if (nn % 8 == 0 || !moving) Application.DoEvents();
                if (until != null && until()) { hit = (now - start) / 1000; break; }
            }
            if (fr.Count > 1) { var so = fr.OrderBy(v => v).ToList(); double med = so[so.Count / 2]; Console.WriteLine("      [{0}] frames {1}, median {2:0.0} ms, late {3}, worst {4:0.0} ms | {5}", name, fr.Count, med, fr.Count(v => v > med * 1.8), so[so.Count - 1], string.Join(", ", modes.Select(m => m.Key + "x" + m.Value).ToArray())); }
            return hit;
        };

        if (args.Contains("text"))      // a short run: a game full of still text, so that the app puts as many patches over it as it ever does
        {
            still.Clear(); Action<int, int, int, int> panel = delegate(int px, int py, int cols2, int rows2) { for (int l = 0; l < rows2; l++) for (int c = 0; c < cols2; c++) if ((l * 31 + c * 17) % 5 != 0) still.Add(new Rectangle(px + c * 32, py + l * 80, 24, args.Contains("wide") ? 24 : 40)); };
            bool wide = args.Contains("wide"); if (wide) panel(40, 40, 76, 26);        // wide: more text than patches may cover
            else { panel(120, 1200, 30, 8); panel(3000, 300, 22, 7); panel(1500, 80, 24, 2); panel(3000, 1500, 20, 4); panel(1500, 1800, 26, 3); for (int k = 0; k < 8; k++) still.Add(new Rectangle(200 + k * 260, 620, 60, 40)); } e.TextSeconds = 5; e.Strength = 0.45;
            play("text, app paused", 4, true, true, null); e.Paused = false; play("text, app learning and fading", 10, true, true, null); play("text, all patches on", 5, true, true, null);
            var tz = live(); double part = tz.Sum(q2 => (double)q2.Zone.Mask.Sum()) / (480.0 * 270); int cov = still.Count(r => tz.Any(q2 => q2.Area.Contains(r)));
            Console.WriteLine("      patches " + tz.Count + " (text " + tz.Count(q2 => q2.Zone.Text) + "), " + (100 * part).ToString("0") + "% of the screen, letters covered " + 100 * cov / still.Count + "%, full screen " + e.Scene.AnyFull);
            Check("text in a game is covered, inside the limits", tz.Count <= 10 && tz.Any(q2 => q2.Zone.Text) && part < 0.36 && (!wide || part > 0.2) && e.Scene.AnyFull);
            ui.Invoke((Action)delegate { e.Dispose(); }); w.Close(); Cursor.Show(); Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
        }
        play("app paused", 3, true, true, null);
        e.Paused = false; play("app working, learning and fading", 9, true, true, null);
        Console.WriteLine("      app=" + OLEDRest.Scene.ExeOf(e.Scene.FrontPath) + " full=" + e.Scene.AnyFull + " screens=" + e.Watches.Count + " reads=" + e.Reads + " failures=" + e.Failures + " " + e.LastError + " read ms=" + e.LastReadMs.ToString("0.0"));
        play("app working, patches on", 3, true, true, null);
        var ps = live(); Check("both stuck things are covered, and only those (" + ps.Count + ")", ps.Count == 2 && ps.Any(q2 => q2.Area.Contains(hp)) && ps.Any(q2 => q2.Area.Contains(map)));
        Check("patches are left out of screenshots", ps.All(q2 => q2.Hidden));
        Check("the game keeps focus", OLEDRest.Win.GetForegroundWindow() == w.Handle);
        Check("clicks go through to the game", WindowFromPoint(new Point(hp.X + 200, hp.Y + 25)) == w.Handle);
        using (var rd = new OLEDRest.ScreenReader(Screen.PrimaryScreen.DeviceName, scr))
        {
            int px = ((hp.Y + 25) * 270 / scr.Height * 480 + (hp.X + 260) * 480 / scr.Width) * 4; rd.ReadGdi(); int before = rd.Rgb[px];
            ui.Invoke((Action)delegate { foreach (var q2 in e.Watches.SelectMany(w2 => w2.Patches.All)) OLEDRest.Native.SetWindowDisplayAffinity(q2.Handle, 0); }); play("", 0.35, true, true, null); rd.ReadGdi(); int after = rd.Rgb[px];
            ui.Invoke((Action)delegate { foreach (var q2 in e.Watches.SelectMany(w2 => w2.Patches.All)) OLEDRest.Native.SetWindowDisplayAffinity(q2.Handle, 0x11); });
            Check("the patch really dims, by about 30%: " + before + " -> " + after, after > before * 0.6 && after < before * 0.8);
        }
        var before2 = live(); var det0 = e.Watches[0].Det; ui.Invoke((Action)delegate { e.ScreensChanged(); }); play("Windows reports a new refresh rate", 2.5, true, true, null); var after2 = live();
        Check("a new refresh rate: nothing is forgotten, the same patches stay (" + after2.Count + ")", e.Watches[0].Det == det0 && after2.Count == 2 && after2.All(before2.Contains));
        // the leave-alone list
        e.Leave = new HashSet<string> { "enginetest" }; double a1 = play("put on the leave-alone list", 4, true, true, delegate { return live().Count == 0; }); Check("listed game: patches leave (" + a1.ToString("0.0") + " s)", a1 >= 0 && a1 < 1.6);
        int r0 = e.Reads; play("listed game", 2.5, true, true, null); Check("listed game: its screen is not even read", e.Reads == r0);
        idle = 100; double a2 = play("listed game, standing still", 6, false, true, delegate { return e.IsBlack; }); Check("listed game: never covered with black", a2 < 0); idle = 0;
        e.Leave = new HashSet<string>(); double a3 = play("taken off the list", 9, true, true, delegate { return live().Count == 2; }); Check("off the list: protected again (" + a3.ToString("0.0") + " s)", a3 >= 0);
        // anti-cheat
        anti = "enginetest"; double b1 = play("anti-cheat game appears", 4, true, true, delegate { return live().Count == 0; }); Check("anti-cheat game: patches leave (" + b1.ToString("0.0") + " s)", b1 >= 0 && b1 < 1.6 && e.HandsOff);
        r0 = e.Reads; play("anti-cheat game", 2.5, true, true, null); Check("anti-cheat game: nothing is read or shown", e.Reads == r0 && live().Count == 0);
        e.AntiCheatOff = false; double b2 = play("anti-cheat switch turned off", 9, true, true, delegate { return live().Count == 2; }); Check("switch off: protected like any game (" + b2.ToString("0.0") + " s)", b2 >= 0); anti = "";
        double s1 = play("menu opened, bars gone", 4, true, false, delegate { return live().Count == 0; }); Check("patches leave when the bars leave (" + s1.ToString("0.0") + " s)", s1 >= 0);
        play("bars gone", 1, true, false, null);
        idle = 100; double s2 = play("game paused, nobody there", 10, false, true, delegate { return e.IsBlack; }); Check("goes black when nothing moves (" + s2.ToString("0.0") + " s)", s2 >= 0);
        play("black", 1.2, false, true, null); Check("stays black, covering the screen", e.IsBlack && WindowFromPoint(new Point(scr.Width / 2, scr.Height / 2)) != w.Handle);
        idle = 0; double s3 = play("touch the mouse", 2, false, true, delegate { return !e.IsBlack; }); Check("comes back at once (" + s3.ToString("0.00") + " s)", s3 >= 0 && s3 < 0.4);
        idle = 100; sound = true; double s4 = play("still picture with sound", 6, false, true, delegate { return e.IsBlack; }); Check("does not go black while sound plays", s4 < 0);
        sound = false; call = true; play("", 2, true, true, null); double s6 = play("still slide during a call", 8, false, true, delegate { return e.IsBlack; }); Check("does not go black during a call", s6 < 0); call = false;
        double s7 = play("call over", 8, false, true, delegate { return e.IsBlack; }); Check("goes black again after the call (" + s7.ToString("0.0") + " s)", s7 >= 0); idle = 0; play("", 1.5, true, true, null); idle = 100;
        double s5 = play("film running, nobody touching", 6, true, false, delegate { return e.IsBlack; }); Check("does not go black during a film", s5 < 0);
        // go black now
        Action touch = delegate { touchAt = clock.Elapsed.TotalSeconds; }; liveIdle = true; touch(); play("", 1.5, true, true, null); var mouse = Cursor.Position;
        touch(); e.BlackNow(1); double k1 = play("go black now, while the picture moves", 2, true, true, delegate { return e.IsBlack; }); Check("black at once (" + k1.ToString("0.00") + " s)", k1 >= 0 && k1 < 0.3);
        play("", 0.4, true, true, null); touch(); play("black, keys let go, picture moves, sound plays", 3, true, true, null); Check("stays black although the picture moves", e.IsBlack);
        Cursor.Position = new Point(mouse.X + 3, mouse.Y); touch(); play("", 0.5, true, true, null); Check("a shaking desk does not wake it", e.IsBlack);
        Cursor.Position = new Point(mouse.X + 60, mouse.Y); touch(); double k2 = play("mouse moved", 2, true, true, delegate { return !e.IsBlack; }); Check("a real mouse movement does (" + k2.ToString("0.00") + " s)", k2 >= 0 && k2 < 0.4);
        e.BlackNow(1); play("", 0.5, true, true, null); Check("shortcut pressed right after waking means come back, not black again", !e.IsBlack); play("", 1.5, true, true, null);
        touch(); e.BlackNow(1); play("", 1.6, true, true, null); touch(); double k3 = play("a key", 2, true, true, delegate { return !e.IsBlack; }); Check("a key brings it back (" + k3.ToString("0.00") + " s)", k3 >= 0 && k3 < 0.4); play("", 1.3, true, true, null);
        e.Leave = new HashSet<string> { "enginetest" }; e.BlackOn = false; touch(); e.BlackNow(1); play("", 2, true, true, null); Check("works for apps on the list too, because you asked", e.IsBlack); e.BlackNow(1); play("", 0.5, true, true, null); Check("asking again brings the picture back", !e.IsBlack);
        play("", 1.3, true, true, null); anti = "enginetest"; e.AntiCheatOff = true; touch(); e.BlackNow(1); double k4 = play("anti-cheat game on screen", 2, true, true, delegate { return e.IsBlack; }); Check("never over an anti-cheat game", k4 < 0); anti = ""; Cursor.Position = mouse;
        ui.Invoke((Action)delegate { e.Dispose(); }); Cursor.Show(); w.Close(); Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
    }
}
