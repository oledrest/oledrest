// Reads a small copy of one screen, 480x270 for a normal wide screen. The shrinking is done by the graphics card.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OLEDRest
{
    static class Com
    {
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int QI(IntPtr t, ref Guid g, out IntPtr o);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int GetOut(IntPtr t, out IntPtr o);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int EnumFn(IntPtr t, uint i, out IntPtr o);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int DescFn(IntPtr t, IntPtr d);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int DupFn(IntPtr t, IntPtr dev, out IntPtr dup);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int AcquireFn(IntPtr t, uint ms, IntPtr info, out IntPtr res);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int NoArg(IntPtr t);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int Tex2D(IntPtr t, ref TexDesc d, IntPtr init, out IntPtr o);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int ViewFn(IntPtr t, IntPtr res, IntPtr desc, out IntPtr v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void GetTexDesc(IntPtr t, out TexDesc d);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void CopyRegion(IntPtr t, IntPtr dst, uint ds, uint x, uint y, uint z, IntPtr src, uint ss, IntPtr box);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void GenMips(IntPtr t, IntPtr srv);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int MapFn(IntPtr t, IntPtr res, uint sub, uint type, uint flags, out Mapped m);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void UnmapFn(IntPtr t, IntPtr res, uint sub);

        [StructLayout(LayoutKind.Sequential)]
        public struct TexDesc { public uint W, H, Mips, Array, Format, SampleCount, SampleQuality, Usage, Bind, Cpu, Misc; }
        [StructLayout(LayoutKind.Sequential)]
        public struct Mapped { public IntPtr Data; public uint Row, Depth; }

        public static T V<T>(IntPtr o, int i) where T : class
        { return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), i * IntPtr.Size), typeof(T)); }
        public static void Free(ref IntPtr p) { if (p != IntPtr.Zero) { Marshal.Release(p); p = IntPtr.Zero; } }

        [DllImport("dxgi.dll")] public static extern int CreateDXGIFactory1(ref Guid g, out IntPtr f);
        [DllImport("d3d11.dll")]
        public static extern int D3D11CreateDevice(IntPtr ad, int type, IntPtr sw, uint flags, IntPtr fl, uint nfl, uint sdk, out IntPtr dev, out int lvl, out IntPtr ctx);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, int rop);
        [DllImport("gdi32.dll")] public static extern int SetStretchBltMode(IntPtr d, int m);
    }

    enum Grab { Ok, NoChange, Failed }

    sealed class ScreenReader : IDisposable
    {
        public readonly int W, H;           // size of the small copy, same shape as the screen
        public readonly byte[] Rgb;         // B,G,R,x
        readonly string device; readonly Rectangle bounds; int rotation = 1;
        public ScreenReader(string deviceName, Rectangle screen)
        {
            device = deviceName; bounds = screen; var g = GridFor(screen.Size); W = g.Width; H = g.Height; Rgb = new byte[W * H * 4];
        }
        public static Size GridFor(Size s)
        {
            double a = s.Width / (double)Math.Max(1, s.Height); int w = (int)Math.Round(Math.Sqrt(129600 * a));
            return new Size(Math.Min(w, s.Width), Math.Min((int)Math.Round(129600.0 / w), s.Height));
        }
        /// Screens standing on their side are read lying down. This turns the position back.
        public static void Turn(int rotation, int x, int y, int w, int h, out int sx, out int sy)
        {
            if (rotation == 2) { sx = y; sy = w - 1 - x; }
            else if (rotation == 3) { sx = w - 1 - x; sy = h - 1 - y; }
            else if (rotation == 4) { sx = h - 1 - y; sy = x; }
            else { sx = x; sy = y; }
        }
        public string LastError = "";
        IntPtr dev, ctx, output, dup, work, srv, staging;
        TexDescKey have; int mip, sw, sh;
        struct TexDescKey { public uint W, H, F; }

        static readonly Guid IDXGIFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        static readonly Guid IDXGIOutput1 = new Guid("00cddea8-939b-4b83-a340-a685226666cc");
        static readonly Guid ID3D11Texture2D = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

        bool Init()
        {
            if (dev != IntPtr.Zero) return true;
            Guid g = IDXGIFactory1; IntPtr fac;
            if (Com.CreateDXGIFactory1(ref g, out fac) != 0) { LastError = "factory"; return false; }
            try
            {
                for (uint a = 0; ; a++)
                {
                    IntPtr ad; if (Com.V<Com.EnumFn>(fac, 7)(fac, a, out ad) != 0) break;
                    for (uint o = 0; ; o++)
                    {
                        IntPtr op; if (Com.V<Com.EnumFn>(ad, 7)(ad, o, out op) != 0) break;
                        IntPtr d = Marshal.AllocHGlobal(256); string name = "";
                        if (Com.V<Com.DescFn>(op, 7)(op, d) == 0) { name = Marshal.PtrToStringUni(d, 32); int z = name.IndexOf((char)0); if (z >= 0) name = name.Substring(0, z); if (name == device) rotation = Marshal.ReadInt32(d, 84); }
                        Marshal.FreeHGlobal(d);
                        if (name == device)
                        {
                            Guid g1 = IDXGIOutput1; int lvl;
                            int hr = Com.V<Com.QI>(op, 0)(op, ref g1, out output);
                            if (hr == 0) hr = Com.D3D11CreateDevice(ad, 0, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out dev, out lvl, out ctx);
                            Marshal.Release(op); Marshal.Release(ad);
                            if (hr != 0) { LastError = "device 0x" + hr.ToString("X"); Dispose(); return false; }
                            return true;
                        }
                        Marshal.Release(op);
                    }
                    Marshal.Release(ad);
                }
            }
            finally { Marshal.Release(fac); }
            LastError = "screen not found"; return false;
        }

        bool Prepare(Com.TexDesc src)
        {
            if (work != IntPtr.Zero && have.W == src.W && have.H == src.H && have.F == src.Format) return true;
            Com.Free(ref staging); Com.Free(ref srv); Com.Free(ref work);
            var d = new Com.TexDesc { W = src.W, H = src.H, Mips = 0, Array = 1, Format = src.Format, SampleCount = 1, Bind = 0x28, Misc = 1 };
            var mk = Com.V<Com.Tex2D>(dev, 5);
            if (mk(dev, ref d, IntPtr.Zero, out work) != 0) { LastError = "texture"; return false; }
            if (Com.V<Com.ViewFn>(dev, 7)(dev, work, IntPtr.Zero, out srv) != 0) { LastError = "view"; return false; }
            mip = 0; sw = (int)src.W; sh = (int)src.H;
            int nw = rotation == 2 || rotation == 4 ? H : W, nh = rotation == 2 || rotation == 4 ? W : H;
            while (sw / 2 >= nw && sh / 2 >= nh) { sw /= 2; sh /= 2; mip++; }
            var s = new Com.TexDesc { W = (uint)sw, H = (uint)sh, Mips = 1, Array = 1, Format = src.Format, SampleCount = 1, Usage = 3, Cpu = 0x20000 };
            if (mk(dev, ref s, IntPtr.Zero, out staging) != 0) { LastError = "staging"; return false; }
            have.W = src.W; have.H = src.H; have.F = src.Format; return true;
        }

        public Grab Read() { return Read(false); }
        /// <param name="keepOpen">true keeps the screen-reading channel open between calls. Slows games, so only the tests use it.</param>
        public Grab Read(bool keepOpen)
        {
            if (!Init()) return Grab.Failed;
            bool fresh = false;
            if (dup == IntPtr.Zero)
            {
                int hr = Com.V<Com.DupFn>(output, 22)(output, dev, out dup);
                if (hr != 0) { LastError = "duplicate 0x" + hr.ToString("X"); Dispose(); return Grab.Failed; }
                fresh = true;
            }
            IntPtr info = Marshal.AllocHGlobal(64), res = IntPtr.Zero, tex = IntPtr.Zero;
            try
            {
                var acquire = Com.V<Com.AcquireFn>(dup, 8); var release = Com.V<Com.NoArg>(dup, 14);
                for (int tries = 0; tries < 6; tries++)
                {
                    int hr = acquire(dup, fresh ? 120u : 0u, info, out res);
                    if (hr == unchecked((int)0x887A0027)) { if (fresh) continue; return Grab.NoChange; }
                    if (hr != 0) { LastError = "acquire 0x" + hr.ToString("X"); Dispose(); return Grab.Failed; }
                    if (Marshal.ReadInt64(info, 0) != 0) break;            // a real picture, not only a mouse move
                    Com.Free(ref res); release(dup); if (!fresh) return Grab.NoChange;
                }
                if (res == IntPtr.Zero) { LastError = "no picture"; return Grab.Failed; }
                Guid g = ID3D11Texture2D; Com.TexDesc td;
                if (Com.V<Com.QI>(res, 0)(res, ref g, out tex) != 0) { LastError = "tex"; return Grab.Failed; }
                Com.V<Com.GetTexDesc>(tex, 10)(tex, out td);
                bool ok = Prepare(td);
                if (ok)
                {
                    Com.V<Com.CopyRegion>(ctx, 46)(ctx, work, 0, 0, 0, 0, tex, 0, IntPtr.Zero);
                    Com.V<Com.GenMips>(ctx, 54)(ctx, srv);
                    Com.V<Com.CopyRegion>(ctx, 46)(ctx, staging, 0, 0, 0, 0, work, (uint)mip, IntPtr.Zero);
                }
                Com.Free(ref tex); Com.Free(ref res); release(dup);
                return ok && ReadBack() ? Grab.Ok : Grab.Failed;
            }
            finally
            {
                Marshal.FreeHGlobal(info); Com.Free(ref tex); Com.Free(ref res);
                if (!keepOpen) Com.Free(ref dup);
            }
        }

        bool ReadBack()
        {
            Com.Mapped m; int hr = Com.V<Com.MapFn>(ctx, 14)(ctx, staging, 0, 1, 0, out m);
            if (hr != 0) { LastError = "map 0x" + hr.ToString("X"); return false; }
            bool ok = have.F == 87 || have.F == 28;
            if (ok)
            {
                var all = new byte[sh * sw * 4]; for (int y = 0; y < sh; y++) Marshal.Copy(new IntPtr(m.Data.ToInt64() + (long)y * m.Row), all, y * sw * 4, sw * 4);
                bool side = rotation == 2 || rotation == 4; int tw = side ? H : W, th = side ? W : H;
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int gx, gy; Turn(rotation, x, y, W, H, out gx, out gy);
                        int q = (gy * sh / th * sw + gx * sw / tw) * 4, i = (y * W + x) * 4;
                        Rgb[i] = all[q]; Rgb[i + 1] = all[q + 1]; Rgb[i + 2] = all[q + 2]; Rgb[i + 3] = 255;
                    }
            }
            else LastError = "format " + have.F;
            Com.V<Com.UnmapFn>(ctx, 15)(ctx, staging, 0);
            return ok;
        }

        /// Slower, simple method. Used only when the graphics card method is not available.
        public bool ReadGdi()
        {
            var b = bounds;
            using (var bmp = new Bitmap(W, H, PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    IntPtr d = g.GetHdc(), s = Com.GetDC(IntPtr.Zero);
                    Com.SetStretchBltMode(d, 3);
                    bool ok = Com.StretchBlt(d, 0, 0, W, H, s, b.X, b.Y, b.Width, b.Height, 0x00CC0020);
                    Com.ReleaseDC(IntPtr.Zero, s); g.ReleaseHdc(d);
                    if (!ok) return false;
                }
                var l = bmp.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                Marshal.Copy(l.Scan0, Rgb, 0, Rgb.Length); bmp.UnlockBits(l);
            }
            return true;
        }

        public void CloseChannel() { Com.Free(ref dup); }
        public void Dispose()
        {
            Com.Free(ref dup); Com.Free(ref staging); Com.Free(ref srv); Com.Free(ref work);
            Com.Free(ref output); Com.Free(ref ctx); Com.Free(ref dev);
        }
    }
}
