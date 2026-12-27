// Still, dark backgrounds with something moving in front: an evening sky with stars, a dark photo, film grain. There is nothing to protect there, and a patch would be a dark stain.
// Then the opposite: letters and icons on the same backgrounds must still be found.
using System; using System.Collections.Generic; using System.Drawing; using System.Linq; using System.Threading.Tasks;
using OLEDRest;
static class SkyTest
{
    const int W = 480, H = 270; static int bad; static void Check(bool ok, string s) { lock (typeof(SkyTest)) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + s); if (!ok) bad++; } }

    sealed class Scene
    {
        public readonly byte[] Pic = new byte[W * H * 4]; readonly double[] back = new double[W * H]; readonly Random r; readonly string kind; readonly int grain; readonly bool letters; readonly List<double[]> stars = new List<double[]>(); public readonly HashSet<int> Ink = new HashSet<int>();
        public Scene(string kind, int lo, int hi, int grain, bool letters, int seed)
        {
            this.kind = kind; this.grain = grain; this.letters = letters; r = new Random(seed); double turn = r.NextDouble() * 1.2 - 0.6;
            if (kind == "photo")
            {
                foreach (int n in new[] { 60, 24, 9 }) { int gw = W / n + 3, gh = H / n + 3; var g = new double[gw * gh]; for (int i = 0; i < g.Length; i++) g[i] = r.NextDouble() * n / 93.0; for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { double fx = x / (double)n, fy = y / (double)n; int ix = (int)fx, iy = (int)fy; fx -= ix; fy -= iy; back[y * W + x] += (g[iy * gw + ix] * (1 - fx) + g[iy * gw + ix + 1] * fx) * (1 - fy) + (g[(iy + 1) * gw + ix] * (1 - fx) + g[(iy + 1) * gw + ix + 1] * fx) * fy; } }
                for (int i = 0; i < back.Length; i++) back[i] = lo + (hi - lo) * back[i];
            }
            else for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) back[y * W + x] = lo + (hi - lo) * Math.Max(0, Math.Min(1, (y + turn * (x - W / 2)) / H));
            for (int i = 0; i < 140; i++) stars.Add(new[] { r.NextDouble() * W, r.NextDouble() * H, 0.5 + r.NextDouble() * 9, r.Next(20, 120) });
        }
        public void Draw()
        {
            var v = (double[])back.Clone(); foreach (var s in stars) { s[0] = (s[0] + s[2]) % W; int i = (int)s[1] * W + (int)s[0]; v[i] = Math.Min(255, v[i] + s[3]); }
            if (letters) for (int l = 0; l < 6; l++) for (int c = 0; c < 16; c++) { if ((l * 31 + c * 17) % 6 == 0) continue; for (int y = 0; y < 3; y++) for (int x = 0; x < 2; x++) { int i = (90 + l * 9 + y) * W + 40 + c * 4 + x; v[i] = 175; Ink.Add(i); } }
            for (int i = 0; i < v.Length; i++) for (int c = 0; c < 3; c++) Pic[i * 4 + c] = (byte)Math.Max(0, Math.Min(255, v[i] * (c == 0 ? 1 : c == 1 ? 0.75 : 0.9) + (grain > 0 ? r.Next(-grain, grain + 1) : 0)));
        }
    }
    static void Run(string kind, int lo, int hi, int grain, bool letters, bool full)
    {
        double worst = 0, ink = 0, most = 0; int wrong = 0, looks = 0; const int seeds = 4;
        for (int seed = 1; seed <= seeds; seed++)
        {
            var s = new Scene(kind, lo, hi, grain, letters, seed); var d = new Detector(); var on = new List<Zone>(); double every = full ? 10 : 4;
            for (double t = 0; t < 900; t += every)
            {
                s.Draw(); d.Add(s.Pic, every); var gone = new List<Zone>(); var more = Engine.Choose(d, on, full, z => true, gone); foreach (var g in gone) on.Remove(g); on.AddRange(more);
                var under = new HashSet<int>(); foreach (var z in on) for (int k = 0; k < z.Mask.Length; k++) if (z.Mask[k] > 0.3f) under.Add((z.Cells.Y + k / z.Cells.Width) * W + z.Cells.X + k % z.Cells.Width);
                int stain = under.Count(i => { int x = i % W, y = i / W; return !letters || x < 26 || x > 118 || y < 76 || y > 154; }); looks++; if (stain > 0) wrong++; worst = Math.Max(worst, 100.0 * stain / (W * H)); most = Math.Max(most, on.Count);
                if (t >= 600 && s.Ink.Count > 0) ink = Math.Max(ink, under.Count(i => s.Ink.Contains(i)) / (double)s.Ink.Count);
            }
        }
        Check(worst < 0.05 && (!letters || ink > 0.9), string.Format("{0} {1}-{2}, grain {3}, {4}{5}: stains in {6} of {7} looks, at most {8:0.00}% of the screen{9}", kind, lo, hi, grain, full ? "full screen" : "desktop", letters ? ", with letters" : "", wrong, looks, worst, letters ? string.Format(", {0:0}% of the letters covered", ink * 100) : ""));
    }
    static int Main()
    {
        System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.Idle; var jobs = new List<Action>();
        foreach (var k in new[] { "sky", "photo" }) foreach (var l in new[] { new[] { 10, 95 }, new[] { 40, 80 }, new[] { 60, 110 }, new[] { 20, 160 } }) foreach (int g in new[] { 0, 4 }) foreach (bool full in new[] { true, false })
        { string kind = k; int lo = l[0], hi = l[1], gr = g; bool f = full; jobs.Add(() => Run(kind, lo, hi, gr, false, f)); }
        foreach (var l in new[] { new[] { 8, 30 }, new[] { 20, 60 } }) foreach (int g in new[] { 0, 4 }) foreach (bool full in new[] { true, false }) { int lo = l[0], hi = l[1], gr = g; bool f = full; jobs.Add(() => Run("sky", lo, hi, gr, true, f)); }
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2) }, j => j());
        Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
    }
}
