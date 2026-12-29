// Works out which apps are visible on which screen, and which of them must be left alone.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace OLEDRest
{
    /// Recognises games with anti-cheat, by name or by the anti-cheat files next to the game. It only looks at file names.
    static class AntiCheat
    {
        static readonly HashSet<string> Names = new HashSet<string>(("valorant,valorant-win64-shipping,cs2,csgo,fortniteclient-win64-shipping,r5apex,r5apex_dx12,rainbowsix,rainbowsix_dx11,rainbowsix_vulkan,cod,league of legends,overwatch," +
            "escapefromtarkov,pubg,tslgame,rustclient,faceitclient,destiny2,genshinimpact,dota2,marvel-win64-shipping,deadlock,bf6,fc26,eafc26,robloxplayerbeta,wow,wowclassic,wowt,diablo iv,starrail,zenlesszonezero,yuanshen").Split(','));
        static readonly string[] Files = { "easyanticheat", "battleye", "beservice", "start_protected_game", "eaanticheat", "anticheatexpert", "gameguard", "nprotect", "xigncode", "punkbuster", "equ8", "faceit", "randgrid.sys", "mhyprot", "hoyokprotect" };
        // Folders that hold many different games or apps. Looking there would mix them up: BattlEye, for example, leaves a folder in "Local", where Discord and many others live.
        static readonly HashSet<string> Shared = new HashSet<string> { "common", "program files", "program files (x86)", "epic games", "riot games", "ea games", "xboxgames", "games", "users", "ubisoft game launcher", "windowsapps", "modifiablewindowsapps", "common files", "downloads" };
        // The same in the folder of a person. Only there: a game can have a folder called "appdata" or "temp" of its own.
        static readonly HashSet<string> Personal = new HashSet<string> { "", "appdata", @"appdata\local", @"appdata\locallow", @"appdata\roaming", @"appdata\local\programs", @"appdata\local\packages", @"appdata\local\temp", "desktop", "documents", "onedrive", @"onedrive\desktop", @"onedrive\documents" };
        static readonly HashSet<string> Moved = new HashSet<string>(new[] { Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData,
            Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.Windows }.Select(f => Environment.GetFolderPath(f).TrimEnd('\\').ToLowerInvariant()));
        static readonly Dictionary<string, bool> known = new Dictionary<string, bool>();

        public static bool Is(string path)
        {
            if (path.Length == 0) return false; bool r;
            lock (known) if (known.TryGetValue(path, out r)) return r;
            r = Names.Contains(Path.GetFileNameWithoutExtension(path).ToLowerInvariant()) || Beside(path);
            lock (known) known[path] = r; return r;
        }
        /// Does this folder hold many apps that have nothing to do with each other?
        static bool Mixed(DirectoryInfo d)
        {
            string p = d.FullName.TrimEnd('\\').ToLowerInvariant(); if (Shared.Contains(d.Name.ToLowerInvariant()) || Moved.Contains(p)) return true;
            var s = p.Split('\\'); int u = Array.LastIndexOf(s, "users"); return u >= 0 && u + 1 < s.Length && Personal.Contains(string.Join("\\", s.Skip(u + 2)));
        }
        static bool Beside(string path)
        {
            try
            {
                var d = new DirectoryInfo(Path.GetDirectoryName(path));
                for (int up = 0; up < 5 && d != null && d.Parent != null && !Mixed(d); up++, d = d.Parent)
                    foreach (var e in d.EnumerateFileSystemInfos()) { string n = e.Name.ToLowerInvariant(); if (Files.Any(f => n.StartsWith(f))) return true; }
            }
            catch (Exception) { }
            return false;
        }
    }

    sealed class ScreenView
    {
        public Rectangle Bounds; public bool Full; public string FullApp = "";
        public readonly List<Rectangle> LeaveAreas = new List<Rectangle>();     // visible apps on the leave-alone list
        public bool LeaveAll;                                                   // such an app fills this screen
    }
    sealed class Scene
    {
        public ScreenView[] Screens = new ScreenView[0]; public string AntiCheatApp = "", LeftAlone = "", FrontPath = "";
        public bool AnyFull { get { return Screens.Any(s => s.Full); } }

        public static string ExeOf(string path) { return path.Length == 0 ? "" : Path.GetFileNameWithoutExtension(path).ToLowerInvariant(); }
        public static string NameOf(string path)
        {
            try { string d = FileVersionInfo.GetVersionInfo(path).FileDescription; if (!string.IsNullOrWhiteSpace(d)) return d.Trim(); } catch (Exception) { }
            return path.Length == 0 ? "" : Path.GetFileNameWithoutExtension(path);
        }

        const int GX = 16, GY = 9;
        /// Can the middle or a corner be seen? Two windows side by side can hide something together that none of them hides alone.
        public static bool Peeks(Rectangle r, List<Rectangle> above)
        {
            var at = new[] { new Point(r.X + r.Width / 2, r.Y + r.Height / 2), new Point(r.X + 4, r.Y + 4), new Point(r.Right - 5, r.Y + 4), new Point(r.X + 4, r.Bottom - 5), new Point(r.Right - 5, r.Bottom - 5) };
            return at.Any(p => !above.Any(a => a.Contains(p)));
        }
        /// Looks at the windows from front to back and notes who owns which part of each screen.
        public static Scene Scan(Rectangle[] screens, HashSet<string> leave, Func<string, bool> antiCheat)
        {
            var sc = new Scene { Screens = screens.Select(b => new ScreenView { Bounds = b }).ToArray(), FrontPath = Win.PathOf(Win.GetForegroundWindow()) };
            var taken = screens.Select(s => new bool[GX * GY]).ToArray(); int left = screens.Length * GX * GY; var above = new List<Rectangle>();
            Win.Each(delegate(IntPtr h)
            {
                Rectangle r; if (!Win.Shows(h, out r)) return true;
                string cls = Win.ClassOf(h), path = null, exe = null; bool shell = cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" || cls == "XamlExplorerHostIslandWindow";
                for (int s = 0; s < screens.Length; s++)
                {
                    var b = screens[s]; if (!r.IntersectsWith(b)) continue; int got = 0;
                    for (int i = 0; i < GX * GY; i++)
                    {
                        if (taken[s][i]) continue;
                        if (r.Contains(b.X + (i % GX * 2 + 1) * b.Width / (GX * 2), b.Y + (i / GX * 2 + 1) * b.Height / (GY * 2))) { taken[s][i] = true; got++; left--; }
                    }
                    // A mini player or a thin bar can lie between the points. It counts for the list when no other window hides it.
                    bool tiny = got == 0 && leave.Count > 0 && r.Width >= 40 && r.Height >= 20 && (r.Width < b.Width / GX || r.Height < b.Height / GY) && Peeks(r, above);
                    if ((got == 0 && !tiny) || shell) continue;
                    if (path == null) { path = Win.PathOf(h); exe = ExeOf(path); }
                    var v = sc.Screens[s];
                    if (got > GX * GY * 0.9 && r.Contains(b) && !Win.OrdinaryMaximised(h)) { v.Full = true; v.FullApp = exe; if (exe.Length == 0) v.LeaveAll = true; }   // unknown full-screen app: hands off
                    if (exe.Length > 0 && leave.Contains(exe)) { v.LeaveAreas.Add(Rectangle.Intersect(r, b)); sc.LeftAlone = path; if (got > GX * GY * 0.9) v.LeaveAll = true; }
                    if (got > 0 && sc.AntiCheatApp.Length == 0 && antiCheat(path)) sc.AntiCheatApp = path;
                }
                above.Add(r);
                return left > 0;
            });
            return sc;
        }
    }

    static class Win
    {
        delegate bool EnumCb(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumCb c, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, EnumCb c, IntPtr l);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Native.RECT r);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int QueryDosDevice(string d, StringBuilder t, int n);
        [StructLayout(LayoutKind.Sequential)] struct PIDNAME { public IntPtr Pid; public ushort Len, Max; public IntPtr Text; }
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int c, ref PIDNAME i, int n, IntPtr r);

        public static void Each(Func<IntPtr, bool> f) { EnumCb c = delegate(IntPtr h, IntPtr l) { return f(h); }; EnumWindows(c, IntPtr.Zero); GC.KeepAlive(c); }
        public static string ClassOf(IntPtr h) { var s = new StringBuilder(128); GetClassName(h, s, 128); return s.ToString(); }

        /// Is this a window a person can really see? Click-through layers (ours and those of other tools) do not count.
        public static bool Shows(IntPtr h, out Rectangle r)
        {
            r = Rectangle.Empty; if (!IsWindowVisible(h) || IsIconic(h)) return false;
            int ex = GetWindowLong(h, -20); if ((ex & 0x20) != 0 || (ex & 0x08000080) == 0x08000080) return false;
            int cloaked; if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return false;
            Native.RECT w; if (!GetWindowRect(h, out w)) return false; r = Rectangle.FromLTRB(w.L, w.T, w.R, w.B); return r.Width > 1 && r.Height > 1;
        }
        /// A maximised window with a normal frame. With a hidden taskbar it covers the whole screen, but it is not a game or a film.
        public static bool OrdinaryMaximised(IntPtr h) { return IsZoomed(h) && (GetWindowLong(h, -16) & 0x00040000) != 0; }

        // ----- which program does a window belong to? Asked from Windows itself, so the program is never opened or touched. -----
        static readonly Dictionary<long, string> paths = new Dictionary<long, string>();
        public static string PathOf(IntPtr h)
        {
            if (h == IntPtr.Zero) return ""; uint pid; GetWindowThreadProcessId(h, out pid); long key = h.ToInt64() << 32 ^ pid; string p;
            lock (paths) { if (paths.TryGetValue(key, out p)) return p; if (paths.Count > 2000) paths.Clear(); }
            p = PathOfPid(pid);
            if (p.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))      // Store apps live inside a shared frame
            {
                uint inner = 0; EnumCb c = delegate(IntPtr k, IntPtr l) { uint q; GetWindowThreadProcessId(k, out q); if (q != pid) { inner = q; return false; } return true; };
                EnumChildWindows(h, c, IntPtr.Zero); GC.KeepAlive(c); if (inner == 0) return p; p = PathOfPid(inner);
            }
            lock (paths) paths[key] = p; return p;
        }
        static string PathOfPid(uint pid)
        {
            var i = new PIDNAME { Pid = new IntPtr((int)pid), Max = 4096, Text = Marshal.AllocHGlobal(4096) };
            try { return NtQuerySystemInformation(88, ref i, Marshal.SizeOf(typeof(PIDNAME)), IntPtr.Zero) == 0 && i.Len > 0 ? Dos(Marshal.PtrToStringUni(i.Text, i.Len / 2)) : ""; }
            finally { Marshal.FreeHGlobal(i.Text); }
        }
        static string Dos(string p)
        {
            foreach (var d in Environment.GetLogicalDrives())
            {
                var s = new StringBuilder(512); string l = d.Substring(0, 2);
                if (QueryDosDevice(l, s, 512) > 0 && p.StartsWith(s + "\\", StringComparison.OrdinalIgnoreCase)) return l + p.Substring(s.Length);
            }
            return p;
        }

        /// Programs with a normal window right now, for the "add" menu.
        public static List<string> OpenApps()
        {
            var o = new List<string>(); string me = PathOfPid((uint)Process.GetCurrentProcess().Id);
            Each(delegate(IntPtr h)
            {
                Rectangle r; if (IsWindowVisible(h) && GetWindowTextLength(h) > 0 && (IsIconic(h) || Shows(h, out r)) && (GetWindowLong(h, -20) & 0x80) == 0)
                {
                    int cl; string p = DwmGetWindowAttribute(h, 14, out cl, 4) == 0 && cl != 0 ? "" : PathOf(h);
                    if (p.Length > 0 && !p.Equals(me, StringComparison.OrdinalIgnoreCase) && !p.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase) && !o.Contains(p, StringComparer.OrdinalIgnoreCase)) o.Add(p);
                }
                return true;
            });
            return o;
        }
    }
}
