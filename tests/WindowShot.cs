// Opens the real window for a moment, saves a picture of it and reports start time, exit time and processor use.
using System; using System.Diagnostics; using System.Drawing; using System.Windows.Forms;
static class WindowShot
{
    [STAThread] static void Main(string[] a)
    {
        var c = Stopwatch.StartNew(); Console.WriteLine("process start to Main {0:0} ms", (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds);
        Application.EnableVisualStyles();
        var f = new OLEDRest.MainForm(a[0], false); Console.WriteLine("window built in {0} ms", c.ElapsedMilliseconds);
        var t = new Timer { Interval = 3000 }; TimeSpan cpu = TimeSpan.Zero; int n = 0;
        t.Tick += delegate
        {
            var p = Process.GetCurrentProcess();
            if (n++ == 0) { using (var b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); b.Save(a[1]); f.FlipForTest(); f.AddLeave(@"C:\Windows\System32\notepad.exe"); f.AddLeave(@"C:\Windows\System32\mspaint.exe"); f.AddLeave(@"C:\Windows\System32\SnippingTool.exe"); f.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); b.Save(a[1].Replace(".png", "-saved.png")); f.FlipForTest(); } f.Hide(); cpu = Process.GetCurrentProcess().TotalProcessorTime; c.Restart(); t.Interval = 8000; return; }
            t.Stop(); Console.WriteLine("processor use while hidden: {0:0.00}% of one core, memory {1} MB", (p.TotalProcessorTime - cpu).TotalMilliseconds / c.ElapsedMilliseconds * 100, p.PrivateMemorySize64 / 1048576);
            c.Restart(); f.QuitForTest(); Console.WriteLine("closed in {0} ms", c.ElapsedMilliseconds);
        };
        t.Start(); Application.Run(f); Console.WriteLine("ended after {0} ms", c.ElapsedMilliseconds);
    }
}
