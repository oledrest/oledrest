// Two windows full of everyday cases: what must be dimmed and what must stay bright. Compile together with RealCheck.cs.
// Boards.exe real a|b left|right [folder]     shows one and watches where the installed, running app puts its patches, 6.5 minutes. No picture is read or kept, unless a folder is named: then two pictures of the screen go there. A double click closes it. On a screen smaller than 4K everything is drawn smaller.
// Boards.exe sim a|b [none|dark|light|other]     the same pictures through the app's own rules in seconds, nothing is shown. The last word says what was there for 15 minutes before.
// Boards.exe draw a|b file.png       saves a picture of it
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Drawing2D; using System.Linq; using System.Runtime.InteropServices; using System.Windows.Forms; using OLEDRest;

sealed class Part { public string Name; public Rectangle At, Hole; public bool Dim, Leaves; public int From = 80; public List<Point> Lit = new List<Point>(); public double Best, BestAt = -1, First = -1, Most, Gone = -1; }
abstract class TestBoard
{
    public Bitmap Pic; public List<Part> Parts = new List<Part>(); protected Rectangle[] at; protected int pw, ph; protected Graphics gr; protected Random rnd = new Random(41); protected static readonly Color Dark = Color.FromArgb(24, 24, 28), Ink = Color.FromArgb(205, 205, 210), Cream = Color.FromArgb(252, 248, 238), Black = Color.FromArgb(45, 42, 38);
    protected readonly Font small = new Font("Segoe UI", 21, GraphicsUnit.Pixel), big = new Font("Segoe UI Semibold", 44, GraphicsUnit.Pixel), mid = new Font("Segoe UI", 32, GraphicsUnit.Pixel); readonly Brush faint = new SolidBrush(Color.FromArgb(58, 58, 60)); protected string[] title;
    protected TestBoard(int w, int h) { Pic = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); gr = Graphics.FromImage(Pic); gr.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; const int gap = 112, side = 70; pw = (w - 2 * side - gap) / 2; ph = (h - 2 * side - 2 * gap) / 3; at = Enumerable.Range(0, 6).Select(i => new Rectangle(side + i % 2 * (pw + gap), side + i / 2 * (ph + gap), pw, ph)).ToArray(); }
    protected static Bitmap Blur(int w, int h, int n, int lo, int hi, int seed) { var b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); var r = new Random(seed); using (var s = new Bitmap(n, n)) { for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) s.SetPixel(x, y, Color.FromArgb(r.Next(lo, hi), r.Next(lo, hi), r.Next(lo, hi))); using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(s, new Rectangle(-20, -20, w + 40, h + 40)); } } return b; }
    protected void Copy(Bitmap b, Rectangle to, int top) { gr.DrawImage(b, to, new Rectangle(0, top, to.Width, to.Height), GraphicsUnit.Pixel); }
    public void Draw(double now, double move) { gr.ResetClip(); gr.Clear(Color.FromArgb(12, 12, 13)); for (int i = 0; i < 6; i++) gr.DrawString((i + 1) + "  " + title[i], small, faint, at[i].Left, at[i].Top - 34); Paint(now, now > move, now - move); }
    protected abstract void Paint(double now, bool go, double since);
    /// Remembers the middles of all 8x8 fields that hold a part of a letter or icon.
    public void FindLetters() { foreach (var p in Parts.Where(q => q.Dim)) for (int y = p.At.Top / 8 * 8 + 8; y + 8 <= p.At.Bottom; y += 8) for (int x = p.At.Left / 8 * 8 + 8; x + 8 <= p.At.Right; x += 8) { int s = 0; for (int j = 1; j < 8; j += 2) for (int i = 1; i < 8; i += 2) { var c = Pic.GetPixel(x + i, y + j); s += Math.Max(c.R, Math.Max(c.G, c.B)); } if (s / 16 >= p.From) p.Lit.Add(new Point(x + 4, y + 4)); } }
}
sealed class BoardA : TestBoard
{
    readonly Bitmap still, roll, light, lightRoll, faintText, photo; readonly Rectangle logo; readonly int[][] balls; readonly Font logoFont = new Font("Segoe UI Black", 50, GraphicsUnit.Pixel); double nextRoll = 5, nextLight = 7; int rollTop, lightTop;
    public BoardA(int w, int h) : base(w, h)
    {
        title = new[] { "still text on dark", "dark page, scrolled now and then", "light page, still", "light page, scrolled now and then", "film with a still logo", "faint text and a still photo" };
        still = RealCheck.Page(pw, 6000, Dark, Ink, 1); roll = RealCheck.Page(pw, 6000, Dark, Ink, 2); light = RealCheck.Page(pw, ph, Cream, Black, 3); lightRoll = RealCheck.Page(pw, 6000, Cream, Black, 4); faintText = RealCheck.Page(pw / 2 - 30, ph, Color.FromArgb(16, 16, 18), Color.FromArgb(54, 54, 56), 5); photo = Blur(pw / 2 - 30, ph, 9, 60, 240, 9);
        logo = new Rectangle(at[4].Right - 210, at[4].Top + 34, 170, 64); balls = Enumerable.Range(0, 26).Select(i => new[] { rnd.Next(pw), rnd.Next(ph), rnd.Next(60, 260), rnd.Next(40, 200), rnd.Next(-9, 10), rnd.Next(-5, 6), rnd.Next(10, 150), rnd.Next(10, 130), rnd.Next(10, 150) }).ToArray();
        Parts.Add(new Part { Name = title[0], At = at[0], Dim = true, Leaves = true }); for (int i = 1; i < 6; i++) Parts.Add(new Part { Name = title[i] + (i == 4 ? " (the film)" : ""), At = at[i], Hole = i == 4 ? Rectangle.Inflate(logo, 80, 80) : Rectangle.Empty }); Parts.Add(new Part { Name = "the still logo on the film", At = logo, Dim = true, Leaves = true, From = 200 });
    }
    protected override void Paint(double now, bool go, double since)
    {
        if (now > nextRoll) { nextRoll = now + rnd.Next(3, 16); rollTop = (rollTop + rnd.Next(60, 420)) % 5000; } if (now > nextLight) { nextLight = now + rnd.Next(3, 40); lightTop = (lightTop + rnd.Next(60, 420)) % 5000; }
        Copy(still, at[0], go ? (int)(since * 60) % 5000 : 0); Copy(roll, at[1], rollTop); Copy(light, at[2], 0); Copy(lightRoll, at[3], lightTop);
        gr.SetClip(at[4]); gr.Clear(Color.FromArgb(40 + (int)(20 * Math.Sin(now / 3)), 50, 60)); double f = now * 15; foreach (var b in balls) using (var q = new SolidBrush(Color.FromArgb(b[6], b[7], b[8]))) gr.FillRectangle(q, at[4].Left + (int)(((b[0] + b[4] * f) % (pw + 300) + pw + 300) % (pw + 300)) - 300, at[4].Top + (int)(((b[1] + b[5] * f) % (ph + 200) + ph + 200) % (ph + 200)) - 200, b[2], b[3]);
        if (!go) gr.DrawString("TV 1", logoFont, Brushes.White, logo.Left, logo.Top - 6); gr.ResetClip(); gr.DrawImageUnscaled(faintText, at[5].Left, at[5].Top); gr.DrawImageUnscaled(photo, at[5].Right - photo.Width, at[5].Top);
    }
}
sealed class BoardB : TestBoard
{
    readonly Bitmap editor, grey, soon, light, chat, cover, film; readonly Rectangle textArea, counter, icons, bar, art, song, run, subs; string count = "4071"; double nextCount = 1; static readonly Color[] hues = { Color.FromArgb(66, 133, 244), Color.FromArgb(29, 185, 84), Color.FromArgb(234, 88, 60), Color.FromArgb(250, 190, 40), Color.FromArgb(150, 100, 240), Color.FromArgb(0, 180, 200) };
    public BoardB(int w, int h) : base(w, h)
    {
        title = new[] { "editor: blinking cursor, ticking counter", "app icons, and a grey side bar", "dark page that turns light later", "chat, a new line every 20 seconds", "music player", "paused film with subtitles" };
        editor = RealCheck.Page(pw, 5000, Dark, Ink, 21); grey = RealCheck.Page(pw, 5000, Color.FromArgb(60, 60, 64), Color.White, 22); soon = RealCheck.Page(pw, ph, Dark, Ink, 23); light = RealCheck.Page(pw, ph, Cream, Black, 24); chat = RealCheck.Page(pw, 9000, Dark, Ink, 25); cover = Blur(300, 300, 7, 60, 240, 31); film = Blur(pw, ph, 7, 12, 62, 32); int iconH = 150;
        textArea = new Rectangle(at[0].X, at[0].Y, pw, ph - 190); counter = new Rectangle(at[0].Right - 190, at[0].Bottom - 70, 170, 60); icons = new Rectangle(at[1].X, at[1].Y, pw, iconH); bar = new Rectangle(at[1].X, at[1].Y + iconH + 90, pw, ph - iconH - 90); art = new Rectangle(at[4].X + 20, at[4].Y + 20, 300, 300); song = new Rectangle(at[4].X + 420, at[4].Y + 60, pw - 440, 160); run = new Rectangle(at[4].X + 60, at[4].Bottom - 130, pw - 120, 100); subs = new Rectangle(at[5].X + 60, at[5].Bottom - 130, pw - 120, 110);
        Parts.AddRange(new[] { new Part { Name = "text of an editor with a blinking cursor", At = textArea, Dim = true, Leaves = true }, new Part { Name = "a counter that ticks every second", At = counter }, new Part { Name = "app icons that stay", At = icons, Dim = true }, new Part { Name = "white text on a grey side bar", At = bar, Dim = true, From = 105 }, new Part { Name = "dark page that turns light", At = at[2], Dim = true, Leaves = true },
            new Part { Name = "chat with a new line every 20 seconds", At = at[3] }, new Part { Name = "cover picture of a music player", At = art }, new Part { Name = "song title that stays", At = song, Dim = true, Leaves = true }, new Part { Name = "sound bars that jump", At = run }, new Part { Name = "subtitles of a paused film", At = subs, Dim = true, Leaves = true } });
    }
    protected override void Paint(double now, bool go, double since)
    {
        using (var d = new SolidBrush(Dark)) foreach (int i in new[] { 0, 1, 4 }) gr.FillRectangle(d, at[i]);
        Copy(editor, textArea, go ? (int)(since * 60) : 0); if ((int)(now * 2) % 2 == 0) gr.FillRectangle(Brushes.White, textArea.X + 300, textArea.Y + 60, 3, 32); if (now > nextCount) { nextCount = now + 1; count = rnd.Next(1000, 9999).ToString(); } gr.DrawString(count, big, Brushes.White, counter.X, counter.Y - 6);
        for (int i = 0; i < 6; i++) using (var q = new SolidBrush(hues[i])) { gr.FillEllipse(q, icons.X + 30 + i * 118, icons.Y + 38, 72, 72); gr.FillRectangle(Brushes.White, icons.X + 54 + i * 118, icons.Y + 66, 24, 14); }
        Copy(grey, bar, 0); Copy(go ? light : soon, at[2], 0); Copy(chat, at[3], 42 * (int)(now / 20)); gr.DrawImageUnscaled(cover, art.X, art.Y); gr.DrawString(go ? "Another song" : "Quiet evening", big, Brushes.White, song.X, song.Y); gr.DrawString(go ? "Someone else entirely" : "The still ones", mid, Brushes.LightGray, song.X + (go ? 60 : 0), song.Y + 70); for (int i = 0; i < 14; i++) gr.FillRectangle(Brushes.White, run.X + i * 46, run.Y + rnd.Next(0, 65), 26, 35);
        gr.DrawImageUnscaled(film, at[5].X, at[5].Y); if (!go) { gr.DrawString("Stay here until someone comes back.", mid, Brushes.White, subs.X, subs.Y); gr.DrawString("Nobody is going to touch it.", mid, Brushes.White, subs.X + 40, subs.Y + 48); }
    }
}
static class Boards
{
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint f); static int bad; static void Check(string w, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + w); if (!ok) bad++; }
    const double Move = 350, CloseAt = Move + 22;

    /// One look at the patches. "covers" tells whether a dot of the board lies under one; "soft" is stricter for things that must stay bright.
    static void Look(TestBoard b, double now, Func<Point, bool> covers, Func<Point, bool> soft)
    {
        foreach (var p in b.Parts)
            if (p.Dim) { double c = 100.0 * p.Lit.Count(covers) / Math.Max(1, p.Lit.Count); if (now <= Move && c > p.Best + 0.5) { p.Best = c; p.BestAt = now; } if (now > Move && p.Gone < 0 && c < 5) p.Gone = now - Move; }
            else if (now <= Move) { int n = 0, c = 0; for (int y = p.At.Top + 4; y < p.At.Bottom; y += 8) for (int x = p.At.Left + 4; x < p.At.Right; x += 8) { var q = new Point(x, y); if (p.Hole.Contains(q)) continue; n++; if (soft(q)) c++; } double a = 100.0 * c / Math.Max(1, n); if (a > 1) { if (p.First < 0) p.First = now; p.Most = Math.Max(p.Most, a); } }
    }
    static void Report(TestBoard b, double clear, double late)
    {
        foreach (var p in b.Parts) if (p.Dim) Check("must be dimmed: " + p.Name + ": " + p.Best.ToString("0") + "% of it, after " + p.BestAt.ToString("0") + " s", p.Best >= 80 && p.BestAt <= late); else Check("must stay bright: " + p.Name + (p.First < 0 ? "" : ", but " + p.Most.ToString("0") + "% of it from " + p.First.ToString("0") + " s"), p.First < 0);
        foreach (var p in b.Parts.Where(q => q.Leaves && q.Best > 5)) Check("it changes: " + p.Name + ": bright again after " + p.Gone.ToString("0") + " s", p.Gone >= 0 && p.Gone <= 10); Check("the window closes: no patch left behind after " + clear.ToString("0") + " s", clear >= 0 && clear <= 12); Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED");
    }
    static TestBoard Make(string which, int w, int h) { return which == "a" ? (TestBoard)new BoardA(w, h) : new BoardB(w, h); }

    static int Sim(string which, string history)
    {
        try { System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal; } catch (Exception) { }
        const int W = 480, H = 270, X = 240, bw = 1920, bh = 2080; var b = Make(which, bw, bh); b.Draw(0.6, Move); b.FindLetters(); var other = history == "other" ? Make(which == "a" ? "b" : "a", bw, bh) : null; var pic = new byte[W * H * 4]; var raw = new byte[bw * 4]; var sum = new int[bw / 8 * 3]; var noise = new Random(3); var d = new Detector(); var on = new List<Zone>(); double clear = -1;
        Action<Bitmap> put = delegate(Bitmap m) { var l = m.LockBits(new Rectangle(0, 0, bw, bh), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); for (int y = 0; y < bh / 8; y++) { Array.Clear(sum, 0, sum.Length); for (int j = 0; j < 8; j++) { Marshal.Copy(l.Scan0 + (y * 8 + j) * l.Stride, raw, 0, raw.Length); for (int x = 0; x < bw; x++) for (int c = 0; c < 3; c++) sum[x / 8 * 3 + c] += raw[x * 4 + c]; } for (int x = 0; x < bw / 8; x++) for (int c = 0; c < 3; c++) pic[(y * W + X + x) * 4 + c] = (byte)(sum[x * 3 + c] / 64); } m.UnlockBits(l); };
        Action<int> flat = delegate(int v) { for (int i = 0; i < pic.Length; i++) pic[i] = (byte)v; };
        Action step = delegate { for (int i = 0; i < pic.Length; i++) if ((i & 3) != 3) pic[i] = (byte)Math.Max(0, Math.Min(255, pic[i] + noise.Next(-2, 3))); d.Add(pic, 4); var gone = new List<Zone>(); var more = Engine.Choose(d, on, false, z => true, gone); on.RemoveAll(gone.Contains); on.AddRange(more); };
        Func<Point, float> mask = delegate(Point q) { int x = X + q.X / 8, y = q.Y / 8; float v = 0; foreach (var z in on) if (z.Cells.Contains(x, y)) v = Math.Max(v, z.Mask[(y - z.Cells.Y) * z.Cells.Width + x - z.Cells.X]); return v; };
        if (history != "none") for (double t = 0; t < 900; t += 4) { flat(history == "light" ? 245 : 24); if (other != null) { other.Draw(t % 340, 1e9); put(other.Pic); } step(); }
        for (double t = 0; t < CloseAt; t += 4) { flat(24); b.Draw(t, Move); put(b.Pic); step(); if (t > 0) Look(b, t, q => mask(q) > 0.5f, q => mask(q) > 0.25f); }
        for (double t = 0; t < 40; t += 4) { flat(history == "light" ? 245 : 24); if (other != null) put(other.Pic); step(); if (clear < 0 && on.Count(z => z.Cells.Right > X) == 0) clear = t; }
        Console.WriteLine("board " + which + ", before it: " + history); Report(b, clear, 320); return bad;
    }

    [STAThread] static int Main(string[] args)
    {
        if (args[0] == "draw") { var t = Make(args[1], 1920, 2080); t.Draw(0.6, Move); t.Pic.Save(args[2]); return 0; }
        if (args[0] == "sim") return Sim(args[1], args.Length > 2 ? args[2] : "none");
        var scr = Screen.PrimaryScreen; var wa = scr.WorkingArea; var form = new RealCheck.Board { Bounds = new Rectangle(wa.Left + (args[2] == "left" ? 0 : wa.Width / 2), wa.Top, wa.Width / 2, wa.Height) }; double f = Math.Max(1, 1920.0 / form.Width); var b = Make(args[1], (int)(form.Width * f), (int)(form.Height * f)); form.Pic = f > 1 ? new Bitmap(form.Width, form.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb) : b.Pic; Action fit = delegate { if (f > 1) using (var g = Graphics.FromImage(form.Pic)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half; g.CompositingMode = CompositingMode.SourceCopy; g.DrawImage(b.Pic, new Rectangle(Point.Empty, form.Size)); } }; fit(); b.Draw(0.6, Move); b.FindLetters();
        var none = new HashSet<string>(); if (Scene.Scan(new[] { scr.Bounds }, none, AntiCheat.Is).AntiCheatApp.Length > 0) { Console.WriteLine("NOT RUN: a game with anti-cheat is open"); return 4; } if (System.Diagnostics.Process.GetProcessesByName("OLEDRest").Length == 0) { Console.WriteLine("NOT RUN: OLEDRest is not open"); return 5; }
        Action<string> shot = delegate(string n) { if (args.Length > 3) using (var m = new Bitmap(scr.Bounds.Width, scr.Bounds.Height)) using (var g = Graphics.FromImage(m)) { g.CopyFromScreen(scr.Bounds.Location, Point.Empty, m.Size); foreach (var r in RealCheck.Patches()) g.DrawRectangle(Pens.Red, r); m.Save(System.IO.Path.Combine(args[3], n)); } }; bool shown = false; var left = new List<Rectangle>();
        bool closed = false; form.FormClosed += delegate { closed = true; }; SetThreadExecutionState(0x80000003); form.Show(); var clock = System.Diagnostics.Stopwatch.StartNew(); double now = 0, nextList = 0, nextScan = 5, clear = -1; int full = 0, top = 0; string stopped = ""; var before = new List<Rectangle>();
        while (now < CloseAt + 16)
        {
            now = clock.Elapsed.TotalSeconds; Application.DoEvents(); if (closed && now < CloseAt) { stopped = "the window was closed after " + now.ToString("0") + " s"; break; } if (!closed && now < CloseAt) { b.Draw(now, Move); fit(); form.Invalidate(); } else if (!closed) form.Close();
            if (now >= nextScan) { nextScan = now + 4; RealCheck.Raise(); var sc = Scene.Scan(new[] { scr.Bounds }, none, AntiCheat.Is); if (sc.AntiCheatApp.Length > 0) { stopped = "a game with anti-cheat was opened"; break; } full = sc.AnyFull ? full + 1 : 0; if (full >= 2) { stopped = "a full-screen app was opened"; break; } }
            if (now >= nextList)
            {
                // Only patches that lie mostly on the window. The one of the taskbar just touches it.
                nextList = now + 1; var ps = RealCheck.Patches(); top = Math.Max(top, ps.Count); var mine = ps.Where(p => { var o = Rectangle.Intersect(form.Bounds, p); return o.Width * o.Height * 2 > p.Width * p.Height; }).ToList(); if (closed) { left = mine.Where(before.Contains).ToList(); clear = left.Count > 0 ? -1 : clear < 0 ? now - CloseAt : clear; continue; }
                if (!shown && now > Move - 5) { shown = true; shot("board-" + args[1] + ".png"); }
                before = mine; var near = mine.Select(z => { z.Offset(-form.Left, -form.Top); return new Rectangle((int)(z.X * f), (int)(z.Y * f), (int)(z.Width * f), (int)(z.Height * f)); }).ToList(); Look(b, now, q => near.Any(z => Rectangle.Inflate(z, -20, -20).Contains(q)), q => near.Any(z => Rectangle.Inflate(z, -40, -40).Contains(q)));
            }
            System.Threading.Thread.Sleep(45);
        }
        shot("after-" + args[1] + ".png"); foreach (var r in left) Console.WriteLine("      still there: " + r);
        if (!closed) form.Close(); SetThreadExecutionState(0x80000000); Console.WriteLine("      board " + args[1] + ", watched " + now.ToString("0") + " s, at most " + top + " patches at a time" + (stopped.Length > 0 ? ", STOPPED: " + stopped : "")); if (stopped.Length > 0) { Console.WriteLine("NOT COMPLETE"); return 6; } Report(b, clear, 335); return bad;
    }
}
