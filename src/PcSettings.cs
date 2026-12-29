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
        /// A virus scanner can hold a file for a moment.
        public static void Patiently(Action a) { for (int i = 0; ; i++) try { a(); return; } catch (IOException) { if (i == 5) throw; System.Threading.Thread.Sleep(50); } }
        public void Save()
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)); string t = Path + ".new"; File.WriteAllLines(t, d.Select(p => p.Key + "=" + p.Value).ToArray(), new UTF8Encoding(false));
            Patiently(delegate { if (File.Exists(Path)) File.Replace(t, Path, null); else File.Move(t, Path); });
        }
    }

    sealed class PcSettings
    {
        const string Gone = "<none>", Black = "0 0 0";
        const string Themes = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", Desk = @"Control Panel\Desktop", Cols = @"Control Panel\Colors",
            Walls = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers";
        readonly Ini old; readonly string root; readonly bool live, ask;       // ask: a Store app would only write to its own copy of the registry, so it asks Windows instead

        /// root and live are only changed by the tests, so that they never touch the real settings.
        public PcSettings(string backupFile, string testRoot, bool isLive)
        {
            old = new Ini(backupFile); root = testRoot; live = isLive; ask = isLive && Store.On; folder = System.IO.Path.GetDirectoryName(backupFile);
            if (live) { Changing = Backdrop.Changing; Pictures = Backdrop.Pictures; PutPicture = Backdrop.Put; Show = ShowWallpaper; Tint = Backdrop.Tint; }
            else { Changing = delegate { return ""; }; Pictures = delegate { return new List<KeyValuePair<string, string>>(); }; PutPicture = delegate { }; Tint = delegate { }; Show = delegate(string p, int c) { Put(Desk, "WallPaper", p); }; }
        }
        readonly string folder; public string WindowsCopy = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
        public Func<string> Changing; public Func<List<KeyValuePair<string, string>>> Pictures; public Action<string, string> PutPicture; public Action<string, int> Show; public Action<int> Tint;
        public string LeftAlone = "";       // the kind of background that Apply did not touch
        public bool Chosen;                 // Undo left a background as it is, because the person has chosen it since
        public bool CanUndo { get { return old.Count > 0; } }
        public static bool IsDark()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Themes)) return k != null && new[] { "AppsUseLightTheme", "SystemUsesLightTheme" }.All(n => { object v = k.GetValue(n); return v is int && (int)v == 0; });
        }

        /// Saves what is there now, then changes it. Every step stands on its own: when Windows refuses one, the others still happen and the message says so.
        public void Apply(bool screenOff, int minutes, bool dark, bool blackWall, bool hideBar)
        {
            LeftAlone = blackWall ? Changing() : ""; if (LeftAlone.Length > 0) blackWall = false;
            var bad = new List<string>(); string want = (minutes * 60).ToString(), before = old.Get("screenoff.set", null); bool first = !old.Has("screenoff");
            if (screenOff && (screenOff = Try(bad, KeepScreenOff))) old.Set("screenoff.set", want);
            if (dark) { Keep(Themes, "AppsUseLightTheme", 0); Keep(Themes, "SystemUsesLightTheme", 0); }
            if (blackWall && !(old.Has(Desk + "|WallPaper") && Bare())) KeepPicture();
            if (hideBar && !(old.Has("taskbar") && (GetBar() & 1) == 1)) old.Set("taskbar", GetBar().ToString());
            old.Save();     // saved before anything is changed

            if (screenOff && !Try(bad, delegate { SetScreenOff(Plan(), uint.Parse(want)); })) { if (first) Forget("screenoff", "screenoff.plan", "screenoff.set"); else if (before != null) old.Set("screenoff.set", before); else Forget("screenoff.set"); old.Save(); }
            if (dark) Try(bad, delegate { Put(Themes, "AppsUseLightTheme", 0); Put(Themes, "SystemUsesLightTheme", 0); });
            if (blackWall) Try(bad, delegate { Put(Cols, "Background", "0 0 0"); Put(Walls, "BackgroundType", 1); Show("", 0); });
            if (hideBar) Try(bad, delegate { SetBar(GetBar() | 1); });
            if (live && (dark || blackWall)) Announce();
            Tell(bad);
        }

        /// Brings the old values back. What the person has changed since then is left as it is. A step that fails is kept, so that Undo can be pressed again.
        public void Undo()
        {
            var bad = new List<string>(); Chosen = false;
            if (Try(bad, UndoScreenOff)) Forget("screenoff", "screenoff.plan", "screenoff.set");
            if (Try(bad, delegate { int s; if (int.TryParse(old.Get("taskbar", ""), out s) && (GetBar() & 1) == 1) SetBar(s); })) Forget("taskbar");
            foreach (var n in new[] { "AppsUseLightTheme", "SystemUsesLightTheme" }) { string k = Themes + "|" + n; if (Try(bad, delegate { if (Ours(Themes, n, 0)) Restore(k); })) Forget(k); }
            if (old.Has(Desk + "|WallPaper") && Try(bad, UndoPicture)) Forget(Cols + "|Background", Walls + "|BackgroundType", Desk + "|WallPaper");
            if (live) Announce();
            old.Save(); Tell(bad);
        }
        /// Our black is replaced wherever it still is. A picture the person has chosen since stays, also when it is only on one of the screens.
        void UndoPicture()
        {
            var now = Pictures(); var saved = Saved(); string main = Main(), shown = Now(Desk, "WallPaper") as string ?? "", tone = Now(Cols, "Background") as string ?? Black; bool moves = Changing().Length > 0; var used = new List<string>();
            Chosen = moves || !Empty(shown) || !now.All(p => Empty(p.Value));
            if (tone != Black) old.Set(Cols + "|Background", "s:" + tone);       // another colour chosen since stays
            if (!Chosen)
            {
                foreach (var k in new[] { Cols + "|Background", Walls + "|BackgroundType", Desk + "|WallPaper" }) Restore(k);
                if (live || old.Get(Desk + "|WallPaper", "").StartsWith("s:")) { used.Add(Found(main)); Show(Found(main), ParseColour(old.Get(Cols + "|Background", ""))); }
                if (saved.Any(s => !Same(s.Value, main))) foreach (var s in saved) { used.Add(Found(s.Value)); PutPicture(s.Key, Found(s.Value)); }
            }
            else if (!moves)
            {
                if (tone == Black) { Restore(Cols + "|Background"); Tint(ParseColour(old.Get(Cols + "|Background", ""))); }
                foreach (var s in now.Where(p => Empty(p.Value)).Select(p => new KeyValuePair<string, string>(p.Key, Before(p.Key))).Concat(saved.Where(s => !now.Any(p => p.Key == s.Key))))       // black ones, and screens that are not connected now
                { string back = Found(s.Value); if (back.Length > 0) { used.Add(back); PutPicture(s.Key, back); } }
            }
            used.AddRange(InUse()); ForgetPictures(used);
        }

        static bool Try(List<string> bad, Action a) { try { a(); return true; } catch (Exception e) { bad.Add(e.Message); return false; } }
        static void Tell(List<string> bad) { if (bad.Count > 0) throw new Exception(string.Join(" ", bad.Distinct().ToArray())); }
        void Forget(params string[] keys) { foreach (var k in keys) old.Remove(k); }
        /// Is this still the value that Apply has set?
        bool Ours(string key, string name, int set) { object v = Now(key, name); return v is int && (int)v == set; }
        bool Bare() { return string.IsNullOrEmpty(Now(Desk, "WallPaper") as string) && (Now(Cols, "Background") as string ?? Black) == Black && Pictures().All(p => Empty(p.Value)) && Changing().Length == 0; }
        /// No picture, or one of the saved ones: Windows can go on naming the old one for a while after it was taken away. In the registry it is gone at once, so what stands there was chosen since.
        bool Empty(string picture)
        {
            if (picture.Length == 0) return true; if (!ask && Same(picture, Now(Desk, "WallPaper") as string ?? "")) return false;
            for (int i = 0; old.Has("picture" + i); i++) { string p = old.Get("picture" + i, ""); if (Same(picture, p) || Same(picture, CopyName(i, p))) return true; }
            return false;
        }
        static bool Same(string a, string b) { return a.Equals(b, StringComparison.OrdinalIgnoreCase); }
        /// The saved pictures: the one Windows names for all screens, and the one of each screen.
        string Main() { string v = old.Get(Desk + "|WallPaper", ""); return v.StartsWith("s:") ? v.Substring(2) : ""; }
        List<KeyValuePair<string, string>> Saved()
        {
            var o = new List<KeyValuePair<string, string>>(); for (int i = 0; old.Has("screen" + i); i++) { string v = old.Get("screen" + i, ""); int b = v.IndexOf('|'); if (b >= 0) o.Add(new KeyValuePair<string, string>(v.Substring(0, b), v.Substring(b + 1))); }
            return o;
        }
        string Before(string screen) { foreach (var s in Saved()) if (s.Key == screen) return s.Value; return Main(); }

        // ----- the pictures themselves. People move and delete files, so a copy is kept for Undo. -----
        string CopyName(int i, string picture) { string x = System.IO.Path.GetExtension(picture); return System.IO.Path.Combine(folder, "OLEDRest.background" + i + (x.Length > 0 && x.Length < 6 ? x : ".jpg")); }
        /// Saves the background. When Apply comes again, a screen that is black because of us keeps what was saved for it, and only what the person has chosen since is new.
        void KeepPicture()
        {
            bool again = old.Has(Desk + "|WallPaper"); string shown = Now(Desk, "WallPaper") as string ?? ""; bool fresh = !again || !Empty(shown); string main = fresh ? shown : Main();
            var each = Pictures(); var since = each.Select(e => e.Value).Where(p => !again || !Empty(p)).ToList(); if (fresh) since.Add(main);
            if (again) { var saved = Saved(); each = each.Select(p => Empty(p.Value) ? new KeyValuePair<string, string>(p.Key, Before(p.Key)) : p).Concat(saved.Where(s => !each.Any(p => p.Key == s.Key))).ToList(); }
            var all = new[] { main }.Concat(each.Select(e => e.Value)).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); Directory.CreateDirectory(folder);
            // New copies first, under another name. Only then the old ones go: one of them can be the last copy of a picture.
            for (int i = 0; i < all.Count; i++)
            {
                string from = since.Contains(all[i]) && File.Exists(all[i]) ? all[i] : Found(all[i]), to = CopyName(i, all[i]) + ".new"; if (!File.Exists(from)) from = fresh && all[i] == main ? WindowsCopy : "";
                try { Delete(to); if (from.Length > 0 && File.Exists(from) && new FileInfo(from).Length < 100000000) { File.Copy(from, to); File.SetAttributes(to, FileAttributes.Normal); } } catch (Exception) { }
            }
            ForgetPictures(InUse());
            for (int i = 0; i < all.Count; i++) { string c = CopyName(i, all[i]); old.Set("picture" + i, all[i]); try { if (File.Exists(c + ".new")) { Delete(c); Ini.Patiently(delegate { File.Move(c + ".new", c); }); } } catch (Exception) { } }
            bool plain = each.All(e => e.Value.Length == 0);       // no screen names a picture. If Windows does, it is the better guess: a picture too many is better than one lost
            for (int i = 0; i < each.Count; i++) old.Set("screen" + i, each[i].Key + "|" + (plain ? main : each[i].Value));
            if (fresh) { Keep(Desk, "WallPaper", null); Keep(Walls, "BackgroundType", null); }
            if (!again || (Now(Cols, "Background") as string ?? Black) != Black) Keep(Cols, "Background", null);
        }
        List<string> InUse() { var u = Pictures().Select(e => e.Value).ToList(); u.Add(Now(Desk, "WallPaper") as string ?? ""); return u; }
        /// Drops the saved pictures. A copy that is the background now has to stay.
        void ForgetPictures(List<string> used)
        {
            for (int i = 0; old.Has("screen" + i); i++) old.Remove("screen" + i);
            for (int i = 0; old.Has("picture" + i); i++)
            {
                string p = old.Get("picture" + i, ""); old.Remove("picture" + i);
                foreach (var c in new[] { CopyName(i, p), p }) if (Own(c) && !used.Contains(c, StringComparer.OrdinalIgnoreCase)) try { Delete(c); } catch (Exception) { }
            }
        }
        /// Also when the copy is read-only, as its original was.
        static void Delete(string file) { if (File.Exists(file)) { File.SetAttributes(file, FileAttributes.Normal); Ini.Patiently(delegate { File.Delete(file); }); } }
        /// Is this one of our copies? After an Undo such a copy can be the background.
        bool Own(string file) { return file.StartsWith(System.IO.Path.Combine(folder, "OLEDRest.background"), StringComparison.OrdinalIgnoreCase); }
        /// The picture where it always was, or our copy when it is gone or was only a passing copy, made by Windows or by us.
        string Found(string picture)
        {
            for (int i = 0; old.Has("picture" + i); i++) if (Same(old.Get("picture" + i, ""), picture))
            {
                bool passing = Own(picture) || picture.IndexOf(@"\Microsoft\Windows\Themes\", StringComparison.OrdinalIgnoreCase) >= 0;
                return (passing || !File.Exists(picture)) && File.Exists(CopyName(i, picture)) ? CopyName(i, picture) : picture;
            }
            return picture;
        }

        static int ParseColour(string v)
        {
            if (v.StartsWith("s:")) v = v.Substring(2); var p = v.Split(' '); int r, g, b;
            return p.Length == 3 && int.TryParse(p[0], out r) && int.TryParse(p[1], out g) && int.TryParse(p[2], out b) ? r | g << 8 | b << 16 : 0;
        }

        // ----- registry with backup. "d:" is a number, "s:" is text -----
        void Keep(string key, string name, int? ours)
        {
            string id = key + "|" + name; if (ours.HasValue && old.Has(id) && Ours(key, name, ours.Value)) return;      // our own value from last time is not worth saving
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

        int testBar; public Guid TestPlan = Guid.NewGuid(); public readonly Dictionary<Guid, uint> TestOff = new Dictionary<Guid, uint>(); public bool TestRefuse = false;
        int GetBar() { if (!live) return testBar; var b = new BAR(); b.Size = Marshal.SizeOf(typeof(BAR)); return SHAppBarMessage(4, ref b).ToInt32(); }
        void SetBar(int s)
        {
            if (!live) { testBar = s; return; }
            var b = new BAR(); b.Size = Marshal.SizeOf(typeof(BAR)); b.Wnd = FindWindow("Shell_TrayWnd", null); b.L = new IntPtr(s); SHAppBarMessage(10, ref b);
        }

        static Guid video = new Guid("7516b95f-f776-4464-8c53-06167f40cc99"), off = new Guid("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");
        /// The power plan in use. The time belongs to a plan, so both are saved.
        Guid Plan()
        {
            if (!live) return TestPlan; IntPtr s; uint e = PowerGetActiveScheme(IntPtr.Zero, out s); if (e != 0) throw new Exception("Windows did not tell its power plan (code " + e + ").");
            try { return (Guid)Marshal.PtrToStructure(s, typeof(Guid)); } finally { LocalFree(s); }
        }
        uint Read(Guid plan, out uint seconds)
        {
            if (!live) { if (!TestOff.TryGetValue(plan, out seconds)) seconds = 1800; return 0; }
            var p = Marshal.AllocHGlobal(16); try { Marshal.StructureToPtr(plan, p, false); return PowerReadACValueIndex(IntPtr.Zero, p, ref video, ref off, out seconds); } finally { Marshal.FreeHGlobal(p); }
        }
        public uint GetScreenOff() { uint v, e = Read(Plan(), out v); if (e != 0) throw new Exception("Windows did not tell the present screen-off time (code " + e + ")."); return v; }      // without it, Undo could not work
        void KeepScreenOff()
        {
            string plan = Plan().ToString(), now = GetScreenOff().ToString(), then = old.Get("screenoff.plan", plan);
            if (old.Has("screenoff") && then == plan && old.Get("screenoff.set", now) == now) { old.Set("screenoff.plan", plan); return; }     // version 1.0.0 did not note the plan
            if (then != plan) UndoScreenOff();      // another plan is in use now: the first one gets its own time back
            old.Set("screenoff", now); old.Set("screenoff.plan", plan);
        }
        void UndoScreenOff()
        {
            uint was, now; Guid plan; if (!uint.TryParse(old.Get("screenoff", ""), out was)) return; if (!Guid.TryParse(old.Get("screenoff.plan", ""), out plan)) plan = Plan();
            if (Read(plan, out now) == 2 || old.Get("screenoff.set", now.ToString()) != now.ToString()) return;      // that plan is gone, or the person chose another time
            SetScreenOff(plan, was);
        }
        void SetScreenOff(Guid plan, uint seconds)
        {
            if (!live) { if (TestRefuse) throw new Exception("refused"); TestOff[plan] = seconds; return; }
            var p = Marshal.AllocHGlobal(16);
            try
            {
                Marshal.StructureToPtr(plan, p, false); uint e = PowerWriteACValueIndex(IntPtr.Zero, p, ref video, ref off, seconds); if (e == 0 && plan == Plan()) PowerSetActiveScheme(IntPtr.Zero, p);
                if (e != 0) throw new Exception("Windows did not accept the screen-off time (code " + e + ").");
            }
            finally { Marshal.FreeHGlobal(p); }
        }
    }
}
