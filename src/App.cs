using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("OLEDRest")]
[assembly: AssemblyProduct("OLEDRest")]
[assembly: AssemblyCompany("Plainly Useful")]
[assembly: AssemblyCopyright("Copyright (c) 2026 The OLEDRest authors, MIT licence")]
[assembly: AssemblyDescription("Helps to slow the wear of an OLED screen")]
[assembly: AssemblyVersion("1.0.3.0")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]      // never load a stray file that lies next to the app

namespace OLEDRest
{
    static class Look
    {
        public static readonly Color Back = Color.FromArgb(14, 15, 18), Card = Color.FromArgb(24, 26, 31), Text = Color.FromArgb(196, 200, 208),
            Soft = Color.FromArgb(132, 138, 150), Accent = Color.FromArgb(46, 140, 116), Line = Color.FromArgb(58, 62, 72);
        public static Button Btn(string text, bool main)
        {
            var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = main ? Accent : Card, ForeColor = main ? Color.White : Text, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = main ? Accent : Line; return b;
        }
        /// The logo: a screen with a moon, because it rests. With a tile it also has a dark background.
        public static void Logo(Graphics g, RectangleF r, Color c, bool tile)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; var s = g.Save(); g.TranslateTransform(r.X, r.Y); g.ScaleTransform(r.Width / 32, r.Height / 32);
            if (tile) { using (var p = Round(0, 0, 32, 32, 7)) using (var b = new SolidBrush(Color.FromArgb(20, 24, 28))) g.FillPath(b, p); g.TranslateTransform(5, 5); g.ScaleTransform(22 / 32f, 22 / 32f); }
            using (var p = Round(2.5f, 4, 27, 19.5f, 3)) using (var pen = new Pen(c, 2.8f)) g.DrawPath(pen, p);
            using (var b = new SolidBrush(c))
            {
                using (var p = Round(10, 26.2f, 12, 2.8f, 1.4f)) g.FillPath(b, p);
                double R = 6, q = 5, d = 3.4, x = (R * R - q * q + d * d) / (2 * d), y = Math.Sqrt(R * R - x * x); float a = (float)(Math.Atan2(y, x) * 180 / Math.PI), i = (float)(Math.Atan2(y, x - d) * 180 / Math.PI);
                g.TranslateTransform(15.2f, 14.2f); g.RotateTransform(-35);
                using (var p = new GraphicsPath()) { p.AddArc((float)-R, (float)-R, (float)(2 * R), (float)(2 * R), a, 360 - 2 * a); p.AddArc((float)(d - q), (float)-q, (float)(2 * q), (float)(2 * q), -i, 2 * i - 360); p.CloseFigure(); g.FillPath(b, p); }
            }
            g.Restore(s);
        }
        static GraphicsPath Round(float x, float y, float w, float h, float r)
        {
            var p = new GraphicsPath(); r *= 2; p.AddArc(x, y, r, r, 180, 90); p.AddArc(x + w - r, y, r, r, 270, 90); p.AddArc(x + w - r, y + h - r, r, r, 0, 90); p.AddArc(x, y + h - r, r, r, 90, 90); p.CloseFigure(); return p;
        }
    }

    sealed class Toggle : CheckBox
    {
        public Toggle() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); AutoSize = false; Cursor = Cursors.Hand; ForeColor = Look.Text; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            float h = Font.Height * 0.95f, w = h * 1.8f, y = (Height - h) / 2; var r = new RectangleF(1, y, w, h);
            using (var p = new GraphicsPath())
            {
                p.AddArc(r.X, r.Y, h, h, 90, 180); p.AddArc(r.Right - h, r.Y, h, h, 270, 180); p.CloseFigure();
                using (var b = new SolidBrush(Checked ? Look.Accent : Look.Line)) g.FillPath(b, p);
                if (Focused) using (var pen = new Pen(Look.Soft)) g.DrawPath(pen, p);
            }
            float k = h - 6; using (var b = new SolidBrush(Enabled ? Color.FromArgb(214, 218, 224) : Look.Soft)) g.FillEllipse(b, Checked ? r.Right - k - 3 : r.X + 3, y + 3, k, k);
            TextRenderer.DrawText(g, Text, Font, new Rectangle((int)(w + h * 0.6f), 0, Width - (int)(w + h * 0.6f), Height), Enabled ? ForeColor : Look.Soft, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }

    sealed class MainForm : Form
    {
        readonly Ini cfg; readonly PcSettings pc; Engine engine; NotifyIcon tray; readonly float f; bool quitting, startHidden;
        Toggle tAnti, tOff, tDark, tWall, tBar, tDim, tGames, tBlack, tRemind, tBoot; Label status, detail, pcMsg, liveMsg, antiMsg, leaveMsg, empty; ListBox list; Label savedOn; DateTime savedAt = DateTime.MinValue; const string LiveNote = "These switches work right away. No Apply needed.", LiveNote2 = "Never dimmed, never covered. Works right away."; Button undo; NumericUpDown mins; Button strength; int strong; static readonly string[] Levels = { "Light", "Normal", "Strong" }; static readonly double[] Darker = { 0.20, 0.30, 0.45 };
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer(); double onMinutes; DateTime? offSince; DateTime lastTick = DateTime.UtcNow, pauseUntil = DateTime.MinValue; bool screenOff, bootQuiet, bootAsked;
        ToolStripMenuItem mPause, mSkip, mBlack; Label keyHint; FitForm fit; string lastOther = "";

        public MainForm(string folder, bool hidden)
        {
            startHidden = hidden; cfg = new Ini(Path.Combine(folder, "OLEDRest.settings.ini")); pc = new PcSettings(Path.Combine(folder, "OLEDRest.undo.ini"), "", true);
            using (var g = CreateGraphics()) f = g.DpiX / 96f;
            Build(); BuildTray();
            engine = new Engine(this); Push();
            double.TryParse(cfg.Get("onMinutes", "0"), out onMinutes); DateTime seen;
            if (!DateTime.TryParse(cfg.Get("lastSeen", ""), null, System.Globalization.DateTimeStyles.RoundtripKind, out seen) || DateTime.UtcNow - seen > TimeSpan.FromMinutes(10)) onMinutes = 0;
            SystemEvents.SessionSwitch += OnSession; SystemEvents.DisplaySettingsChanged += OnDisplay;
            var id = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47"); Native.RegisterPowerSettingNotification(Handle, ref id, 0);
            Shortcut();
            engine.Start(); tick.Interval = 1000; tick.Tick += delegate { Tick(); }; tick.Start();
        }

        bool? typing; bool key;
        /// Ctrl+Alt+B, unless a keyboard needs it to type a sign. Looked at again now and then, because keyboards are added and removed, and another app may use the shortcut for a while.
        void Shortcut()
        {
            bool t = Native.TypesWithAltGr((uint)Keys.B); if (typing == t && (t || key)) return; typing = t;
            if (key) Native.UnregisterHotKey(Handle, 1); key = !t && Native.RegisterHotKey(Handle, 1, 0x4003, (uint)Keys.B); keyHint.Visible = key; mBlack.ShortcutKeyDisplayString = key ? "Ctrl+Alt+B" : "";
        }

        int S(double v) { return (int)Math.Round(v * f); }

        // ----- window -----
        void Build()
        {
            SuspendLayout(); AutoScaleMode = AutoScaleMode.None; Text = "OLEDRest"; BackColor = Look.Back; ForeColor = Look.Text; Font = new Font("Segoe UI", 10f);
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(S(900), S(724)); Icon = MakeIcon(false);
            int x = S(20), w = ClientSize.Width - 2 * x, cw = S(480);

            status = Put(this, new Label { Text = "Starting", Font = new Font("Segoe UI Semibold", 15f), AutoEllipsis = true }, x, S(16), w - S(170), S(34));
            detail = Put(this, new Label { ForeColor = Look.Soft, AutoEllipsis = true }, x, S(50), w - S(170), S(24));
            var now = Btn("Go black now", false); Put(this, now, x + w - S(150), S(14), S(150), S(36)); now.Click += delegate { engine.BlackNow(1.5); };
            keyHint = Put(this, new Label { Text = "or press Ctrl+Alt+B", ForeColor = Look.Soft, TextAlign = ContentAlignment.TopCenter }, x + w - S(160), S(54), S(170), S(26));

            var a = Card(x, S(88), cw, S(286), "1. Windows settings");
            tOff = Row(a, "Turn the screen off when idle, after", 0, "setOff", true); tOff.Width = S(318);
            mins = new NumericUpDown { Minimum = 1, Maximum = 60, Value = Clamp(cfg.Get("minutes", "2"), 1, 60), BackColor = Look.Back, ForeColor = Look.Text, BorderStyle = BorderStyle.FixedSingle, TextAlign = HorizontalAlignment.Center, AccessibleName = "Minutes until the screen turns off" };
            Put(a, mins, S(338), S(44), S(58), S(28)); Put(a, new Label { Text = "min", ForeColor = Look.Soft, TextAlign = ContentAlignment.MiddleLeft }, S(402), S(40), S(50), S(32));
            tDark = Row(a, "Dark mode for Windows and apps", 1, "setDark", true);
            tWall = Row(a, "Plain black desktop background", 2, "setWall", true);
            tBar = Row(a, "Hide the taskbar until I need it", 3, "setBar", true);
            var go = Btn("Apply these settings", true); Put(a, go, S(16), S(196), S(176), S(38)); go.Click += delegate { ApplyPc(); };
            undo = Btn("Undo", false); Put(a, undo, S(200), S(196), S(84), S(38)); undo.Click += delegate { UndoPc(); }; undo.Visible = pc.CanUndo;
            var fits = Btn("Check screen fit", false); Put(a, fits, S(314), S(196), S(150), S(38)); fits.Click += delegate { CheckFit(); };
            pcMsg = Put(a, new Label { ForeColor = Look.Soft, AutoEllipsis = true, Text = pc.CanUndo ? "Applied. Undo brings back your old settings." : "Press Apply to change these. Your old settings are saved first." }, S(16), S(244), cw - S(32), S(26));

            var b = Card(x, S(390), cw, S(272), "2. Protection while you use the PC");
            liveMsg = Put(b, new Label { Text = LiveNote, ForeColor = Look.Soft, AutoEllipsis = true }, S(16), S(236), cw - S(32), S(26));
            tDim = Row(b, "Dim logos, bars and still text", 0, "dim", true); tDim.Width = S(290);
            strong = Clamp(cfg.Get("strength", "1"), 0, 2); strength = Btn(LevelText(), false); Put(b, strength, S(314), S(41), S(150), S(32));
            var menu = strength.ContextMenuStrip = new ContextMenuStrip(); menu.Opening += delegate { for (int i = 0; i < 3; i++) ((ToolStripMenuItem)menu.Items[i]).Checked = i == strong; };
            for (int i = 0; i < 3; i++) { int n = i; menu.Items.Add(Levels[i] + ": " + Darker[i].ToString("0%", System.Globalization.CultureInfo.InvariantCulture).Replace(" ", "") + " darker", null, delegate { strong = n; strength.Text = LevelText(); Push(); engine.Repaint(); Saved(liveMsg); }); }
            strength.Click += delegate { menu.Show(strength, new Point(0, strength.Height)); };
            tGames = Row(b, "Also in games and full-screen video", 1, "games", false);
            tBlack = Row(b, "Go black if nothing moves and I'm away", 2, "black", true);
            tRemind = Row(b, "Remind me to rest the screen every 4 hours", 3, "remind", true);
            tBoot = Row(b, "Start with Windows", 4, null, false); tBoot.Checked = BootOn();
            tBoot.CheckedChanged += delegate
            {
                if (bootQuiet) return; if (SetBoot(tBoot.Checked)) { Saved(liveMsg); return; }
                if (tBoot.Checked) { ShowBoot(false); bootAsked = true; Store.Page("startupapps"); Saved(liveMsg); liveMsg.Text = "Windows has this off. Switch OLEDRest on in the page that opened."; }
            };
            foreach (var t in new[] { tDim, tGames, tBlack, tRemind }) t.CheckedChanged += delegate { Push(); Saved(liveMsg); };

            var d = Card(S(516), S(88), S(364), S(574), "3. Leave these alone");
            tAnti = Row(d, "Games with anti-cheat", 0, "anti", true); tAnti.CheckedChanged += delegate { Push(); AntiText(); };
            antiMsg = Put(d, new Label { ForeColor = Look.Soft }, S(16), S(76), S(332), S(72)); AntiText();
            Put(d, new Label { Text = "My list of apps and games" }, S(16), S(150), S(332), S(26));
            list = Put(d, new ListBox { DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = S(32), BackColor = Look.Back, ForeColor = Look.Text, BorderStyle = BorderStyle.None, IntegralHeight = false, AccessibleName = "Apps and games to leave alone" }, S(16), S(180), S(332), S(286));
            list.DrawItem += DrawLeave; list.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Delete) RemoveLeave(); };
            empty = Put(list, new Label { Text = "Nothing here yet.\nAdd an app or game you never want dimmed.", ForeColor = Look.Soft, TextAlign = ContentAlignment.MiddleCenter }, S(10), S(90), S(312), S(60));
            var add = Btn("Add open app  \u25BE", true); Put(d, add, S(16), S(478), S(148), S(36)); add.Click += delegate { AddMenu(add); };
            var file = Btn("Find file", false); Put(d, file, S(172), S(478), S(84), S(36)); file.Click += delegate { AddFile(); };
            var del = Btn("Remove", false); Put(d, del, S(264), S(478), S(84), S(36)); del.Click += delegate { RemoveLeave(); };
            leaveMsg = Put(d, new Label { Text = LiveNote2, ForeColor = Look.Soft, AutoEllipsis = true }, S(16), S(526), S(332), S(40));
            LoadLeave();
            mins.ValueChanged += delegate { cfg.Set("minutes", mins.Value.ToString()); Save(); };

            Put(this, new Label { Text = "Closing this window keeps the protection running. Find it next to the clock.\nA black screen is not locked: press Windows+L when you leave. This slows wear, but cannot rule out burn-in.", ForeColor = Look.Soft }, x, S(672), w, S(46));
            ResumeLayout();
            var area = Screen.FromPoint(Cursor.Position).WorkingArea.Size;       // small screens get scroll bars instead of a window that does not fit
            if (Height > area.Height || Width > area.Width) { AutoScroll = true; AutoScrollMinSize = ClientSize; Size = new Size(Math.Min(Width + S(20), area.Width), Math.Min(Height, area.Height)); }
        }
        void ShowBoot(bool on) { bootQuiet = true; tBoot.Checked = on; bootQuiet = false; }
        /// Back from the Windows page: show what was chosen there.
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); if (bootAsked) ShowBoot(BootOn()); }
        static int Clamp(string v, int lo, int hi) { int n; return int.TryParse(v, out n) ? Math.Max(lo, Math.Min(hi, n)) : lo; }
        static T Put<T>(Control p, T c, int x, int y, int w, int h) where T : Control { c.Bounds = new Rectangle(x, y, w, h); p.Controls.Add(c); return c; }
        Panel Card(int x, int y, int w, int h, string title)
        {
            var p = Put(this, new Panel { BackColor = Look.Card }, x, y, w, h);
            Put(p, new Label { Text = title, Font = new Font("Segoe UI Semibold", 10.5f) }, S(16), S(10), w - S(32), S(26)); return p;
        }
        Toggle Row(Control p, string text, int i, string key, bool def)
        {
            var t = Put(p, new Toggle { Text = text, Checked = key == null ? def : cfg.Get(key, def ? "1" : "0") == "1" }, S(16), S(40 + i * 38), p.Width - S(32), S(34));
            if (key != null) t.CheckedChanged += delegate { cfg.Set(key, t.Checked ? "1" : "0"); Save(); }; return t;
        }
        string LevelText() { return "Dimming: " + Levels[strong] + "  \u25BE"; }
        static Button Btn(string text, bool main) { return Look.Btn(text, main); }
        void CheckFit()
        {
            var s = Screen.FromControl(this);
            using (fit = new FitForm(Signal.Read(s.DeviceName), s.Bounds)) { Push(); try { fit.ShowDialog(this); } finally { fit = null; } } Push();
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); int on = 1; Native.DwmSetWindowAttribute(Handle, 20, ref on, 4); }

        // ----- tray -----
        static Icon MakeIcon(bool paused)
        {
            using (var b = new Bitmap(32, 32)) using (var g = Graphics.FromImage(b))
            {
                Look.Logo(g, new RectangleF(0, 0, 32, 32), paused ? Look.Soft : Color.FromArgb(62, 178, 148), false);
                IntPtr h = b.GetHicon(); try { using (var i = Icon.FromHandle(h)) return (Icon)i.Clone(); } finally { Native.DestroyIcon(h); }
            }
        }
        void BuildTray()
        {
            var m = new ContextMenuStrip(); m.Items.Add("Open", null, delegate { Open(); });
            mBlack = new ToolStripMenuItem("Go black now", null, delegate { engine.BlackNow(1.5); }); m.Items.Add(mBlack);
            mPause = new ToolStripMenuItem("Pause for 1 hour", null, delegate { pauseUntil = Paused ? DateTime.MinValue : DateTime.UtcNow.AddHours(1); Push(); });
            mSkip = new ToolStripMenuItem("Leave this app alone", null, delegate { ToggleSkip(); });
            m.Items.Add(mPause); m.Items.Add(mSkip); m.Items.Add(new ToolStripSeparator()); m.Items.Add("Quit", null, delegate { quitting = true; Close(); });
            m.Opening += delegate
            {
                mPause.Text = Paused ? "Resume protection" : "Pause for 1 hour"; mSkip.Enabled = lastOther.Length > 0;
                mSkip.Text = lastOther.Length == 0 ? "Leave this app alone" : (Leaves(Scene.ExeOf(lastOther)) ? "Protect again: " : "Leave alone: ") + Scene.NameOf(lastOther).Replace("&", "&&");
            };
            tray = new NotifyIcon { Icon = MakeIcon(false), Text = "OLEDRest", Visible = true, ContextMenuStrip = m }; tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Open(); };
        }
        void ToggleSkip()
        {
            string e = Scene.ExeOf(lastOther); if (!Leaves(e)) { AddLeave(lastOther); return; }
            list.Items.Remove(list.Items.Cast<LeaveItem>().First(i => i.Exe == e)); StoreLeave(); Push(); Saved(leaveMsg);
        }
        public void Open() { startHidden = false; Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); }
        protected override void SetVisibleCore(bool v) { if (startHidden && v) { if (!IsHandleCreated) CreateHandle(); v = false; } base.SetVisibleCore(v); }

        // ----- state -----
        bool Paused { get { return fit != null || DateTime.UtcNow < pauseUntil; } }
        void Push()
        {
            if (engine == null) return;
            engine.DimOn = tDim.Checked; engine.GamesOn = tGames.Checked; engine.BlackOn = tBlack.Checked; engine.Strength = Darker[strong];
            engine.AntiCheatOff = tAnti.Checked; engine.Leave = new HashSet<string>(list.Items.Cast<LeaveItem>().Select(i => i.Exe)); cfg.Set("strength", strong.ToString()); Save(); engine.Paused = Paused; tray.Icon = MakeIcon(Paused); tGames.Enabled = tDim.Checked; Tick();
        }
        void Save() { try { cfg.Save(); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

        void Tick()
        {
            var now = DateTime.UtcNow; double min = Math.Min(2, (now - lastTick).TotalMinutes); if (now - lastTick > TimeSpan.FromMinutes(10)) onMinutes = 0; lastTick = now;
            if (engine.Paused != Paused) { engine.Paused = Paused; tray.Icon = MakeIcon(Paused); }
            if (screenOff) { if (offSince.HasValue && now - offSince.Value > TimeSpan.FromMinutes(10)) onMinutes = 0; } else if (!engine.IsBlack) onMinutes += min;
            string front = engine.Scene.FrontPath, fe = Scene.ExeOf(front); if (fe.Length > 0 && fe != "oledrest" && fe != "explorer") lastOther = front;
            if (now.Second % 30 == 0) { cfg.Set("onMinutes", ((int)onMinutes).ToString()); cfg.Set("lastSeen", now.ToString("o")); Save(); Shortcut(); }

            if (tRemind.Checked && !screenOff && !engine.IsBlack && !engine.Scene.AnyFull && onMinutes >= 240)
            {
                onMinutes = 0; tray.ShowBalloonTip(10000, "Your screen has been on for 4 hours", "On your next break, turn it off with the remote and leave it plugged in, so it can run its own panel care.", ToolTipIcon.None);
            }
            if (!Visible) return;
            if (savedOn != null && now - savedAt > TimeSpan.FromSeconds(3)) ResetNotes();
            int n = engine.PatchCount, screens = engine.Watches.Count;
            status.Text = Paused ? "Paused" : !tDim.Checked && !tBlack.Checked ? "Protection is off" : engine.HandsOff ? "Hands off: " + Scene.NameOf(engine.Scene.AntiCheatApp) : screens > 1 ? "Protection is on for " + screens + " screens" : "Protection is on";
            detail.Text = engine.Failures > 5 && engine.Reads == 0 ? "I can't read the screen right now (" + engine.LastError + ")." :
                (n == 0 ? "Nothing is stuck on screen" : n == 1 ? "1 stuck spot dimmed" : n + " stuck spots dimmed") + "  ·  screen on for " + (onMinutes < 60 ? (int)onMinutes + " min" : (onMinutes / 60).ToString("0.0") + " h") + (engine.Scene.LeftAlone.Length > 0 && !engine.HandsOff ? "  ·  leaving " + Scene.NameOf(engine.Scene.LeftAlone) + " alone" : "");
        }

        void Saved(Label l) { ResetNotes(); savedOn = l; savedAt = DateTime.UtcNow; l.Text = "Saved. It is already working."; l.ForeColor = Color.FromArgb(88, 190, 160); }
        void ResetNotes() { if (savedOn == null) return; savedOn.Text = savedOn == liveMsg ? LiveNote : LiveNote2; savedOn.ForeColor = Look.Soft; savedOn = null; }

        // ----- the leave-alone list -----
        sealed class LeaveItem { public string Exe, Name; public override string ToString() { return Name; } }
        void AntiText()
        {
            antiMsg.Text = tAnti.Checked ? "Known ones are found automatically. Then the screen is not read or dimmed. Add your other online games here and play them in full screen." : "Off: OLEDRest now works in these games too. That may be against their rules, so it is at your own risk.";
            antiMsg.ForeColor = tAnti.Checked ? Look.Soft : Color.FromArgb(214, 164, 84);
        }
        void LoadLeave()
        {
            foreach (var p in cfg.Get("leave", "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) { int i = p.IndexOf('|'); if (i > 0) list.Items.Add(new LeaveItem { Exe = p.Substring(0, i), Name = p.Substring(i + 1) }); }
            empty.Visible = list.Items.Count == 0;
        }
        bool Leaves(string exe) { return list.Items.Cast<LeaveItem>().Any(i => i.Exe == exe); }
        void StoreLeave() { cfg.Set("leave", string.Join(";", list.Items.Cast<LeaveItem>().Select(i => i.Exe + "|" + i.Name).ToArray())); empty.Visible = list.Items.Count == 0; Save(); }
        public void AddLeave(string path)
        {
            string e = Scene.ExeOf(path); if (e.Length == 0 || Leaves(e)) return;
            list.Items.Add(new LeaveItem { Exe = e, Name = Scene.NameOf(path).Replace(";", " ").Replace("|", " ").Replace("\r", " ").Replace("\n", " ") }); StoreLeave(); Push(); Saved(leaveMsg);
        }
        void RemoveLeave() { int i = list.SelectedIndex; if (i < 0) return; list.Items.RemoveAt(i); if (list.Items.Count > 0) list.SelectedIndex = Math.Min(i, list.Items.Count - 1); StoreLeave(); Push(); Saved(leaveMsg); }
        void AddMenu(Control at)
        {
            var m = new ContextMenuStrip(); m.Closed += delegate { BeginInvoke((MethodInvoker)m.Dispose); };
            foreach (var p in Win.OpenApps().Where(p => !Leaves(Scene.ExeOf(p))).OrderBy(p => Scene.NameOf(p)).Take(30)) { string q = p; m.Items.Add(Scene.NameOf(p).Replace("&", "&&"), null, delegate { AddLeave(q); }); }
            if (m.Items.Count == 0) m.Items.Add("No other open apps").Enabled = false;
            m.Show(at, new Point(0, at.Height));
        }
        void AddFile()
        {
            using (var o = new OpenFileDialog { Filter = "Programs and games (*.exe)|*.exe", Title = "Choose an app or game to leave alone", CheckFileExists = true }) if (o.ShowDialog(this) == DialogResult.OK) AddLeave(o.FileName);
        }
        void DrawLeave(object o, DrawItemEventArgs e)
        {
            if (e.Index < 0) return; var it = (LeaveItem)list.Items[e.Index]; bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(sel ? Look.Line : Look.Back)) e.Graphics.FillRectangle(b, e.Bounds);
            var r = Rectangle.Inflate(e.Bounds, -S(8), 0); string x = it.Exe + ".exe"; int xw = Math.Min(r.Width / 2, TextRenderer.MeasureText(x, Font).Width);
            TextRenderer.DrawText(e.Graphics, it.Name, Font, new Rectangle(r.X, r.Y, r.Width - xw - S(6), r.Height), Look.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, x, Font, new Rectangle(r.Right - xw, r.Y, xw, r.Height), Look.Soft, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        void ApplyPc()
        {
            Cursor = Cursors.WaitCursor;
            bool page = Store.On && tDark.Checked && !PcSettings.IsDark();       // a Store app may not switch this by itself, so the Windows page for it opens
            try { pc.Apply(tOff.Checked, (int)mins.Value, tDark.Checked && !Store.On, tWall.Checked, tBar.Checked); pcMsg.Text = page ? "Applied. Now choose Dark in the Windows page that opened." : pc.LeftAlone.Length > 0 ? "Applied. Your " + pc.LeftAlone + " background stays: Undo could not bring it back." : "Applied. Undo brings back your old settings."; }
            catch (Exception e) { pcMsg.Text = "Not everything worked: " + e.Message; }
            if (page) Store.Page("colors");
            undo.Visible = pc.CanUndo; Cursor = Cursors.Default;
        }
        void UndoPc()
        {
            Cursor = Cursors.WaitCursor;
            try { pc.Undo(); pcMsg.Text = Store.On && PcSettings.IsDark() ? "Your old settings are back. Dark mode: change it in Windows." : pc.Chosen ? "Your old settings are back. Your new background stays." : "Your old settings are back."; } catch (Exception e) { pcMsg.Text = "Undo did not finish: " + e.Message; }
            undo.Visible = pc.CanUndo; Cursor = Cursors.Default;
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static bool BootOn() { if (Store.On) return Store.StartOn(); using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) if (k == null || k.GetValue("OLEDRest") == null) return false; return !BootBlocked(); }
        /// Switched off in Task Manager or in the Windows settings. Only the person can switch it on again, there.
        static bool BootBlocked()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run")) { var v = k == null ? null : k.GetValue("OLEDRest") as byte[]; return v != null && v.Length > 0 && (v[0] & 1) == 1; }
        }
        /// The app was moved: let Windows start it from its new place.
        public static void FixBoot()
        {
            if (Store.On) return;
            try
            {
                string v; using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) v = k == null ? null : k.GetValue("OLEDRest") as string;
                if (v != null && !File.Exists(v.Split('"').FirstOrDefault(p => p.Trim().Length > 0) ?? "")) SetBoot(true);
            }
            catch (Exception) { }
        }
        static bool SetBoot(bool on)
        {
            if (Store.On) return Store.SetStart(on);
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                if (on) k.SetValue("OLEDRest", "\"" + Application.ExecutablePath + "\" --hidden"); else k.DeleteValue("OLEDRest", false);
            return !on || !BootBlocked();
        }

        void OnSession(object s, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock || e.Reason == SessionSwitchReason.ConsoleDisconnect) engine.Asleep = true;
            if (e.Reason == SessionSwitchReason.SessionUnlock || e.Reason == SessionSwitchReason.ConsoleConnect) engine.Asleep = false;
        }
        void OnDisplay(object s, EventArgs e)
        {
            engine.ScreensChanged(); if (fit == null) return;
            foreach (var q in Screen.AllScreens) if (q.DeviceName == fit.Sig.Device) fit.Follow(q.Bounds);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x218 && m.WParam.ToInt64() == 0x8013)      // screen turned on or off
            {
                bool off = Marshal.ReadInt32(m.LParam, 20) == 0;
                if (off && !screenOff) offSince = DateTime.UtcNow; if (!off && offSince.HasValue && DateTime.UtcNow - offSince.Value > TimeSpan.FromMinutes(10)) onMinutes = 0;
                if (!off) offSince = null; screenOff = off; if (engine != null) engine.ScreenOff = off;
            }
            if (m.Msg == Program.ShowMessage) Open();
            if (m.Msg == 0x312) engine.BlackNow(1);                  // Ctrl+Alt+B
            base.WndProc(ref m);
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
            base.OnFormClosing(e);
        }
        /// Only now it is really over. Windows also asks "may I shut down?", and the person can still say no to that.
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            tick.Stop(); SystemEvents.SessionSwitch -= OnSession; SystemEvents.DisplaySettingsChanged -= OnDisplay; tray.Visible = false; engine.Dispose(); base.OnFormClosed(e);
        }
        public void FlipForTest() { tRemind.Checked = !tRemind.Checked; }
        public void QuitForTest() { quitting = true; Close(); }
    }

    static class Program
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string s);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern bool SetDefaultDllDirectories(uint f);
        public static readonly int ShowMessage = RegisterWindowMessage("OLEDRest.Show");

        [STAThread]
        static void Main(string[] args)
        {
            SetDefaultDllDirectories(0x800);      // Windows' own folder only
            if (Environment.OSVersion.Version.Build < 19041) { MessageBox.Show("OLEDRest needs Windows 11, or Windows 10 version 2004 or newer.", "OLEDRest"); return; }      // older ones cannot leave our own dimming out of the reading
            bool first; using (var one = new Mutex(true, "OLEDRest.One", out first))
            {
                bool hidden = args.Contains("--hidden") || Store.AtSignIn();
                if (!first) { if (!hidden) PostMessage(new IntPtr(0xffff), ShowMessage, IntPtr.Zero, IntPtr.Zero); return; }
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                MainForm.FixBoot();
                Application.Run(new MainForm(Home.Folder(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Path.GetDirectoryName(Application.ExecutablePath)), hidden));
            }
        }
    }
}
