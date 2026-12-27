// Starts the real app window, presses the real Ctrl+Alt+B, and checks that the screen goes black and comes back. The screen is black for about 3 seconds.
using System; using System.Diagnostics; using System.Reflection; using System.Runtime.InteropServices; using System.Windows.Forms;
static class KeyTest
{
    [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, IntPtr x);
    static void Press(params byte[] k) { foreach (byte b in k) keybd_event(b, 0, 0, IntPtr.Zero); Array.Reverse(k); foreach (byte b in k) keybd_event(b, 0, 2, IntPtr.Zero); }
    static void Wait(OLEDRest.Engine e, double s, Func<bool> until) { var c = Stopwatch.StartNew(); while (c.Elapsed.TotalSeconds < s && !(until != null && until())) { Application.DoEvents(); System.Threading.Thread.Sleep(5); } took = c.Elapsed.TotalSeconds; }
    static double took; static int bad; static void Check(string w, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + w); if (!ok) bad++; }
    [STAThread] static int Main(string[] a)
    {
        var f = new OLEDRest.MainForm(a[0], true); var h = f.Handle; var e = (OLEDRest.Engine)typeof(OLEDRest.MainForm).GetField("engine", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
        Wait(e, 6, delegate { return e.Reads > 0 || e.Failures > 0; }); Wait(e, 1, null); Console.WriteLine("      screens " + e.Watches.Count + ", readings " + e.Reads + ", failed " + e.Failures);
        Press(0x11, 0x12, 0x42); Wait(e, 1, delegate { return e.IsBlack; }); Check("Ctrl+Alt+B: black after " + took.ToString("0.00") + " s", e.IsBlack);
        Wait(e, 2.2, null); Check("still black 2 seconds later", e.IsBlack);
        Press(0x10); Wait(e, 1, delegate { return !e.IsBlack; }); Check("a key brings the picture back after " + took.ToString("0.00") + " s", !e.IsBlack);
        f.QuitForTest(); Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
    }
}
