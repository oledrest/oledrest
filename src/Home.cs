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
            try { Directory.CreateDirectory(to); } catch (Exception) { }
            return Directory.Exists(to) ? to : besideApp;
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
        /// The colour behind the picture. Windows keeps this one also for a Store app.
        public static void Colour(int c) { try { Open().SetBackgroundColor((uint)c); } catch (Exception) { } }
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
