// What is different when the app was installed from the Microsoft Store. There, Windows keeps an app's registry changes to itself, so some things need another way.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Windows.ApplicationModel;
using Windows.Foundation;

namespace OLEDRest
{
    static class Store
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetCurrentPackageFamilyName(ref int n, StringBuilder s);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetCurrentPackagePath(ref int n, StringBuilder s);
        delegate int Ask(ref int n, StringBuilder s);
        static string Say(Ask f) { int n = 0; if (f(ref n, null) != 122) return ""; var s = new StringBuilder(n); return f(ref n, s) == 0 ? s.ToString() : ""; }

        static readonly string family = Family();
        static string Family()
        {
            // An app that is opened from another Store app is told the name of that one, so look at the folder as well.
            string at = Say(GetCurrentPackagePath); return at.Length > 0 && Application.ExecutablePath.StartsWith(at.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) ? Say(GetCurrentPackageFamilyName) : "";
        }
        public static bool On { get { return family.Length > 0; } }
        /// The app's own folder by its real name, so that Windows can also open the background picture in it.
        public static string Folder(string local) { return Path.Combine(local, "Packages", family, "LocalState"); }

        // ----- start with Windows -----
        static T Wait<T>(IAsyncOperation<T> o) { for (int i = 0; i < 300 && o.Status == AsyncStatus.Started; i++) Thread.Sleep(10); return o.GetResults(); }
        static StartupTask Task() { return Wait(StartupTask.GetAsync("OLEDRestStart")); }
        static bool Good(StartupTaskState s) { return s == StartupTaskState.Enabled || s == StartupTaskState.EnabledByPolicy; }
        public static bool StartOn() { try { return Good(Task().State); } catch (Exception) { return false; } }
        /// False when it was switched off in Windows itself: then only the person can switch it on again, there.
        public static bool SetStart(bool on)
        {
            try { var t = Task(); if (on) return Good(Wait(t.RequestEnableAsync())); t.Disable(); return true; } catch (Exception) { return false; }
        }

        /// True when Windows opened the app at sign-in. Then its window stays closed.
        public static bool AtSignIn() { try { return On && Kind() == Windows.ApplicationModel.Activation.ActivationKind.StartupTask; } catch (Exception) { return false; } }
        static Windows.ApplicationModel.Activation.ActivationKind Kind() { var a = AppInstance.GetActivatedEventArgs(); return a == null ? Windows.ApplicationModel.Activation.ActivationKind.Launch : a.Kind; }

        public static void Page(string name) { try { Process.Start("ms-settings:" + name); } catch (Exception) { } }
    }
}
