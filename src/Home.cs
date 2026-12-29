// Where OLEDRest keeps its own files, and the desktop background of every screen.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace OLEDRest
{
    /// The settings and the undo file live in the person's own Windows folder, so moving or deleting the app does not lose them.
    static class Home
    {
        public static string Folder(string local, string besideApp)
        {
            if (string.IsNullOrEmpty(local)) return besideApp; string to = Store.On ? Store.Folder(local) : Path.Combine(local, "OLEDRest");
            try { Directory.CreateDirectory(to); if (Store.On) Bring(Path.Combine(local, "OLEDRest"), to); } catch (Exception) { }
            return Directory.Exists(to) ? to : besideApp;
        }
        /// The first start after changing from the zip to the Store version: take the settings, the list and the undo file along.
        public static void Bring(string from, string to)
        {
            if (!Directory.Exists(from) || Directory.GetFiles(to, "OLEDRest.*").Length > 0) return;
            foreach (var f in Directory.GetFiles(from, "OLEDRest.*")) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), false);
        }
    }

    static class Backdrop
    {
        [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDesktopWallpaper
        {
            [PreserveSig] int SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string file);
            [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] out string file);
            [PreserveSig] int GetMonitorDevicePathAt(uint i, [MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetMonitorDevicePathCount(out uint n);
            [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string id, out Native.RECT r);
            [PreserveSig] int SetBackgroundColor(uint c); [PreserveSig] int GetBackgroundColor(out uint c);
            [PreserveSig] int SetPosition(int p); [PreserveSig] int GetPosition(out int p);
            [PreserveSig] int SetSlideshow(IntPtr items); [PreserveSig] int GetSlideshow(out IntPtr items);
            [PreserveSig] int SetSlideshowOptions(int o, uint tick); [PreserveSig] int GetSlideshowOptions(out int o, out uint tick);
            [PreserveSig] int AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string id, int direction); [PreserveSig] int GetStatus(out int s);
        }
        static IDesktopWallpaper Open() { return (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD"))); }

        /// The picture on each connected screen: name of the screen, then the file. Empty when Windows does not say.
        public static List<KeyValuePair<string, string>> Pictures()
        {
            var o = new List<KeyValuePair<string, string>>();
            try
            {
                var w = Open(); uint n; if (w.GetMonitorDevicePathCount(out n) != 0) return o;
                for (uint i = 0; i < n; i++)
                {
                    string id, file; Native.RECT r; if (w.GetMonitorDevicePathAt(i, out id) != 0 || w.GetMonitorRECT(id, out r) != 0 || r.R <= r.L) continue;      // Windows also remembers screens that are gone
                    if (w.GetWallpaper(id, out file) == 0) o.Add(new KeyValuePair<string, string>(id, file ?? ""));
                }
            }
            catch (Exception) { }
            return o;
        }
        /// The picture on all screens (empty when there is none or each has its own), and the colour behind it as Windows writes it, "0 0 0".
        public static string Picture() { try { string f; return Open().GetWallpaper(null, out f) == 0 && f != null ? f : ""; } catch (Exception) { return ""; } }
        public static string Colour() { try { uint c; return Open().GetBackgroundColor(out c) == 0 ? (c & 255) + " " + (c >> 8 & 255) + " " + (c >> 16 & 255) : "0 0 0"; } catch (Exception) { return "0 0 0"; } }
        /// One picture, or none, on every screen, and the colour behind it. Windows itself writes it down, so it also stays when a Store app asks.
        public static void Everywhere(string file, int colour) { try { var w = Open(); w.SetBackgroundColor((uint)colour); w.SetWallpaper(null, file); } catch (Exception) { } }
        public static void Tint(int colour) { try { Open().SetBackgroundColor((uint)colour); } catch (Exception) { } }
        public static void Put(string id, string file) { try { Open().SetWallpaper(id, file); } catch (Exception) { } }

        /// "slideshow" or "Spotlight" when Windows changes the picture by itself. Those cannot be put back by an app, so they are left alone.
        public static string Changing()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers"))
            { object t = k == null ? null : k.GetValue("BackgroundType"); if (t is int) { if ((int)t == 2) return "slideshow"; if ((int)t == 3) return "Spotlight"; } }
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\DesktopSpotlight\Settings"))
            { object t = k == null ? null : k.GetValue("EnabledState"); if (t is int && (int)t == 1) return "Spotlight"; }
            try { int s; if (Open().GetStatus(out s) == 0 && (s & 2) != 0) return "slideshow"; } catch (Exception) { }
            return "";
        }
    }
}
