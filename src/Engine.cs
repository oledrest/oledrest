// Decides when to look at each screen, what to dim and when to go black.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace OLEDRest
{
    /// Everything the app knows about one connected screen.
    sealed class Watch
    {
        public string Name; public Rectangle Bounds; public ScreenReader Reader; public Detector Det; public Patches Patches; public BlackScreen Black;
        public readonly List<Zone> Zones = new List<Zone>(); public double Still, LastRead, Next; public int FailRow; public bool Gdi; public double TryAgain;
        public Rectangle Pixels(Rectangle c)
        {
            double sx = Bounds.Width / (double)Reader.W, sy = Bounds.Height / (double)Reader.H;
            return Rectangle.FromLTRB(Bounds.X + (int)(c.Left * sx), Bounds.Y + (int)(c.Top * sy), Bounds.X + (int)(c.Right * sx), Bounds.Y + (int)(c.Bottom * sy));
        }
    }

    sealed class Engine : IDisposable
    {
        // Timings. Tests shorten these.
        public double DesktopEvery = 4, GameEvery = 10, BlackAfter = 150, BlackAfterWithSound = 600, QuietFor = 20, NeedSeconds = 180, TextSeconds = 300, FadeIn = 40, SlowFor = 60;
        public Func<double> Idle; readonly SonyPads pads;
        public Func<bool> Sound = Native.SoundPlaying;
        public Func<string, bool> InCall = Busy.Now;
        public Func<string, bool> HasAntiCheat = AntiCheat.Is;

        // Choices, set by the window.
        public volatile bool DimOn = true, GamesOn = true, BlackOn = true, AntiCheatOff = true, Paused, Asleep, ScreenOff;
        public double Strength = 0.30;
        public HashSet<string> Leave = new HashSet<string>();      // replaced as a whole, never edited in place

        public int Reads, Failures; public double LastReadMs; public string LastError = "";
        public Scene Scene = new Scene(); public bool HandsOff;
        public List<Watch> Watches = new List<Watch>();            // replaced as a whole
        public bool IsBlack { get { return Watches.Any(w => w.Black != null); } }
        public int PatchCount { get { return Watches.Sum(w => w.Patches.Count); } }

        readonly Control ui; readonly Thread thread; volatile bool stop, rebuild = true, askBlack;
        readonly AutoResetEvent wake = new AutoResetEvent(false); double grace, liftedAt = -10, blackAt, seenInput, nextScan, lastSound = -1e9, nextEar; bool byHand; Point anchor, lastPos;

        public Engine(Control window)
        {
            ui = window; var h = ui.Handle; SonyPads p = null; ui.Invoke((MethodInvoker)delegate { p = new SonyPads(); }); pads = p;
            Idle = delegate { return Math.Min(pads.IdleSeconds, Math.Min(Native.IdleSeconds(), Native.PadIdleSeconds())); };
            thread = new Thread(Loop) { IsBackground = true, Name = "watch" };       // normal priority: with a lower one it never got its turn while something kept all cores busy
        }
        public void Start() { thread.Start(); }
        /// Another strength was chosen: patches that are already there change right away. Call it on the window thread, where they live.
        public void Repaint() { foreach (var w in Watches) w.Patches.Repaint(Strength); }
        /// The person asked for black. It stays until they touch something, whatever is on screen. Asking again brings the picture back.
        public void BlackNow(double ignoreInputFor) { grace = ignoreInputFor; askBlack = true; wake.Set(); }
        /// A screen was connected, removed or changed.
        public void ScreensChanged() { rebuild = true; }

        void Build()
        {
            // Windows also reports a change when only the refresh rate is new, for example when a game starts. Then nothing is forgotten.
            var all = Screen.AllScreens; var list = new List<Watch>(); var kept = Watches.Where(o => all.Any(s => s.DeviceName == o.Name && s.Bounds == o.Bounds)).ToList();
            foreach (var w in Watches) { if (!kept.Contains(w)) Clear(w); w.Reader.Dispose(); }
            // Set up the graphics part now, so it never happens in the middle of a game. But only where the screen may be read at all.
            var see = Paused || Asleep ? null : Scene.Scan(all.Select(s => s.Bounds).ToArray(), Leave, HasAntiCheat); if (see != null && AntiCheatOff && see.AntiCheatApp.Length > 0) see = null;
            for (int i = 0; i < all.Length; i++)
            {
                var s = all[i];
                var r = new ScreenReader(s.DeviceName, s.Bounds); var w = kept.FirstOrDefault(o => o.Name == s.DeviceName);
                if (w != null) { w.Reader = r; w.FailRow = 0; w.Gdi = false; }
                else
                {
                    w = new Watch { Name = s.DeviceName, Bounds = s.Bounds, Reader = r, Det = new Detector(r.W, r.H) { NeedSeconds = NeedSeconds, TextSeconds = TextSeconds } };
                    OnUi(delegate { w.Patches = new Patches { FadeIn = FadeIn }; });
                }
                if (see != null && !see.Screens[i].LeaveAll) try { r.Read(); } catch (Exception e) { LastError = e.Message; }
                list.Add(w);
            }
            Watches = list;
        }

        void Loop()
        {
            var clock = Stopwatch.StartNew(); IntPtr wnd = IntPtr.Zero; bool cursor = true;
            while (!stop)
            {
                wake.WaitOne(IsBlack ? 60 : 200);
                try
                {
                    double now = clock.Elapsed.TotalSeconds, idle = Idle();
                    if (rebuild) { rebuild = false; Build(); nextScan = 0; }
                    if (askBlack)
                    {
                        askBlack = false;
                        if (byHand) { byHand = false; LiftAll(now); }
                        else if (now - liftedAt > 1) { byHand = true; blackAt = now; nextScan = 0; }      // its first key may just have lifted the black: then it meant "come back"
                    }
                    if (Watches.Any(w => w.Black != null && w.Black.Clicked)) { byHand = false; LiftAll(now); }       // a click took it away already
                    if (byHand && !Asleep)
                    {
                        if (Touched(now, idle)) { byHand = false; LiftAll(now); }
                        else
                        {
                            if (now >= nextScan) { ScanNow(now); if (HandsOff) { byHand = false; ClearAll(); continue; } Ears(idle); }
                            foreach (var w in Watches) if (w.Black == null) Cover(w); continue;
                        }
                    }
                    if (idle < 1.0) LiftAll(now);
                    if (Paused || Asleep) { ClearAll(); nextScan = 0; byHand = false; Ears(0); continue; }
                    if (ScreenOff) { foreach (var w in Watches) { w.LastRead = w.Still = 0; w.Next = now + 0.5; } Ears(0); continue; }       // nothing to see and nothing wears. What was learned stays.

                    IntPtr f = Win.GetForegroundWindow(); bool cv = Native.CursorVisible();
                    if (f != wnd || now >= nextScan)
                    {
                        ScanNow(now); Ears(HandsOff ? 0 : idle);
                        // Something probably changed on screen, so check soon instead of waiting.
                        if (f != wnd) { wnd = f; foreach (var w in Watches) w.Next = Math.Min(w.Next, now + 0.4); }
                    }
                    if (HandsOff) { ClearAll(); continue; }          // an anti-cheat game is visible: do nothing at all, on any screen

                    // Listen for a while before going black, so that one quiet moment in a film is not taken for silence.
                    if (BlackOn && now >= nextEar && idle > BlackAfter - QuietFor - 2 && Watches.Any(w => w.Black == null && w.Still > 0)) { nextEar = now + 1; if (Sound()) lastSound = now; }

                    for (int i = 0; i < Watches.Count && !stop; i++)
                    {
                        var w = Watches[i]; var v = Scene.Screens[i];
                        if (v.LeaveAll) { Clear(w); w.LastRead = w.Still = 0; w.Next = now + 1; continue; }
                        if (v.LeaveAreas.Count > 0) { if (w.Black != null) Lift(w); Drop(w, w.Zones.Where(z => Touches(w, v, z)).ToList()); }
                        if (cv != cursor && v.Full && w.Zones.Count > 0) w.Next = Math.Min(w.Next, now + 0.4);      // a menu opened or closed
                        if (now >= w.Next) Look(w, v, now, idle);
                    }
                    cursor = cv;
                }
                catch (InvalidOperationException) { if (stop) return; }
                catch (Exception e) { LastError = e.Message; }
            }
        }

        void ScanNow(double now)
        {
            Scene = Scene.Scan(Watches.Select(w => w.Bounds).ToArray(), Leave, HasAntiCheat); nextScan = now + 1;
            HandsOff = AntiCheatOff && Scene.AntiCheatApp.Length > 0;
        }
        /// PlayStation controllers are only listened to when the rest is quiet and the picture stands still.
        void Ears(double idle)
        {
            bool on = idle > 20 && (IsBlack || (BlackOn && Watches.Any(w => w.Still > 20)));
            if (on != pads.Listening) OnUi(delegate { pads.Listen(on); });
        }
        /// A key, a click or a real mouse movement. A desk that shakes the mouse by a hair does not count.
        bool Touched(double now, double idle)
        {
            var c = Cursor.Position; if (now - blackAt < grace) { anchor = lastPos = c; seenInput = now; return false; }
            if (idle > 1 || now - idle <= seenInput + 0.05) return false;
            seenInput = now - idle; bool hair = c != lastPos && Math.Abs(c.X - anchor.X) < 12 && Math.Abs(c.Y - anchor.Y) < 12; lastPos = c; return !hair;
        }

        void Look(Watch w, ScreenView v, double now, double idle)
        {
            w.Next = now + (v.Full ? GameEvery : DesktopEvery);
            if (!DimOn && !BlackOn) { Clear(w); return; }
            if (v.Full && !GamesOn && idle < BlackAfter / 2) { Clear(w); w.LastRead = w.Still = 0; return; }      // hands off while you play

            var sw = Stopwatch.StartNew(); bool ok = Read(w, now); LastReadMs = sw.Elapsed.TotalMilliseconds;
            if (!ok) { Failures++; if (++w.FailRow >= 2) { Clear(w); w.LastRead = w.Still = 0; } return; }
            w.FailRow = 0; Reads++;
            double dt = w.LastRead > 0 ? Math.Min(now - w.LastRead, GameEvery * 3) : 0; w.LastRead = now;
            w.Det.Add(w.Reader.Rgb, dt);
            if (w.Black == null) { if (DimOn && (GamesOn || !v.Full)) UpdateZones(w, v); else Clear(w); }
            UpdateBlack(w, v, idle, dt);
        }

        bool Read(Watch w, double now)
        {
            if (w.Gdi)      // the slow way. Look now and then whether the fast one works again.
            {
                if (now >= w.TryAgain) { w.TryAgain = now + SlowFor; if (w.Reader.Read() == Grab.Ok) { w.Gdi = false; return true; } }
                bool ok = w.Reader.ReadGdi(); if (!ok) w.Gdi = false; return ok;
            }
            if (w.Reader.Read() == Grab.Ok) return true;
            LastError = w.Reader.LastError; if (w.FailRow >= 5) { w.Gdi = true; w.TryAgain = now + SlowFor; }
            return false;
        }

        static bool Touches(Watch w, ScreenView v, Zone z) { var r = w.Pixels(z.Cells); return v.LeaveAreas.Any(a => a.IntersectsWith(r)); }

        void Drop(Watch w, List<Zone> gone) { if (gone.Count == 0) return; foreach (var g in gone) w.Zones.Remove(g); OnUi(delegate { w.Patches.Remove(gone); }); }

        void UpdateZones(Watch w, ScreenView v)
        {
            var gone = new List<Zone>(); var fresh = Choose(w.Det, w.Zones, v.Full, n => !Touches(w, v, n), gone); Drop(w, gone);
            if (fresh.Count == 0) return; w.Zones.AddRange(fresh);
            OnUi(delegate { w.Patches.Add(fresh.Select(z => new DimPatch(z, w.Pixels(z.Cells), Strength))); });
        }
        const double FullArea = 0.35;       // in full screen, patches over text take at most this part of it. Enough for the side bar of an app
        /// Decides which patches leave and which new ones come. Shows nothing itself, so it can be tested on its own.
        public static List<Zone> Choose(Detector d, List<Zone> zones, bool full, Func<Zone, bool> free, List<Zone> gone)
        {
            d.Desktop = !full; d.Calm = full ? 20 : 8; gone.AddRange(zones.Where(z => !d.StillThere(z))); var stay = zones.Except(gone).ToList();
            var fresh = d.Find().Where(n => !stay.Any(o => o.Text ? d.Under(o, n) > 0.3 : Overlap(o, n)) && free(n)).Take(Math.Max(0, 10 - stay.Count(z => !z.Text))).ToList();
            // Over games and films at most 10 patches in all, because many could cost speed there. Logos and bars go first, text makes room for them.
            if (full)
            {
                int room = 10 - fresh.Count - stay.Count(z => !z.Text); double area = 0; foreach (var z in stay.Where(z => z.Text).OrderByDescending(z => z.Score).ToList())
                { double a = z.Mask.Sum() / (double)d.Size; if (room > 0 && area + a <= FullArea + 0.0001) { room--; area += a; } else { gone.Add(z); stay.Remove(z); } }
            }
            var have = stay.Concat(fresh).ToList(); double used = have.Where(z => z.Text).Sum(z => (double)z.Mask.Sum()) / d.Size;
            fresh.AddRange(d.FindText(have, (full ? 10 - have.Count : 24 - have.Count(z => z.Text)), (full ? FullArea : 1) - used).Where(free).ToList());
            return fresh;
        }
        static bool Overlap(Zone a, Zone b)
        {
            var i = Rectangle.Intersect(a.Cells, b.Cells);
            return i.Width * (double)i.Height > 0.3 * Math.Min(a.Cells.Width * a.Cells.Height, b.Cells.Width * b.Cells.Height);
        }

        void UpdateBlack(Watch w, ScreenView v, double idle, double dt)
        {
            if (w.Det.Changed > 0.01) { w.Still = 0; if (w.Black != null) Lift(w); return; }     // the picture is moving: a film, a cutscene
            w.Still += dt;
            if (!BlackOn || w.Black != null || v.LeaveAreas.Count > 0 || idle < BlackAfter || w.Still < BlackAfter || w.Det.Brightness < 8) return;
            if (InCall(v.FullApp)) return;
            if (w.LastRead - lastSound < QuietFor)
            {
                if (!v.Full) return;                                        // a protected film in a window can look like a still picture
                if (w.Still < BlackAfterWithSound || idle < BlackAfterWithSound) return;
            }
            Cover(w);
        }
        void Cover(Watch w) { OnUi(delegate { var b = new BlackScreen(w.Bounds); b.Show(); b.Raise(); w.Black = b; }); }
        void LiftAll(double now) { foreach (var w in Watches) if (w.Black != null) { Lift(w); w.Next = now + 0.5; liftedAt = now; } }
        void Lift(Watch w) { w.Still = 0; OnUi(delegate { if (w.Black != null) { w.Black.Close(); w.Black = null; } }); }
        void Clear(Watch w)
        {
            if (w.Black != null) Lift(w);
            if (w.Zones.Count == 0) return; w.Zones.Clear(); OnUi(delegate { w.Patches.ClearNow(); });
        }
        void ClearAll() { foreach (var w in Watches) { Clear(w); w.LastRead = w.Still = 0; } }

        void OnUi(MethodInvoker a) { if (!stop && ui.IsHandleCreated) ui.Invoke(a); }

        public void Dispose()
        {
            stop = true; wake.Set(); pads.Dispose();
            foreach (var w in Watches) { if (w.Black != null) { w.Black.Close(); w.Black = null; } w.Patches.Dispose(); }
            if (!thread.IsAlive || thread.Join(1500)) foreach (var w in Watches) w.Reader.Dispose();     // never pull it away while it is still reading
        }
    }
}
