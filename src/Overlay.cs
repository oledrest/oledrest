using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OLEDRest
{
    /// A window that never takes focus and that screen readers of this app cannot see.
    class GhostForm : Form
    {
        readonly int extra;
        public bool Hidden;     // true when it is left out of screenshots and of our own readings
        public GhostForm(int extraStyle)
        {
            extra = extraStyle; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black; Text = "OLEDRest layer"; AutoScaleMode = AutoScaleMode.None;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x8 | extra; return p; } }   // no activate, tool window, topmost
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Hidden = Native.SetWindowDisplayAffinity(Handle, 0x11); }
        protected override void WndProc(ref Message m) { if (m.Msg != 0x02E0) base.WndProc(ref m); }      // keep the exact size when screens use different zoom levels
        public void Raise() { Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); }
    }

    /// One soft dark patch over one stuck logo or bar. Mouse clicks go straight through it.
    sealed class DimPatch : GhostForm
    {
        public readonly Zone Zone; public readonly Rectangle Area;
        double level; public bool Leaving; byte shown = 0;
        public DimPatch(Zone z, Rectangle place, double strength) : base(0x80000 | 0x20)
        {
            Zone = z; Area = place;
            Bounds = Area; Repaint(strength);
        }
        /// Draw it again, for example darker, without starting its slow fade again.
        public void Repaint(double strength) { using (var big = Draw(Zone, Area.Size, strength)) Native.SetLayered(Handle, big, Area.Location, shown); }

        static Bitmap Draw(Zone z, Size size, double strength)
        {
            int w = z.Cells.Width, h = z.Cells.Height; var px = new int[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = (int)(255 * strength * z.Mask[i]) << 24;
            var o = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (var s = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
            {
                var l = s.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                Marshal.Copy(px, 0, l.Scan0, px.Length); s.UnlockBits(l);
                using (var g = Graphics.FromImage(o)) using (var a = new ImageAttributes())
                {
                    a.SetWrapMode(WrapMode.TileFlipXY); g.CompositingMode = CompositingMode.SourceCopy;
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(s, new Rectangle(Point.Empty, size), 0, 0, w, h, GraphicsUnit.Pixel, a);
                }
            }
            return o;
        }

        /// Slow fade in, quick fade out. Returns false when it has faded away.
        public bool Step(double seconds, double fadeIn, bool lift)
        {
            if (Leaving || lift) level = Math.Max(0, level - seconds / 0.25);
            else level = Math.Min(1, level + seconds / fadeIn);
            byte a = (byte)(255 * level);
            if (a != shown) { shown = a; Native.SetLayeredAlpha(Handle, a); }
            return !(Leaving && level <= 0);
        }
        public double Level { get { return level; } }
    }

    /// Covers the screen with real black. Any movement or key removes it.
    sealed class BlackScreen : GhostForm
    {
        static Cursor none; readonly DateTime since = DateTime.UtcNow; public volatile bool Clicked;
        public BlackScreen(Rectangle b) : base(0)
        {
            Bounds = b;
            if (none == null) using (var x = new Bitmap(16, 16)) none = new Cursor(x.GetHicon());
            Cursor = none;
        }
        /// Normally the engine takes the black away. Should it ever hang, a click still does. Not in the first moment: that can be the second half of a double click on "Go black now".
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if ((DateTime.UtcNow - since).TotalSeconds > 2) { Clicked = true; Hide(); } }
    }

    /// Keeps the patches on screen in step with what the detector finds. Lives on the window thread.
    sealed class Patches : IDisposable
    {
        readonly List<DimPatch> list = new List<DimPatch>();
        readonly Timer t = new Timer(); DateTime last = DateTime.UtcNow;
        public double FadeIn = 40;
        public Patches() { t.Tick += delegate { Tick(); }; }
        public int Count { get { return list.Count(p => !p.Leaving); } }
        public IEnumerable<DimPatch> All { get { return list; } }

        public void Remove(ICollection<Zone> gone) { foreach (var p in list) if (gone.Contains(p.Zone)) p.Leaving = true; Wake(); }
        public void Add(IEnumerable<DimPatch> fresh)
        {
            foreach (var p in fresh) { p.Show(); p.Raise(); list.Add(p); }
            Wake();
        }
        public void ClearNow() { foreach (var p in list) p.Close(); list.Clear(); t.Stop(); }
        public void RaiseAll() { foreach (var p in list) p.Raise(); }
        public void Repaint(double strength) { foreach (var p in list) p.Repaint(strength); }

        void Wake() { if (!t.Enabled && list.Count > 0) { last = DateTime.UtcNow; t.Interval = 60; t.Start(); } }
        void Tick()
        {
            double dt = Math.Min(1, (DateTime.UtcNow - last).TotalSeconds); last = DateTime.UtcNow;
            bool cursor = Native.CursorVisible() && Native.IdleSeconds() < 60; var c = Cursor.Position; bool quick = false;      // a mouse that was left lying on something does not keep it bright
            foreach (var p in list.ToArray())
            {
                bool lift = cursor && Rectangle.Inflate(p.Area, 12, 12).Contains(c);      // look at something with the mouse and it brightens
                if (!p.Step(dt, FadeIn, lift)) { p.Close(); list.Remove(p); continue; }
                if (p.Leaving || (lift && p.Level > 0)) quick = true;
            }
            t.Interval = quick ? 30 : cursor ? 120 : 250;
            if (list.Count == 0) t.Stop();
        }
        public void Dispose() { ClearNow(); t.Dispose(); }
    }
}
