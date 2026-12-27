// The screen switches off and on again: no reading in between, and never stuck with the slow way of reading. Shows nothing and changes no setting.
using System; using System.Diagnostics; using System.Linq; using System.Windows.Forms; using OLEDRest;
static class SleepTest
{
    static int bad; static void Check(string w, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + w); if (!ok) bad++; }
    static void Wait(double s) { var c = Stopwatch.StartNew(); while (c.Elapsed.TotalSeconds < s) { Application.DoEvents(); System.Threading.Thread.Sleep(5); } }
    [STAThread] static int Main()
    {
        Application.EnableVisualStyles(); var f = new Form(); var h = f.Handle;
        var e = new Engine(f) { DesktopEvery = 1, GameEvery = 1, NeedSeconds = 1e6, TextSeconds = 1e6, BlackOn = false, SlowFor = 2, HasAntiCheat = delegate { return false; } }; e.Start(); Wait(5);
        int a = e.Reads; Check("reads the screen (" + a + " looks, " + e.Failures + " failed)", a >= 2); Console.WriteLine("      one look the fast way: " + e.LastReadMs.ToString("0.0") + " ms");
        e.ScreenOff = true; Wait(1.2); int b = e.Reads, bf = e.Failures; Wait(4); Check("screen off: not read at all", e.Reads == b && e.Failures == bf);
        e.ScreenOff = false; Wait(3); Check("screen on again: goes on by itself (" + (e.Reads - b) + " looks)", e.Reads > b);
        var w = e.Watches.First(); w.TryAgain = 1e9; w.Gdi = true; Wait(2.5); Check("the slow way works too: " + e.LastReadMs.ToString("0.0") + " ms", w.Gdi && e.LastError.IndexOf("gdi") < 0);
        w.TryAgain = 0; Wait(2.5); Check("and it returns to the fast way by itself", !w.Gdi && e.Reads > b);
        Check("nothing was shown", e.PatchCount == 0 && !e.IsBlack); e.Dispose(); f.Dispose(); Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
    }
}
