// Draws every icon file from the one logo in src\App.cs.
// Icons ico <file.ico>  |  Icons store <folder>
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Imaging; using System.IO; using System.Linq;
using OLEDRest;
static class Icons
{
    static readonly Color Green = Color.FromArgb(62, 178, 148);
    /// "part" is how much of the picture the logo fills
    static Bitmap Draw(int size, bool tile, double part)
    {
        var b = new Bitmap(size, size, PixelFormat.Format32bppArgb); using (var g = Graphics.FromImage(b)) { float s = (float)(size * part), o = (size - s) / 2; Look.Logo(g, new RectangleF(o, o, s, s), Green, tile); } return b;
    }
    static void Save(string folder, string name, int size, bool tile, double part) { using (var b = Draw(size, tile, part)) b.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png); }

    static int Main(string[] a)
    {
        if (a[0] == "ico")
        {
            var sizes = new[] { 16, 20, 24, 32, 40, 48, 64, 256 }; var each = new List<byte[]>();
            foreach (int n in sizes) using (var b = Draw(n, n >= 24, 1)) each.Add(n == 256 ? Png(b) : Dib(b));
            using (var w = new BinaryWriter(File.Create(a[1])))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length); int at = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++) { w.Write((byte)sizes[i]); w.Write((byte)sizes[i]); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(each[i].Length); w.Write(at); at += each[i].Length; }
                foreach (var e in each) w.Write(e);
            }
            return 0;
        }
        Directory.CreateDirectory(a[1]);
        foreach (int p in new[] { 100, 125, 150, 200, 400 })
        {
            Save(a[1], "Square44x44Logo.scale-" + p, 44 * p / 100, true, 1); Save(a[1], "StoreLogo.scale-" + p, 50 * p / 100, true, 1); Save(a[1], "Square150x150Logo.scale-" + p, 150 * p / 100, true, 0.6);
        }
        foreach (int n in new[] { 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256 })
            foreach (var kind in new[] { "", "_altform-unplated", "_altform-lightunplated" }) Save(a[1], "Square44x44Logo.targetsize-" + n + kind, n, n >= 24, 1);
        return 0;
    }
    static byte[] Png(Bitmap b) { using (var m = new MemoryStream()) { b.Save(m, ImageFormat.Png); return m.ToArray(); } }
    /// the old form of a small icon: colours from the bottom up, then an empty mask
    static byte[] Dib(Bitmap b)
    {
        int n = b.Width; using (var m = new MemoryStream()) using (var w = new BinaryWriter(m))
        {
            w.Write(40); w.Write(n); w.Write(n * 2); w.Write((short)1); w.Write((short)32); w.Write(0); w.Write(n * n * 4); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
            for (int y = n - 1; y >= 0; y--) for (int x = 0; x < n; x++) w.Write(b.GetPixel(x, y).ToArgb());
            w.Write(new byte[(n + 31) / 32 * 4 * n]); return m.ToArray();
        }
    }
}
