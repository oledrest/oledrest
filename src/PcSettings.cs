// The one-click Windows settings, with a saved copy of the old values so everything can be undone.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace OLEDRest
{
    /// A tiny "name=value" file.
    sealed class Ini
    {
        public readonly string Path; readonly SortedDictionary<string, string> d = new SortedDictionary<string, string>();
        public Ini(string path)
        {
            Path = path; if (!File.Exists(path)) return;
            foreach (var l in File.ReadAllLines(path, Encoding.UTF8)) { int i = l.IndexOf('='); if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1); }
        }
        public bool Has(string k) { return d.ContainsKey(k); }
        public string Get(string k, string def) { string v; return d.TryGetValue(k, out v) ? v : def; }
        public void Set(string k, string v) { d[k] = v; }
        public void Remove(string k) { d.Remove(k); }
        public int Count { get { return d.Count; } }
        public void Save()
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)); string t = Path + ".new"; File.WriteAllLines(t, d.Select(p => p.Key + "=" + p.Value).ToArray(), new UTF8Encoding(false));
            if (File.Exists(Path)) File.Replace(t, Path, null); else File.Move(t, Path);
        }
    }

    sealed class PcSettings
    {
        const string Gone = "<none>";
        const string Themes = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", Desk = @"Control Panel\Desktop", Cols = @"Control Panel\Colors",
            Walls = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers";
        readonly Ini old; readonly string root; readonly bool live, ask;       // ask: a Store app would only write to its own copy of the registry, so it asks Windows instead

        /// root and live are only changed by the tests, so that they never touch the real settings.
        public PcSettings(string backupFile, string testRoot, bool isLive)
        {
            old = new Ini(backupFile); root = testRoot; live = isLive; ask = isLive && Store.On; folder = System.IO.Path.GetDirectoryName(backupFile);
            if (live) { Changing = Backdrop.Changing; Pictures = Backdrop.Pictures; PutPicture = Backdrop.Put; Show = ShowWallpaper; }
            else { Changing = delegate { return ""; }; Pictures = delegate { return new List<KeyValuePair<string, string>>(); }; PutPicture = delegate { }; Show = delegate(string p, int c) { Put(Desk, "WallPaper", p); }; }
        }
        readonly string folder; public string WindowsCopy = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
        public Func<string> Changing; public Func<List<KeyValuePair<string, string>>> Pictures; public Action<string, string> PutPicture; public Action<string, int> Show;
        public string LeftAlone = "";       // the kind of background that Apply did not touch
        public bool CanUndo { get { return old.Count > 0; } }
        public static bool IsDark()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Themes)) return k != null && new[] { "AppsUseLightTheme", "SystemUsesLightTheme" }.All(n => { object v = k.GetValue(n); return v is int && (int)v == 0; });
        }

        public void Apply(bool screenOff, int minutes, bool dark, bool blackWall, bool hideBar)
        {
            LeftAlone = blackWall ? Changing() : ""; if (LeftAlone.Length > 0) blackWall = false;
            if (screenOff) { if (!old.Has("screenoff")) old.Set("screenoff", GetScreenOff().ToString()); }
            if (dark) { Keep(Themes, "AppsUseLightTheme"); Keep(Themes, "SystemUsesLightTheme"); }
            if (blackWall) { KeepPictures(); Keep(Desk, "WallPaper"); Keep(Cols, "Background"); Keep(Walls, "BackgroundType"); }
            if (hideBar) { if (!old.Has("taskbar")) old.Set("taskbar", GetBar().ToString()); }
            old.Save();     // saved before anything is changed

            if (screenOff) SetScreenOff((uint)minutes * 60);
            if (dark) { Put(Themes, "AppsUseLightTheme", 0); Put(Themes, "SystemUsesLightTheme", 0); }
            if (blackWall) { Put(Cols, "Background", "0 0 0"); Put(Walls, "BackgroundType", 1); Show("", 0); }
            if (hideBar) SetBar(GetBar() | 1);
            if (live && (dark || blackWall)) Announce();
        }

        public void Undo()
        {
            uint n; int s;
            if (uint.TryParse(old.Get("screenoff", ""), out n)) SetScreenOff(n);
            if (int.TryParse(old.Get("taskbar", ""), out s)) SetBar(s);
            bool wall = old.Has(Desk + "|WallPaper");
            foreach (var k in new[] { Themes + "|AppsUseLightTheme", Themes + "|SystemUsesLightTheme", Cols + "|Background", Walls + "|BackgroundType", Desk + "|WallPaper" }) Restore(k);
            if (wall)
            {
                string p = old.Get(Desk + "|WallPaper", ""); bool had = p.StartsWith("s:"); p = had ? p.Substring(2) : "";
                if (live || had) Show(Found(p), ParseColour(old.Get(Cols + "|Background", "")));
                for (int i = 0; old.Has("screen" + i); i++) { string v = old.Get("screen" + i, ""); int b = v.IndexOf('|'); PutPicture(v.Substring(0, b), Found(v.Substring(b + 1))); }
            }
            if (live) Announce();
            foreach (var k in new[] { "screenoff", "taskbar", Themes + "|AppsUseLightTheme", Themes + "|SystemUsesLightTheme", Cols + "|Background", Walls + "|BackgroundType", Desk + "|WallPaper" }) old.Remove(k);
            for (int i = 0; old.Has("screen" + i); i++) old.Remove("screen" + i);
            for (int i = 0; old.Has("picture" + i); i++)
            {
                string p = old.Get("picture" + i, ""); old.Remove("picture" + i); if (Found(p, i) == p && !CopyName(i, p).Equals(p, StringComparison.OrdinalIgnoreCase)) try { File.Delete(CopyName(i, p)); } catch (Exception) { }      // a copy that is in use now has to stay
            }
            old.Save();
        }

        // ----- the pictures themselves. People move and delete files, so a copy is kept for Undo. -----
        string CopyName(int i, string picture) { string x = System.IO.Path.GetExtension(picture); return System.IO.Path.Combine(folder, "OLEDRest.background" + i + (x.Length > 0 && x.Length < 6 ? x : ".jpg")); }
        void KeepPictures()
        {
            if (old.Has(Desk + "|WallPaper")) return; string main = "";
            main = Now(Desk, "WallPaper") as string ?? "";
            var each = Pictures(); var all = new List<string> { main }; all.AddRange(each.Select(e => e.Value));
            if (each.Select(e => e.Value).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1) for (int i = 0; i < each.Count; i++) old.Set("screen" + i, each[i].Key + "|" + each[i].Value);
            all = all.Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); Directory.CreateDirectory(folder);
            for (int i = 0; i < all.Count; i++)
            {
                old.Set("picture" + i, all[i]); string from = File.Exists(all[i]) ? all[i] : all[i] == main ? WindowsCopy : "";
                try { if (from.Length > 0 && File.Exists(from) && new FileInfo(from).Length < 100000000) File.Copy(from, CopyName(i, all[i]), true); } catch (Exception) { }
            }
        }
        string Found(string picture) { for (int i = 0; old.Has("picture" + i); i++) if (old.Get("picture" + i, "").Equals(picture, StringComparison.OrdinalIgnoreCase)) return Found(picture, i); return picture; }
        /// The picture where it always was, or our copy when it is gone or was only a passing copy made by Windows.
        string Found(string picture, int i)
        {
            bool passing = picture.IndexOf(@"\Microsoft\Windows\Themes\", StringComparison.OrdinalIgnoreCase) >= 0;
            return (passing || !File.Exists(picture)) && File.Exists(CopyName(i, picture)) ? CopyName(i, picture) : picture;
        }

        static int ParseColour(string v)
        {
            if (v.StartsWith("s:")) v = v.Substring(2); var p = v.Split(' '); int r, g, b;
            return p.Length == 3 && int.TryParse(p[0], out r) && int.TryParse(p[1], out g) && int.TryParse(p[2], out b) ? r | g << 8 | b << 16 : 0;
        }

        // ----- registry with backup. "d:" is a number, "s:" is text -----
        void Keep(string key, string name)
        {
            string id = key + "|" + name; if (old.Has(id)) return;
            object v = Now(key, name); old.Set(id, v == null ? Gone : v is int ? "d:" + (int)v : "s:" + v);
        }
        object Now(string key, string name)
        {
            if (ask) return name == "WallPaper" ? Backdrop.Picture() : name == "Background" ? Backdrop.Colour() : null;
            using (var k = Registry.CurrentUser.OpenSubKey(root + key)) return k == null ? null : k.GetValue(name);
        }
        void Put(string key, string name, object v) { if (ask) return; using (var k = Registry.CurrentUser.CreateSubKey(root + key)) k.SetValue(name, v, v is int ? RegistryValueKind.DWord : RegistryValueKind.String); }
        void Restore(string id)
        {
            string v = old.Get(id, null); if (v == null || ask) return; int i = id.IndexOf('|'); string key = id.Substring(0, i), name = id.Substring(i + 1);
            if (v == Gone) { using (var k = Registry.CurrentUser.OpenSubKey(root + key, true)) if (k != null) k.DeleteValue(name, false); }
            else if (v.StartsWith("d:")) Put(key, name, int.Parse(v.Substring(2)));
            else Put(key, name, v.Substring(2));
        }

        // ----- Windows calls -----
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(uint a, uint b, string c, uint d);
        [DllImport("user32.dll")] static extern bool SetSysColors(int n, int[] e, int[] v);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, UIntPtr w, string l, uint f, uint t, out UIntPtr r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string n);
        [StructLayout(LayoutKind.Sequential)] struct BAR { public int Size; public IntPtr Wnd; public uint Msg, Edge; public Native.RECT R; public IntPtr L; }
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint m, ref BAR b);
        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr r, out IntPtr g);
        [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr r, IntPtr s, ref Guid sub, ref Guid set, out uint v);
        [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr r, IntPtr s, ref Guid sub, ref Guid set, uint v);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr r, IntPtr s);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

        static void ShowWallpaper(string path, int colour) { if (Store.On) { Backdrop.Everywhere(path, colour); return; } SetSysColors(1, new[] { 1 }, new[] { colour }); SystemParametersInfo(20, 0, path, 3); }
        static void Announce() { UIntPtr r; SendMessageTimeout(new IntPtr(0xffff), 0x1A, UIntPtr.Zero, "ImmersiveColorSet", 2, 400, out r); }

        int testBar; uint testOff = 1800;
        int GetBar() { if (!live) return testBar; var b = new BAR(); b.Size = Marshal.SizeOf(typeof(BAR)); return SHAppBarMessage(4, ref b).ToInt32(); }
        void SetBar(int s)
        {
            if (!live) { testBar = s; return; }
            var b = new BAR(); b.Size = Marshal.SizeOf(typeof(BAR)); b.Wnd = FindWindow("Shell_TrayWnd", null); b.L = new IntPtr(s); SHAppBarMessage(10, ref b);
        }

        static Guid video = new Guid("7516b95f-f776-4464-8c53-06167f40cc99"), off = new Guid("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");
        public uint GetScreenOff()
        {
            if (!live) return testOff;
            IntPtr s; uint v = 0, e = PowerGetActiveScheme(IntPtr.Zero, out s); if (e == 0) { e = PowerReadACValueIndex(IntPtr.Zero, s, ref video, ref off, out v); LocalFree(s); }
            if (e != 0) throw new Exception("Windows did not tell the present screen-off time (code " + e + ")."); return v;      // without it, Undo could not work
        }
        void SetScreenOff(uint seconds)
        {
            if (!live) { testOff = seconds; return; }
            IntPtr s; if (PowerGetActiveScheme(IntPtr.Zero, out s) != 0) return;
            uint e = PowerWriteACValueIndex(IntPtr.Zero, s, ref video, ref off, seconds); if (e == 0) PowerSetActiveScheme(IntPtr.Zero, s); LocalFree(s);
            if (e != 0) throw new Exception("Windows did not accept the screen-off time (code " + e + ").");
        }
    }
}
