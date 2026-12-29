// Is somebody there although the mouse and keyboard are quiet? Calls, screen sharing, presentations and PlayStation controllers.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace OLEDRest
{
    /// A call, a shared or recorded screen, or a slide show. The screen must not go black by itself then.
    static class Busy
    {
        const string Store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
        static readonly string[] Uses = { "microphone", "webcam", "graphicsCaptureProgrammatic", "graphicsCaptureWithoutBorder" };
        // Programs that keep the microphone open all day, call or not.
        static readonly HashSet<string> Always = new HashSet<string> { "nvidia broadcast", "voicemod", "steelseriessonar", "krisp" };
        static readonly HashSet<string> Slides = new HashSet<string> { "powerpnt", "pptview", "soffice", "soffice.bin", "wpp" };
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int s);
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();

        public static bool Now(string fullApp)
        {
            int s; if (Slides.Contains(fullApp) || (SHQueryUserNotificationState(out s) == 0 && s == 4)) return true;      // 4 = Windows presentation mode
            return InUse(Store, DateTime.UtcNow.AddMilliseconds(-(double)GetTickCount64()), Running);
        }
        static bool Running(string exe) { var p = Process.GetProcessesByName(exe); foreach (var x in p) x.Dispose(); return p.Length > 0; }

        /// Windows notes when each app starts and stops using the microphone, the camera or the screen. A stop time of 0 means it is still going on.
        public static bool InUse(string store, DateTime boot, Func<string, bool> running)
        {
            foreach (var use in Uses)
                using (var k = Registry.CurrentUser.OpenSubKey(store + use))
                {
                    if (k == null) continue;
                    foreach (var app in k.GetSubKeyNames()) if (app != "NonPackaged" && Open(k, app, boot)) return true;
                    using (var n = k.OpenSubKey("NonPackaged"))
                        if (n != null) foreach (var app in n.GetSubKeyNames())
                        {
                            if (!Open(n, app, boot)) continue; string exe = Path.GetFileNameWithoutExtension(app.Substring(app.LastIndexOf('#') + 1)).ToLowerInvariant();
                            if (!Always.Contains(exe) && running(exe)) return true;
                        }
                }
            return false;
        }
        static bool Open(RegistryKey k, string app, DateTime boot)
        {
            using (var a = k.OpenSubKey(app))
            {
                if (a == null) return false; object on = a.GetValue("LastUsedTimeStart"), off = a.GetValue("LastUsedTimeStop");
                return on is long && off is long && (long)off == 0 && (long)on > boot.ToFileTimeUtc();      // older than the last start of the PC: left over from a crash
            }
        }
    }

    /// PlayStation controllers. Windows does not count them as input and they send data all the time, so this listens only when nothing else is going on.
    sealed class SonyPads : NativeWindow, IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct DEV { public ushort Page, Usage; public uint Flags; public IntPtr Wnd; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(DEV[] d, int n, int size);
        [DllImport("user32.dll")] static extern int GetRawInputData(IntPtr h, uint what, byte[] data, ref int size, int header);
        [DllImport("user32.dll")] static extern int GetRawInputDeviceInfo(IntPtr h, uint what, byte[] data, ref int size);

        readonly Dictionary<IntPtr, int> kind = new Dictionary<IntPtr, int>(); readonly Dictionary<IntPtr, byte[]> last = new Dictionary<IntPtr, byte[]>();
        byte[] buf = new byte[256]; int touched = Environment.TickCount - 1000000000; public bool Listening { get; private set; }
        public double IdleSeconds { get { return unchecked((uint)(Environment.TickCount - touched)) / 1000.0; } }

        public SonyPads() { CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); }
        public bool Listen(bool on)
        {
            if (on == Listening) return true; last.Clear(); kind.Clear();
            bool ok = RegisterRawInputDevices(new[] { new DEV { Page = 1, Usage = 5, Flags = on ? 0x100u : 1u, Wnd = on ? Handle : IntPtr.Zero } }, 1, Marshal.SizeOf(typeof(DEV)));
            if (ok) Listening = on; return ok;
        }
        protected override void WndProc(ref Message m) { if (m.Msg == 0xFF) try { Got(m.LParam); } catch (Exception) { } base.WndProc(ref m); }
        void Got(IntPtr h)
        {
            int head = 8 + 2 * IntPtr.Size, n = 0; GetRawInputData(h, 0x10000003, null, ref n, head); if (n > buf.Length) buf = new byte[n];
            if (n < head + 8 || GetRawInputData(h, 0x10000003, buf, ref n, head) <= 0) return;
            var dev = new IntPtr(BitConverter.ToInt64(buf, 8)); int k; if (!kind.TryGetValue(dev, out k)) kind[dev] = k = Kind(dev); if (k == 0) return;
            var r = new byte[BitConverter.ToInt32(buf, head)]; Buffer.BlockCopy(buf, head + 8, r, 0, Math.Min(r.Length, n - head - 8));
            var now = Decode(k, r); byte[] old; if (now == null) return;
            if (!last.TryGetValue(dev, out old)) { last[dev] = now; return; }
            if (Moved(now, old)) { last[dev] = now; touched = Environment.TickCount; }
        }
        static int Kind(IntPtr dev)
        {
            var i = new byte[32]; i[0] = 32; int n = 32; if (GetRawInputDeviceInfo(dev, 0x2000000b, i, ref n) <= 0) return 0;
            return KindOf(BitConverter.ToInt32(i, 8), BitConverter.ToInt32(i, 12));
        }
        /// 4 = DualShock 4, 5 = DualSense, 0 = something else.
        public static int KindOf(int vendor, int product)
        {
            if (vendor != 0x054C) return 0;
            return product == 0x05C4 || product == 0x09CC || product == 0x0BA0 ? 4 : product == 0x0CE6 || product == 0x0DF2 ? 5 : 0;
        }
        /// Picks the sticks, triggers and buttons out of a report. The rest (counters, motion sensors) changes even on a table.
        public static byte[] Decode(int kind, byte[] r)
        {
            int[] at = null; if (r.Length < 10) return null;
            if (kind == 4 && r[0] == 0x11 && r.Length >= 12) at = new[] { 3, 4, 5, 6, 10, 11, 7, 8, 9 };                   // DualShock 4, Bluetooth
            else if (kind == 5 && r[0] == 0x31 && r.Length >= 12) at = new[] { 2, 3, 4, 5, 6, 7, 9, 10, 11 };              // DualSense, Bluetooth
            else if (kind == 5 && r[0] == 1 && r.Length == 64) at = new[] { 1, 2, 3, 4, 5, 6, 8, 9, 10 };                  // DualSense, cable
            else if (r[0] == 1) at = new[] { 1, 2, 3, 4, 8, 9, 5, 6, 7 };                                                  // DualShock 4 by cable, and both in simple Bluetooth mode
            if (at == null) return null;
            var o = new byte[9]; for (int i = 0; i < 9; i++) o[i] = r[at[i]]; o[8] &= 3; return o;
        }
        public static bool Moved(byte[] a, byte[] b)
        {
            for (int i = 0; i < 6; i++) if (Math.Abs(a[i] - b[i]) > 25) return true;        // a worn stick drifts a little
            return a[6] != b[6] || a[7] != b[7] || a[8] != b[8];
        }
        public void Dispose() { Listen(false); DestroyHandle(); }
    }
}
