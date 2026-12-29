using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OLEDRest
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct PT { public int X, Y; public PT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUT { public uint Size, Time; }
        [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int Size, Flags; public IntPtr Cursor; public PT Pos; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)] struct PAD { public uint Packet; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }

        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUT i);
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO i);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT p, ref Size s, IntPtr src, ref PT sp, uint key, ref BLEND b, uint f);
        [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, IntPtr p, IntPtr s, IntPtr src, IntPtr sp, uint key, ref BLEND b, uint f);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("xinput1_4.dll")] static extern int XInputGetState(int i, out PAD p);
        [DllImport("user32.dll")] public static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid g, int f);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);

        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern int GetKeyboardLayoutList(int n, IntPtr[] l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ToUnicodeEx(uint key, uint scan, byte[] state, System.Text.StringBuilder s, int n, uint flags, IntPtr layout);
        /// Ctrl+Alt is the same as AltGr. In Hungarian, Czech and some others AltGr+B types a sign, and a shortcut would take it away in every app.
        public static bool TypesWithAltGr(uint key, params IntPtr[] layouts)
        {
            if (layouts.Length == 0) { layouts = new IntPtr[GetKeyboardLayoutList(0, null)]; GetKeyboardLayoutList(layouts.Length, layouts); }
            var st = new byte[256]; st[0x11] = st[0x12] = st[0xA2] = st[0xA5] = 0x80;
            foreach (var l in layouts) { var s = new System.Text.StringBuilder(8); int n = ToUnicodeEx(key, 0, st, s, 8, 4, l); if (n < 0 || (n > 0 && s.Length > 0 && s[0] >= ' ')) return true; }      // 4: leaves the real keyboard state alone
            return false;
        }

        public static double IdleSeconds()
        {
            var i = new LASTINPUT { Size = 8 }; if (!GetLastInputInfo(ref i)) return 0;
            return unchecked((uint)Environment.TickCount - i.Time) / 1000.0;
        }

        public static bool CursorVisible()
        {
            var c = new CURSORINFO(); c.Size = Marshal.SizeOf(typeof(CURSORINFO));
            return GetCursorInfo(ref c) && (c.Flags & 1) != 0;
        }

        // ----- game controllers (they do not count as input for Windows) -----
        static readonly PAD[] pad = new PAD[4]; static readonly bool[] there = new bool[4];
        static int padProbe, lastPad = Environment.TickCount - 1000000000; static bool padBroken;
        public static double PadIdleSeconds()
        {
            if (padBroken) return 1e9;
            try
            {
                bool probe = unchecked(Environment.TickCount - padProbe) > 10000 || padProbe == 0;   // looking for new controllers is slow, so do it rarely
                if (probe) padProbe = Environment.TickCount;
                for (int i = 0; i < 4; i++)
                {
                    if (!there[i] && !probe) continue;
                    PAD p; bool ok = XInputGetState(i, out p) == 0;
                    if (ok && (!there[i] || Moved(p, pad[i]))) lastPad = Environment.TickCount;
                    there[i] = ok; if (ok && Moved(p, pad[i])) pad[i] = p;
                }
            }
            catch (Exception) { padBroken = true; return 1e9; }
            return unchecked((uint)(Environment.TickCount - lastPad)) / 1000.0;
        }

        // A worn stick that drifts a little is not a person playing.
        static bool Moved(PAD a, PAD b)
        {
            return a.Buttons != b.Buttons || Math.Abs(a.LT - b.LT) > 25 || Math.Abs(a.RT - b.RT) > 25 || Math.Abs(a.LX - b.LX) > 4000 || Math.Abs(a.LY - b.LY) > 4000
                || Math.Abs(a.RX - b.RX) > 4000 || Math.Abs(a.RY - b.RY) > 4000;
        }

        // ----- soft see-through windows -----
        public static bool SetLayered(IntPtr h, Bitmap bmp, Point at, byte alpha)
        {
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero), hb = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(dc, hb);
            var p = new PT(at.X, at.Y); var s = bmp.Size; var z = new PT(0, 0); var b = new BLEND { Alpha = alpha, Format = 1 };
            bool ok = UpdateLayeredWindow(h, IntPtr.Zero, ref p, ref s, dc, ref z, 0, ref b, 2);
            SelectObject(dc, old); DeleteObject(hb); DeleteDC(dc); return ok;
        }
        public static bool SetLayeredAlpha(IntPtr h, byte alpha)
        {
            var b = new BLEND { Alpha = alpha, Format = 1 };
            return UpdateLayeredWindow(h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref b, 2);
        }

        // ----- is sound playing? -----
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IMMDeviceCollection c); }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IMMDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioMeterInformation { [PreserveSig] int GetPeakValue(out float p); }

        /// Returns true if any speaker, headset or TV is playing sound now. When it cannot tell, it says true, which is the careful answer.
        public static bool SoundPlaying()
        {
            object en = null; IMMDeviceCollection all = null; int n;
            try
            {
                en = new MMDeviceEnumerator(); if (((IMMDeviceEnumerator)en).EnumAudioEndpoints(0, 1, out all) != 0 || all.GetCount(out n) != 0) return true;
                for (int i = 0; i < n; i++)
                {
                    IMMDevice d = null; object o = null;
                    try
                    {
                        var g = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"); float p;
                        if (all.Item(i, out d) != 0 || d.Activate(ref g, 23, IntPtr.Zero, out o) != 0) return true;
                        if (((IAudioMeterInformation)o).GetPeakValue(out p) != 0 || p > 0.0005f) return true;
                    }
                    finally { if (o != null) Marshal.ReleaseComObject(o); if (d != null) Marshal.ReleaseComObject(d); }
                }
                return false;
            }
            catch (Exception) { return true; }
            finally { if (all != null) Marshal.ReleaseComObject(all); if (en != null) Marshal.ReleaseComObject(en); }
        }
    }
}
