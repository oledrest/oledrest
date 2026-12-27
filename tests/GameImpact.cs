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

static class GameImpact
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

    class Ov : Form
    {
        public Ov(Rectangle r) { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Bounds = r; BackColor = Color.Black; TopMost = true; }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000 | 8; return p; } }
    }
    class GameWin : Form { protected override void OnPaintBackground(PaintEventArgs e) { } }

    static List<Ov> ovs = new List<Ov>();
    static Form ui;
    static Rectangle scr;
    static void Overlays(int kind)   // 0 none, 1 small, 2 small hidden from capture, 3 full screen
    {
        ui.Invoke((Action)delegate
        {
            foreach (var o in ovs) o.Close(); ovs.Clear();
            if (kind == 0) return;
            var rs = kind == 3 ? new[] { scr } : new[] {
                new Rectangle(scr.Width/40, scr.Height/30, 500, 90), new Rectangle(scr.Width-600, scr.Height/30, 420, 300), new Rectangle(scr.Width/2-600, scr.Height-160, 1200, 100) };
            foreach (var r in rs)
            {
                var o = new Ov(r); var h = o.Handle; SetLayeredWindowAttributes(h, 0, 77, 2);
                if (kind == 2 && !SetWindowDisplayAffinity(h, 0x11)) Console.WriteLine("affinity failed " + Marshal.GetLastWin32Error());
                o.Show(); ovs.Add(o);
            }
        });
    }

    // 0 = no reading, 1 = GDI, 2 = graphics card, opened per read, 3 = graphics card, kept open
    static volatile int method = 0; static List<double[]> caps = new List<double[]>(); static int failed = 0; static string err = "";
    static readonly Stopwatch clock = Stopwatch.StartNew();
    static void Sampler()
    {
        var r = new OLEDRest.ScreenReader(Screen.PrimaryScreen.DeviceName, Screen.PrimaryScreen.Bounds); int prev = 0;
        while (true)
        {
            int m = method; if (m != prev) { r.Dispose(); prev = m; }
            if (m == 0) { Thread.Sleep(20); continue; }
            double t0 = clock.Elapsed.TotalMilliseconds; bool ok = m == 1 ? r.ReadGdi() : r.Read(m == 3) != OLEDRest.Grab.Failed;
            double t1 = clock.Elapsed.TotalMilliseconds;
            lock (caps) { if (ok) caps.Add(new[] { t0, t1 }); else { failed++; err = r.LastError; } }
            Thread.Sleep(700);
        }
    }

    [STAThread]
    static int Main()
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        int q; SHQueryUserNotificationState(out q);
        if (q == 2 || q == 3 || q == 4) { Console.WriteLine("A full-screen app is open, not running. state=" + q); return 2; }
        scr = Screen.PrimaryScreen.Bounds; Console.WriteLine("screen " + scr);

        var ready = new ManualResetEvent(false);
        var t = new Thread(delegate() { ui = new Form(); var h = ui.Handle; ready.Set(); Application.Run(); });
        t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start(); ready.WaitOne();
        var st = new Thread(Sampler); st.IsBackground = true; st.Priority = ThreadPriority.BelowNormal; st.Start();

        var w = new GameWin { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = scr, Text = "OLEDRest test", TopMost = false };
        w.Show(); w.Activate();
        var d0 = new SCD { W = (uint)scr.Width, H = (uint)scr.Height, Fmt = 28, SC = 1, Usage = 0x20, Count = 3, Hwnd = w.Handle, Windowed = 1, Effect = 4, Flags = 2048 };
        IntPtr sc, dev, ctx; int lvl;
        int hr = D3D11CreateDeviceAndSwapChain(IntPtr.Zero, 1, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, ref d0, out sc, out dev, out lvl, out ctx);
        if (hr != 0) { Console.WriteLine("device failed 0x" + hr.ToString("X")); return 1; }
        var gT = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); IntPtr tex, rtv, media = IntPtr.Zero;
        V<GetBufferFn>(sc, 9)(sc, 0, ref gT, out tex); V<CreateRtv>(dev, 9)(dev, tex, IntPtr.Zero, out rtv);
        var gM = new Guid("dd95b90b-f05f-4f6a-bd65-25bfb264bd84"); int hm = V<QI>(sc, 0)(sc, ref gM, out media);
        var present = V<PresentFn>(sc, 8); var clear = V<ClearFn>(ctx, 50); var stats = hm == 0 ? V<StatsFn>(media, 3) : null;

        string[] names = { "no reading", "GDI", "GPU open per read", "GPU kept open", "no reading + 3 dim windows" };
        string[] mn = { "COMPOSED", "OVERLAY-PLANE", "NONE", "FAIL" };
        int[] order = { 0, 1, 2, 3, 4, 4, 3, 2, 1, 0 };
        var agg = new Dictionary<int, List<double[]>>(); int nn = 0;
        foreach (int p in order)
        {
            Overlays(p == 4 ? 2 : 0); lock (caps) { caps.Clear(); failed = 0; }
            method = p == 4 ? 0 : p;
            var fr = new List<double[]>(); var modes = new Dictionary<string, int>();
            double start = clock.Elapsed.TotalMilliseconds, last = start;
            while (clock.Elapsed.TotalMilliseconds - start < 3300)
            {
                float c = (float)(0.25 + 0.2 * Math.Sin(nn++ / 40.0)); var col = new[] { c, 0.3f, 0.45f - c / 2, 1f };
                for (int k = 0; k < 40; k++) clear(ctx, rtv, col);
                present(sc, 1, 0);
                double now = clock.Elapsed.TotalMilliseconds;
                if (now - start > 500) { fr.Add(new[] { last, now }); FSM f; if (stats != null && stats(media, out f) == 0) { string k = mn[Math.Min(3, Math.Max(0, f.Mode))]; int cn; modes.TryGetValue(k, out cn); modes[k] = cn + 1; } }
                last = now; if (nn % 8 == 0) Application.DoEvents();
            }
            method = 0; List<double[]> cs; int fl; lock (caps) { cs = caps.Where(x => x[0] - start > 500).ToList(); fl = failed; }
            Func<double[], bool> near = f => cs.Any(x => f[1] > x[0] && f[0] < x[1] + 40);
            var late = fr.Where(f => f[1] - f[0] > 25).ToList();
            Console.WriteLine("{0,-28} frames {1} late {2} (near a read {3}) worst {4,6:0.0} ms | reads {5} failed {6} {7} avg {8:0.0} max {9:0.0} ms | {10}", names[p], fr.Count, late.Count, late.Count(near), fr.Max(f => f[1] - f[0]), cs.Count, fl, fl > 0 ? err : "",
                cs.Count > 0 ? cs.Average(x => x[1] - x[0]) : 0, cs.Count > 0 ? cs.Max(x => x[1] - x[0]) : 0, string.Join(", ", modes.Select(m => m.Key + "x" + m.Value).ToArray()));
        }
        Overlays(0); w.Close(); return 0;
    }
}
