// Does the picture fit the screen? Finds the best size and speed Windows can send, and shows a frame to check the edges on the screen itself.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OLEDRest
{
    struct Mode
    {
        public int W, H, Hz; public Mode(int w, int h, int hz) { W = w; H = h; Hz = hz; }
        public override string ToString() { return W + " × " + H + " at " + Hz + " Hz"; }
    }

    /// What Windows sends to one screen now, and what the screen would like best.
    sealed class Signal
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        class DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public ushort Spec, Driver, Size, Extra; public uint Fields; public int X, Y; public uint Turn, Fixed;
            public short C1, C2, C3, C4, C5; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form; public ushort Log; public uint Bits, W, H, Flags, Hz, R1, R2, R3, R4, R5, R6, R7, R8;
            public DEVMODE() { Size = (ushort)Marshal.SizeOf(typeof(DEVMODE)); }
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsEx(string dev, int n, [In, Out] DEVMODE m, uint f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string dev, [In] DEVMODE m, IntPtr w, uint f, IntPtr p);
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint f, out int paths, out int modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint f, ref int np, byte[] paths, ref int nm, byte[] modes, IntPtr t);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte[] r);

        public string Device, Maker = ""; public Mode Now; public Size Native; public bool Hdmi; public List<Mode> Offered = new List<Mode>();

        public static Signal Read(string device)
        {
            var s = new Signal { Device = device }; var m = new DEVMODE();
            if (EnumDisplaySettingsEx(device, -1, m, 0)) s.Now = new Mode((int)m.W, (int)m.H, (int)m.Hz);
            for (int i = 0; EnumDisplaySettingsEx(device, i, m, 0); i++) if (m.Bits == 32 && (m.Flags & 2) == 0) s.Offered.Add(new Mode((int)m.W, (int)m.H, (int)m.Hz));
            try { s.Details(0x42); } catch (Exception) { }
            return s;
        }
        /// 0x40 asks for the real speed. Windows 11 can let the desktop rest at 60 Hz while the cable carries 120. Older Windows does not know this flag.
        void Details(uint flags)
        {
            int np, nm; if (GetDisplayConfigBufferSizes(flags, out np, out nm) != 0) { if (flags != 2) Details(2); return; }
            var p = new byte[np * 72]; var m = new byte[nm * 64]; if (QueryDisplayConfig(flags, ref np, p, ref nm, m, IntPtr.Zero) != 0) { if (flags != 2) Details(2); return; }
            for (int i = 0; i < np; i++)
            {
                var src = Ask(1, 84, p, i * 72); if (src == null || System.Text.Encoding.Unicode.GetString(src, 20, 64).Split('\0')[0] != Device) continue;
                Hdmi = BitConverter.ToInt32(p, i * 72 + 36) == 5; int t = BitConverter.ToInt32(p, i * 72 + 32) * 64;
                if (t >= 0 && t + 64 <= m.Length) { double hz = BitConverter.ToUInt32(m, t + 32) / (double)Math.Max(1u, BitConverter.ToUInt32(m, t + 36)); if (hz > Now.Hz) Now.Hz = (int)Math.Round(hz); }
                var best = Ask(3, 80, p, i * 72 + 20); if (best != null) Native = new Size(BitConverter.ToInt32(best, 20), BitConverter.ToInt32(best, 24));
                var name = Ask(2, 420, p, i * 72 + 20); if (name != null) { int id = name[28] << 8 | name[29]; Maker = "" + (char)(64 + (id >> 10 & 31)) + (char)(64 + (id >> 5 & 31)) + (char)(64 + (id & 31)); }
            }
        }
        static byte[] Ask(int what, int size, byte[] path, int at)
        {
            var r = new byte[size]; BitConverter.GetBytes(what).CopyTo(r, 0); BitConverter.GetBytes(size).CopyTo(r, 4); Buffer.BlockCopy(path, at, r, 8, 12);
            return DisplayConfigGetDeviceInfo(r) == 0 ? r : null;
        }

        /// The best mode, or the present one when there is nothing to gain.
        public Mode Best()
        {
            Size n = Native.Width > 0 ? Native : new Size(Now.W, Now.H); if (Now.H > Now.W != n.Height > n.Width) n = new Size(n.Height, n.Width);      // a screen turned on its side
            var fit = Offered.Where(o => o.W == n.Width && o.H == n.Height).ToList(); if (fit.Count == 0) return Now;
            int hz = fit.Max(o => o.Hz);
            // TVs that offer a little more than 120: films and videos divide evenly into 120, so they run smoother there.
            if (Hdmi && hz > 121 && hz <= 165 && fit.Any(o => o.Hz == 120)) hz = 120;
            return Now.W == n.Width && Now.H == n.Height && Now.Hz >= hz - 1 ? Now : new Mode(n.Width, n.Height, hz);
        }

        /// 2 = only ask whether it would work, 0 = try it, 1 = keep it. Returns true if Windows agrees.
        public bool Set(Mode m, uint how)
        {
            var d = new DEVMODE(); if (!EnumDisplaySettingsEx(Device, -1, d, 0)) return false;
            d.W = (uint)m.W; d.H = (uint)m.H; d.Hz = (uint)m.Hz; d.Fields = 0x80000 | 0x100000 | 0x400000; return ChangeDisplaySettingsEx(Device, d, IntPtr.Zero, how, IntPtr.Zero) == 0;
        }
        /// Back to what was saved in Windows before.
        public void Back() { ChangeDisplaySettingsEx(Device, null, IntPtr.Zero, 0, IntPtr.Zero); }

        /// Where to look in the menu of the screen.
        public string Help()
        {
            string one = "Only one side? On an OLED TV that is usually Pixel Shift. It moves the picture a little to protect the panel. That is normal, so leave it on.\n\nCut off on all sides? ";
            if (Maker == "SAM") return one + "On the TV remote: Settings > All Settings > Picture > Picture Size Settings. Choose 16:9 Standard and turn on Fit to Screen. Some TVs do not show these for a PC.";
            if (Maker == "GSM") return one + "On the TV remote: Settings > Picture > Aspect Ratio. Choose Original and turn on Just Scan.";
            if (Maker == "SNY") return one + "On the TV remote, find Display Area in the picture or screen settings. Choose Full Pixel.";
            return one + "In the menu of your screen, find the picture size. Choose Fit to Screen, Just Scan, Full Pixel, 1:1 or Dot by Dot. The name depends on the maker.";
        }
    }

    /// The check itself: a green line on the outermost edge, a circle, and one question.
    sealed class FitForm : Form
    {
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint f);
        readonly Label title = new Label(), body = new Label(); readonly Button yes = Look.Btn("", true), no = Look.Btn("", false);
        readonly Timer t = new Timer { Interval = 1000 }; int left, open; Action onYes, onNo; Mode best; string device;
        public Signal Sig; public Func<Mode, uint, bool> Set; public Action Back; public int Wait = 15; public string Step = "";

        public FitForm(Signal s, Rectangle where)
        {
            Sig = s; device = s.Device; Set = delegate(Mode m, uint how) { return Sig.Set(m, how); }; Back = delegate { Sig.Back(); }; Fresh = delegate { return Signal.Read(device); };
            AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true; KeyPreview = true; Text = "OLEDRest screen check";
            BackColor = Color.Black; ForeColor = Look.Text; DoubleBuffered = true; Bounds = where;
            foreach (Control c in new Control[] { title, body, yes, no }) Controls.Add(c); body.ForeColor = Look.Text;
            yes.Click += delegate { onYes(); }; no.Click += delegate { onNo(); }; KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
            t.Tick += delegate { Tick(); };
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e); SetThreadExecutionState(0x80000002); t.Start();      // the screen must stay on while somebody is in the menu of the TV
            best = Sig.Best(); if (best.Equals(Sig.Now)) AskFit(); else AskBetter();
        }
        void Say(string step, string head, string text, string y, Action ay, string n, Action an)
        {
            Step = step; title.Text = head; body.Text = text; yes.Text = y; onYes = ay; no.Text = n ?? ""; onNo = an; no.Visible = n != null; Arrange(); (step == "keep" ? no : yes).Focus();
        }
        void AskBetter() { Say("better", "Your screen can do better", "Windows sends " + Sig.Now + ".\nThis screen can show " + best + ".", "Use the best", TryBest, "Leave it", AskFit); }
        void TryBest()
        {
            bool ok = Set(best, 2); if (ok && !Set(best, 0)) { ok = false; Back(); }
            if (!ok) { Say("failed", "That did not work", "Windows did not accept it. Nothing was changed.", "Go on", AskFit, null, null); return; }
            left = Wait; Say("keep", "Keep this picture?", Count(), "Keep it", delegate { left = 0; Set(best, 1); Again(); }, "Go back", GoBack);
        }
        string Count() { return "Now showing " + best + ".\nIt goes back by itself in " + left + " seconds."; }
        void GoBack() { left = 0; Back(); Again(); }
        void Again() { Sig = Fresh(); AskFit(); }
        public Func<Signal> Fresh;
        void AskFit()
        {
            bool top = Sig.Best().Equals(Sig.Now);
            Say("fit", "Does the picture fit?", "You should see a green line on all four sides, and a round circle.\n\nWindows sends " + Sig.Now + (top ? ". That is right for this screen." : "."), "It fits", Close, "Something is cut off", Help);
        }
        void Help() { Say("help", "Which side is missing?", Sig.Help() + "\n\nMenu names can differ. This picture stays here, so you can watch the green line while you change it.", "Done", Close, null, null); }
        void Tick()
        {
            if (++open > 600) { Close(); return; }       // never leave a still picture on an OLED
            if (left > 0) { if (--left == 0) GoBack(); else body.Text = Count(); }
        }
        protected override void OnFormClosing(FormClosingEventArgs e) { if (left > 0) { left = 0; Back(); } t.Stop(); SetThreadExecutionState(0x80000000); base.OnFormClosing(e); }
        protected override void Dispose(bool d) { if (d) t.Dispose(); base.Dispose(d); }

        protected override void WndProc(ref Message m) { if (m.Msg == 0x02E0) { Arrange(); return; } base.WndProc(ref m); }      // the zoom changed: keep covering exactly one screen
        /// Follow the screen when its size changes.
        public void Follow(Rectangle r) { Bounds = r; Arrange(); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Arrange(); }
        void Arrange()
        {
            if (!IsHandleCreated) return; float f = Math.Min(ClientSize.Height / 720f, ClientSize.Width / 540f);      // easy to read from a sofa, on any screen
            if (f <= 0) return; Func<double, int> S = delegate(double v) { return (int)Math.Round(v * f); };
            title.Font = new Font("Segoe UI Semibold", 24 * f, GraphicsUnit.Pixel); body.Font = new Font("Segoe UI", 15 * f, GraphicsUnit.Pixel); yes.Font = no.Font = body.Font;
            int w = S(500), x = (ClientSize.Width - w) / 2, bh = TextRenderer.MeasureText(body.Text, body.Font, new Size(w, 9999), TextFormatFlags.WordBreak).Height + S(8), y = (ClientSize.Height - S(40) - bh - S(56)) / 2;
            title.TextAlign = body.TextAlign = ContentAlignment.TopCenter; title.Bounds = new Rectangle(x, y, w, S(40)); body.Bounds = new Rectangle(x, y + S(44), w, bh); int by = y + S(56) + bh;
            if (no.Visible) { yes.Bounds = new Rectangle(x + S(75), by, S(165), S(40)); no.Bounds = new Rectangle(x + S(260), by, S(165), S(40)); } else yes.Bounds = new Rectangle(x + S(167), by, S(165), S(40));
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            int w = ClientSize.Width, h = ClientSize.Height, b = Math.Max(4, h / 270); var g = e.Graphics;
            using (var s = new SolidBrush(Color.FromArgb(60, 190, 150))) { g.FillRectangle(s, 0, 0, w, b); g.FillRectangle(s, 0, h - b, w, b); g.FillRectangle(s, 0, 0, b, h); g.FillRectangle(s, w - b, 0, b, h); }
            g.SmoothingMode = SmoothingMode.AntiAlias; int d = (int)(Math.Min(w, h) * 0.9); using (var p = new Pen(Look.Line, b / 2f)) g.DrawEllipse(p, (w - d) / 2, (h - d) / 2, d, d);
        }
    }
}
