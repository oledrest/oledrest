// Clicks through the screen check with a pretend display. The window is placed outside the visible screens and no display setting is changed.
using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.Linq; using System.Windows.Forms; using OLEDRest;
static class FitTest
{
    static int bad; static void Check(string w, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + w); if (!ok) bad++; }
    static void Wait(double s) { var c = Stopwatch.StartNew(); while (c.Elapsed.TotalSeconds < s) { Application.DoEvents(); System.Threading.Thread.Sleep(5); } }
    static Signal Fake(int w, int h, int hz) { return new Signal { Device = "none", Maker = "SAM", Hdmi = true, Now = new Mode(w, h, hz), Native = new Size(3840, 2160), Offered = new List<Mode> { new Mode(1920, 1080, 60), new Mode(3840, 2160, 60), new Mode(3840, 2160, 120) } }; }
    [STAThread] static int Main(string[] a)
    {
        Application.EnableVisualStyles(); var log = new List<string>(); bool accept = true;
        Func<int, int, FitForm> open = delegate(int w, int h) { var f = new FitForm(Fake(1920, 1080, 60), new Rectangle(-30000, 0, w, h)) { Wait = 2 }; f.Set = delegate(Mode m, uint how) { log.Add(m.W + "@" + m.Hz + "/" + how); return accept; }; f.Back = delegate { log.Add("back"); }; f.Fresh = delegate { return log.Last().EndsWith("/1") ? Fake(3840, 2160, 120) : Fake(1920, 1080, 60); }; f.Show(); Wait(0.2); return f; };
        Action<FitForm, bool> press = delegate(FitForm f, bool main) { f.Controls.OfType<Button>().First(b => b.Visible && (b.BackColor == Look.Accent) == main).PerformClick(); Wait(0.1); };
        Action<FitForm, string> shot = delegate(FitForm f, string n) { using (var b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); b.Save(System.IO.Path.Combine(a[0], n + ".png")); } };
        var q = open(3840, 2160); Check("low picture: offers the best one", q.Step == "better" && log.Count == 0); shot(q, "1-better");
        press(q, true); Check("asks Windows first, then tries it, saves nothing yet", q.Step == "keep" && string.Join(" ", log.ToArray()) == "3840@120/2 3840@120/0"); shot(q, "2-keep");
        Wait(2.6); Check("no answer: goes back by itself", q.Step == "fit" && log.Last() == "back" && !log.Any(l => l.EndsWith("/1"))); shot(q, "3-fit");
        press(q, false); Check("something is cut off: shows where to look on the TV", q.Step == "help"); shot(q, "4-help"); press(q, true); Check("done closes it", q.IsDisposed);
        log.Clear(); q = open(1920, 1080); press(q, true); press(q, true); Check("keep it: saved", q.Step == "fit" && log.Last() == "3840@120/1"); Wait(2.5); Check("and it stays", log.Last() == "3840@120/1"); shot(q, "5-small"); press(q, true); Check("it fits: closes", q.IsDisposed);
        log.Clear(); q = open(3840, 2160); press(q, true); q.Close(); Check("closed in the middle: goes back", log.Last() == "back");
        log.Clear(); accept = false; q = open(3840, 2160); press(q, true); Check("Windows says no: nothing is changed, and it says so", q.Step == "failed" && string.Join(" ", log.ToArray()) == "3840@120/2"); q.Close();
        Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
    }
}
