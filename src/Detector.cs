// Finds bright things that stay in the same place: logos, health bars and toolbars, and after a longer time also text and menus.
// Works on small pictures, 480x270 for a normal wide screen. It has no Windows dependencies, so it can be tested on its own.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace OLEDRest
{
    sealed class Zone
    {
        public Rectangle Cells;     // position in the small picture
        public float[] Mask;        // 0..1, soft edges, Cells.Width * Cells.Height
        public int[] Bright;        // the stuck bright pixels themselves
        public double Score;
        public int[] Rim;           // the spots just around it
        public bool Text;           // found by the slower rule for text, menus and icons
    }

    sealed class Detector
    {
        readonly int W, H, N;
        public const int Tolerance = 14;        // colour change (of 255) that still counts as "the same"
        public const int BrightLevel = 100;     // darker pixels hardly wear, so they are left alone
        const int Join = 3, Box = 24, MaxZones = 10, MinPixels = 4;
        const double BigDensity = 0.5, MaxTotalArea = 0.12;

        public const int TextLevel = 70;        // thin letters look darker in the small picture than they are on screen
        const int TextJoin = 8, Fill = 4, Away = 16;
        const double Contrast = 0.25;           // a letter has something right beside it that is darker by this part, and by at least 24. A sky, a dark photo or film grain does not
        const int Least = 24;

        public const int PageLevel = 100;       // a background this light is a page, a photo or a sky. A patch on it is a dark stain, so nothing there is dimmed
        const int Around = 8, Ring = 6;
        public bool Desktop = true;             // false while a game or film fills the screen
        public double Calm = 8;                 // seconds a spot must have been light to count as a page. Longer in games, where bright things rush past

        const double Settled = 0.13;            // a new patch needs spots that rested without a break for this part of NeedSeconds, 23 seconds. A moment can be chance on a page that moves
        const int Looks = 3;                    // looks after which something new counts as resting
        const double Replaced = 0.4;            // something new that stayed for this part of NeedSeconds, 72 seconds, has replaced the old for good

        public double NeedSeconds = 180, TextSeconds = 300;

        readonly byte[] refs, prev, level, rest; readonly float[] age, light, run, stay; readonly bool[] same; int[] pages, inner; bool started;
        public Detector() : this(480, 270) { }
        public Detector(int w, int h) { W = w; H = h; N = w * h; refs = new byte[N * 4]; prev = new byte[N * 4]; level = new byte[N]; age = new float[N]; light = new float[N]; same = new bool[N]; run = new float[N]; stay = new float[N]; rest = new byte[N]; }

        public int Size { get { return N; } }
        public double Changed { get; private set; }      // share of the picture that changed since the last sample
        public double Brightness { get; private set; }   // average 0..255

        public void Reset() { started = false; Array.Clear(age, 0, N); Array.Clear(light, 0, N); Array.Clear(run, 0, N); Array.Clear(stay, 0, N); Array.Clear(rest, 0, N); pages = inner = null; }

        public void Add(byte[] rgb, double seconds)
        {
            if (!started) { Buffer.BlockCopy(rgb, 0, refs, 0, N * 4); Buffer.BlockCopy(rgb, 0, prev, 0, N * 4); started = true; seconds = 0; }
            float cap = (float)(NeedSeconds * 2.5), known = (float)(NeedSeconds * Replaced), dt = (float)seconds; int moved = 0; long sum = 0;
            for (int i = 0, p = 0; i < N; i++, p += 4)
            {
                int b = rgb[p], g = rgb[p + 1], r = rgb[p + 2];
                if (Math.Abs(b - prev[p]) > Tolerance || Math.Abs(g - prev[p + 1]) > Tolerance || Math.Abs(r - prev[p + 2]) > Tolerance) { moved++; rest[i] = 1; stay[i] = 0; } else { stay[i] = Math.Min(known, stay[i] + dt); if (rest[i] < 200) rest[i]++; }
                bool s = Math.Abs(b - refs[p]) <= Tolerance && Math.Abs(g - refs[p + 1]) <= Tolerance && Math.Abs(r - refs[p + 2]) <= Tolerance;
                if (s) { age[i] = Math.Min(cap, age[i] + dt); run[i] = Math.Min(cap, run[i] + dt); }
                else
                {
                    run[i] = 0; age[i] -= 3 * dt;       // a short menu or flash does not erase what was learned
                    if (age[i] <= 0 || stay[i] >= known) { age[i] = run[i] = stay[i]; refs[p] = (byte)b; refs[p + 1] = (byte)g; refs[p + 2] = (byte)r; s = true; }
                }
                same[i] = s;
                int v = Math.Max(b, Math.Max(g, r)); level[i] = (byte)v; sum += v; light[i] = v < PageLevel ? -1 : light[i] < 0 ? 0 : Math.Min(1000, light[i] + dt);
            }
            Buffer.BlockCopy(rgb, 0, prev, 0, N * 4);
            pages = inner = null; Changed = moved / (double)N; Brightness = sum / (double)N;
        }

        /// True while most of what the zone was made for is still on screen.
        public bool StillThere(Zone z)
        {
            int ok = 0, low = z.Text ? TextLevel - 10 : BrightLevel; foreach (int i in z.Bright) if (same[i] && level[i] >= low && !(z.Text && OnPage(i))) ok++;
            if (ok < z.Bright.Length * (z.Text ? 0.85 : 0.6)) return false;
            return z.Text ? !Stains(z) : !OnPage(z);
        }

        bool Page(int i) { return light[i] >= Calm && level[i] >= PageLevel; }
        /// True for a spot in the middle of something light. Letters on a dark background never fill their surroundings like that.
        bool OnPage(int i)
        {
            PageSums(); int x = i % W, y = i / W, all = (Math.Min(W, x + Around + 1) - Math.Max(0, x - Around)) * (Math.Min(H, y + Around + 1) - Math.Max(0, y - Around));
            return Near(pages, i, Around) > 0.55 * all;
        }
        int[] PageSums() { if (pages == null) { var m = new bool[N]; for (int k = 0; k < N; k++) m[k] = Page(k); pages = Sums(m); } return pages; }
        /// True right from the edge of a page on. The soft edge of a patch ends there.
        bool Paper(int i)
        {
            if (!Page(i)) return false; if (inner == null) { PageSums(); var m = new bool[N]; for (int k = 0; k < N; k++) m[k] = Page(k) && OnPage(k); inner = Sums(m); }
            return Near(inner, i, 3) > 0;
        }
        /// True for a logo or bar with mostly light surroundings, for example a white part of a white page that was left over between scrolled lines.
        bool OnPage(Zone z) { int n = 0; foreach (int i in z.Rim) if (Page(i)) n++; return n > 0.5 * z.Rim.Length; }
        /// On the desktop: true for a leftover piece of a page. The same colour simply goes on beside it, while a logo ends where it ends.
        bool GoesOn(int[] bright, bool[] m)
        {
            int open = 0, all = 0; foreach (int i in bright)
            {
                int x = i % W; foreach (int j in new[] { x > 0 ? i - 1 : -1, x < W - 1 ? i + 1 : -1, i - W, i + W })
                { if (j < 0 || j >= N || m[j]) continue; all++; if (level[j] >= BrightLevel && Math.Abs(level[j] - level[i]) <= 3) open++; }
            }
            return open >= 2 && open > 0.08 * all;
        }
        /// A logo is clearly brighter than what is around it. A part of a picture is not.
        bool StandsOut(Zone z) { double min = 0.75 * z.Score / z.Bright.Length; int n = 0; foreach (int i in z.Rim) if (level[i] >= min) n++; return n <= 0.5 * z.Rim.Length; }
        /// True when a page has opened under the edge of a text patch.
        bool Stains(Zone z)
        {
            int n = 0, all = 0; var own = new HashSet<int>(z.Bright);
            for (int k = 0; k < z.Mask.Length; k++) { if (z.Mask[k] < 0.3f) continue; all++; int i = (z.Cells.Y + k / z.Cells.Width) * W + z.Cells.X + k % z.Cells.Width; if (Page(i) && !own.Contains(i) && OnPage(i)) n++; }
            return n > 6 && n > 0.02 * all;
        }

        /// True for the leftovers of a page that was scrolled or replaced: here and there a new letter is as bright as the old one was.
        /// Then most of the bright things around it have only just come, or were there for long and are gone now.
        bool Leftover(List<int> cells, int[] bright, double need)
        {
            int other = 0; foreach (int i in cells)
            {
                if (same[i]) { if (age[i] < need && rest[i] >= Looks && level[i] >= TextLevel) other++; continue; }
                if (age[i] >= need / 3 ? Math.Max(level[i], Math.Max(refs[i * 4], Math.Max(refs[i * 4 + 1], refs[i * 4 + 2]))) >= TextLevel : rest[i] >= Looks && level[i] >= TextLevel) other++;
            }
            return bright.Length < other;
        }

        /// How many bright spots of a new zone already lie under an old one, 0..1.
        public double Under(Zone old, Zone fresh)
        {
            int n = 0; foreach (int i in fresh.Bright) if (Covers(old, i)) n++; return n / (double)Math.Max(1, fresh.Bright.Length);
        }
        bool Covers(Zone z, int i) { int x = i % W - z.Cells.X, y = i / W - z.Cells.Y; return x >= 0 && y >= 0 && x < z.Cells.Width && y < z.Cells.Height && z.Mask[y * z.Cells.Width + x] > 0.5f; }

        /// Text, menus and icons that stay for longer, for example the side bar of an app. Filled bright areas, such as a white page or a photo, are left alone.
        public List<Zone> FindText(IEnumerable<Zone> have, int most, double maxArea)
        {
            double calm = Calm; Calm = 0; pages = inner = null;       // a new patch is never put on anything that is light right now, not even for a moment
            try { return LookForText(have, most, maxArea); } finally { Calm = calm; pages = inner = null; }
        }
        List<Zone> LookForText(IEnumerable<Zone> have, int most, double maxArea)
        {
            var m = new bool[N]; var o = new List<Zone>(); float need = (float)TextSeconds, calm = (float)(NeedSeconds * Settled); bool any = false;
            for (int i = 0; i < N; i++) if (same[i] && run[i] >= calm && age[i] >= need && level[i] >= TextLevel) m[i] = any = true;
            if (!any) return o;
            var sum = Sums(m); var core = new bool[N]; double full = (2 * Fill + 1) * (2 * Fill + 1);
            for (int i = 0; i < N; i++) core[i] = m[i] && !Page(i) && Near(sum, i, Fill) >= full * 0.9;       // letters never fill a square of this size
            var dark = Darkest(Fill); for (int i = 0; i < N; i++) if (m[i] && level[i] - dark[i] < Math.Max(Least, Contrast * level[i])) m[i] = false;
            Flat(m); sum = Sums(core); OnPage(0); var edge = new bool[N]; for (int i = 0; i < N; i++) edge[i] = Page(i) && Near(pages, i, Fill) >= full * 0.9; var near = Sums(edge);
            for (int i = 0; i < N; i++) if (m[i] && (OnPage(i) || Near(near, i, Fill + 2) > 0 || Near(sum, i, Away) > 0)) m[i] = false;
            foreach (var z in have) for (int k = 0; k < z.Mask.Length; k++) if (z.Mask[k] > 0.5f) m[(z.Cells.Y + k / z.Cells.Width) * W + z.Cells.X + k % z.Cells.Width] = false;

            var d = Grow(m, TextJoin); for (int i = 0; i < N; i++) if (d[i] && !m[i] && Page(i) && OnPage(i)) d[i] = false;       // never over the edge onto a page
            var seen = new bool[N]; var stack = new Stack<int>();
            for (int start = 0; start < N; start++)
            {
                if (!d[start] || seen[start]) continue;
                seen[start] = true; stack.Push(start); var cells = new List<int>(); int x0 = W, y0 = H, x1 = 0, y1 = 0;
                while (stack.Count > 0)
                {
                    int i = stack.Pop(); cells.Add(i); int x = i % W, y = i / W; if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
                    if (x > 0 && d[i - 1] && !seen[i - 1]) { seen[i - 1] = true; stack.Push(i - 1); }
                    if (x < W - 1 && d[i + 1] && !seen[i + 1]) { seen[i + 1] = true; stack.Push(i + 1); }
                    if (y > 0 && d[i - W] && !seen[i - W]) { seen[i - W] = true; stack.Push(i - W); }
                    if (y < H - 1 && d[i + W] && !seen[i + W]) { seen[i + W] = true; stack.Push(i + W); }
                }
                var bright = cells.Where(i => m[i]).ToArray(); if (bright.Length < MinPixels || Leftover(cells, bright, need)) continue;
                var z = Make(cells, bright, x0, y0, x1, y1); z.Text = true; o.Add(z);
            }
            double area = 0; return o.OrderByDescending(z => z.Score).Where(z => { double a = z.Mask.Sum() / N; if (area + a > maxArea) return false; area += a; return true; }).Take(Math.Max(0, most)).ToList();
        }
        /// Takes out even areas. Five spots in a row with the same brightness are a page, a picture or a line, never letters.
        void Flat(bool[] m)
        {
            var f = new bool[N]; foreach (int step in new[] { 1, W })
                for (int a = 0; a < (step == 1 ? H : W); a++)
                {
                    int first = step == 1 ? a * W : a, n = step == 1 ? W : H, run = 1;
                    for (int k = 1; k <= n; k++)
                    {
                        int i = first + k * step; if (k < n && Math.Abs(level[i] - level[i - step]) <= 3) { run++; continue; }
                        if (run >= 5) for (int j = 1; j <= run; j++) f[i - j * step] = true; run = 1;
                    }
                }
            for (int i = 0; i < N; i++) if (f[i]) m[i] = false;
        }
        /// The darkest spot at most "by" away, for every spot.
        byte[] Darkest(int by)
        {
            var a = new byte[N]; var b = new byte[N];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { byte v = 255; for (int k = Math.Max(0, x - by), e = Math.Min(W - 1, x + by); k <= e; k++) if (level[y * W + k] < v) v = level[y * W + k]; a[y * W + x] = v; }
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { byte v = 255; for (int k = Math.Max(0, y - by), e = Math.Min(H - 1, y + by); k <= e; k++) if (a[k * W + x] < v) v = a[k * W + x]; b[y * W + x] = v; }
            return b;
        }
        int[] Sums(bool[] m)
        {
            var s = new int[(W + 1) * (H + 1)];
            for (int y = 0; y < H; y++) { int row = 0; for (int x = 0; x < W; x++) { if (m[y * W + x]) row++; s[(y + 1) * (W + 1) + x + 1] = s[y * (W + 1) + x + 1] + row; } }
            return s;
        }
        /// How many marked spots are at most "by" away.
        int Near(int[] s, int i, int by)
        {
            int x = i % W, y = i / W, l = Math.Max(0, x - by), r = Math.Min(W, x + by + 1), t = Math.Max(0, y - by), b = Math.Min(H, y + by + 1);
            return s[b * (W + 1) + r] - s[t * (W + 1) + r] - s[b * (W + 1) + l] + s[t * (W + 1) + l];
        }

        public List<Zone> Find()
        {
            var m = new bool[N]; float need = (float)NeedSeconds, calm = (float)(NeedSeconds * Settled);
            for (int i = 0; i < N; i++) m[i] = same[i] && run[i] >= calm && age[i] >= need && level[i] >= BrightLevel;
            var d = Grow(m, Join);

            // How full is the area around each pixel? Pages, text blocks and sky are "big" and are left alone.
            var sum = new int[(W + 1) * (H + 1)];
            for (int y = 0; y < H; y++) { int row = 0; for (int x = 0; x < W; x++) { if (d[y * W + x]) row++; sum[(y + 1) * (W + 1) + x + 1] = sum[y * (W + 1) + x + 1] + row; } }
            double full = (2 * Box + 1) * (2 * Box + 1);

            var seen = new bool[N]; var stack = new Stack<int>(); var found = new List<Zone>();
            for (int start = 0; start < N; start++)
            {
                if (!d[start] || seen[start]) continue;
                seen[start] = true; stack.Push(start);
                var cells = new List<int>(); bool big = false; int x0 = W, y0 = H, x1 = 0, y1 = 0;
                while (stack.Count > 0)
                {
                    int i = stack.Pop(); cells.Add(i); int x = i % W, y = i / W;
                    if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
                    if (!big)
                    {
                        int l = Math.Max(0, x - Box), r = Math.Min(W, x + Box + 1), t = Math.Max(0, y - Box), b = Math.Min(H, y + Box + 1);
                        int c = sum[b * (W + 1) + r] - sum[t * (W + 1) + r] - sum[b * (W + 1) + l] + sum[t * (W + 1) + l];
                        if (c > BigDensity * full) big = true;
                    }
                    if (x > 0 && d[i - 1] && !seen[i - 1]) { seen[i - 1] = true; stack.Push(i - 1); }
                    if (x < W - 1 && d[i + 1] && !seen[i + 1]) { seen[i + 1] = true; stack.Push(i + 1); }
                    if (y > 0 && d[i - W] && !seen[i - W]) { seen[i - W] = true; stack.Push(i - W); }
                    if (y < H - 1 && d[i + W] && !seen[i + W]) { seen[i + W] = true; stack.Push(i + W); }
                }
                if (big) continue;
                var bright = cells.Where(i => m[i]).ToArray();
                if (bright.Length < MinPixels || (Desktop && GoesOn(bright, m)) || Leftover(cells, bright, need)) continue;
                var z = Make(cells, bright, x0, y0, x1, y1); if (!OnPage(z) && StandsOut(z)) found.Add(z);
            }

            var keep = new List<Zone>(); double area = 0;
            foreach (var z in found.OrderByDescending(z => z.Score))
            {
                double a = z.Cells.Width * (double)z.Cells.Height / N;
                if (keep.Count >= MaxZones) break;
                if (area + a > MaxTotalArea) continue;
                area += a; keep.Add(z);
            }
            return keep;
        }

        Zone Make(List<int> cells, int[] bright, int x0, int y0, int x1, int y1)
        {
            const int soft = 3;
            var r = Rectangle.Intersect(Rectangle.FromLTRB(x0 - soft, y0 - soft, x1 + 1 + soft, y1 + 1 + soft), new Rectangle(0, 0, W, H));
            var a = new float[r.Width * r.Height];
            foreach (int i in cells) a[(i / W - r.Y) * r.Width + i % W - r.X] = 1f;
            a = Blur(Blur(a, r.Width, r.Height), r.Width, r.Height); var own = new HashSet<int>(bright);
            for (int k = 0; k < a.Length; k++) { if (a[k] == 0) continue; int i = (r.Y + k / r.Width) * W + r.X + k % r.Width; if (Paper(i) && !own.Contains(i)) a[k] = 0; }
            double score = 0; foreach (int i in bright) score += level[i];
            return new Zone { Cells = r, Mask = a, Bright = bright, Score = score, Rim = Edge(cells, x0, y0, x1, y1) };
        }

        int[] Edge(List<int> cells, int x0, int y0, int x1, int y1)
        {
            int l = Math.Max(0, x0 - Ring), t = Math.Max(0, y0 - Ring), w = Math.Min(W - 1, x1 + Ring) - l + 1, h = Math.Min(H - 1, y1 + Ring) - t + 1;
            var m = new bool[w * h]; foreach (int i in cells) m[(i / W - t) * w + i % W - l] = true; var d = Grow(m, Ring, w, h); var o = new List<int>();
            for (int k = 0; k < d.Length; k++) if (d[k] && !m[k]) o.Add((t + k / w) * W + l + k % w);
            return o.ToArray();
        }

        static float[] Blur(float[] s, int w, int h)
        {
            var o = new float[s.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float t = 0; int c = 0;
                    for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
                        {
                            int xx = Math.Min(w - 1, Math.Max(0, x + i)), yy = Math.Min(h - 1, Math.Max(0, y + j));
                            t += s[yy * w + xx]; c++;
                        }
                    o[y * w + x] = t / c;
                }
            return o;
        }

        bool[] Grow(bool[] m, int by) { return Grow(m, by, W, H); }
        static bool[] Grow(bool[] m, int by, int W, int H)
        {
            var a = new bool[W * H]; var b = new bool[W * H];
            for (int y = 0; y < H; y++)
            {
                int last = -1000;
                for (int x = 0; x < W; x++) { if (m[y * W + x]) last = x; if (x - last <= by) a[y * W + x] = true; }
                last = 100000;
                for (int x = W - 1; x >= 0; x--) { if (m[y * W + x]) last = x; if (last - x <= by) a[y * W + x] = true; }
            }
            for (int x = 0; x < W; x++)
            {
                int last = -1000;
                for (int y = 0; y < H; y++) { if (a[y * W + x]) last = y; if (y - last <= by) b[y * W + x] = true; }
                last = 100000;
                for (int y = H - 1; y >= 0; y--) { if (a[y * W + x]) last = y; if (last - y <= by) b[y * W + x] = true; }
            }
            return b;
        }
    }
}
