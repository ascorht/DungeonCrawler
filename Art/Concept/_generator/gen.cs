// DungeonCrawler pixel-art concept generator
// Run:  dotnet run gen.cs -- <outputDir>
// Produces native-resolution PNGs (for the game) plus scaled previews.
#:property Nullable=disable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

string outDir = args.Length > 0 ? args[0] : "out";
Gen.Run(outDir);

public delegate uint Brush(int x, int y);

public static class K
{
    public static uint C(string h) { h = h.TrimStart('#'); return 0xFF000000u | Convert.ToUInt32(h, 16); }
    public static uint[] R(params string[] h) => h.Select(C).ToArray();
    public static int A(uint c) => (int)(c >> 24);
    public static int Rr(uint c) => (int)((c >> 16) & 255);
    public static int Gg(uint c) => (int)((c >> 8) & 255);
    public static int Bb(uint c) => (int)(c & 255);
    static int Cl(double v) => v < 0 ? 0 : v > 255 ? 255 : (int)Math.Round(v);
    public static uint Make(double a, double r, double g, double b) => ((uint)Cl(a) << 24) | ((uint)Cl(r) << 16) | ((uint)Cl(g) << 8) | (uint)Cl(b);
    public static uint Mix(uint x, uint y, double t) => Make(A(x) + (A(y) - A(x)) * t, Rr(x) + (Rr(y) - Rr(x)) * t, Gg(x) + (Gg(y) - Gg(x)) * t, Bb(x) + (Bb(y) - Bb(x)) * t);
    public static uint WithA(uint c, int a) => (c & 0xFFFFFFu) | ((uint)a << 24);
    public static uint Over(uint d, uint s)
    {
        double sa = A(s) / 255.0, da = A(d) / 255.0, oa = sa + da * (1 - sa);
        if (oa <= 0) return 0;
        return Make(oa * 255, (Rr(s) * sa + Rr(d) * da * (1 - sa)) / oa, (Gg(s) * sa + Gg(d) * da * (1 - sa)) / oa, (Bb(s) * sa + Bb(d) * da * (1 - sa)) / oa);
    }
    static readonly int[] bay = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
    public static double Bayer(int x, int y) => (bay[(y & 3) * 4 + (x & 3)] + 0.5) / 16.0;
    public static double Hash(int x, int y, int s)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + s * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216.0;
        }
    }
    public static double Noise(double x, double y, int s)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        double fx = x - xi, fy = y - yi; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        double a = Hash(xi, yi, s), b = Hash(xi + 1, yi, s), c = Hash(xi, yi + 1, s), d = Hash(xi + 1, yi + 1, s);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }
    public static double Fbm(double x, double y, int s, int oct = 4)
    {
        double v = 0, amp = 0.5, tot = 0;
        for (int i = 0; i < oct; i++) { v += Noise(x, y, s + i * 17) * amp; tot += amp; x *= 2; y *= 2; amp *= 0.5; }
        return v / tot;
    }

    // ---- brushes ----
    public static Brush S(uint c) => (x, y) => c;
    public static Brush S(string h) { uint c = C(h); return (x, y) => c; }
    // sphere-ish shading, light from upper-left-front. ramp dark -> light
    public static Brush Sph(double cx, double cy, double rx, double ry, uint[] ramp, double bias = 0, double lx = -0.55, double ly = -0.65)
    {
        return (x, y) =>
        {
            double nx = (x + 0.5 - cx) / rx, ny = (y + 0.5 - cy) / ry, d = nx * nx + ny * ny;
            if (d > 1) d = 1;
            double nz = Math.Sqrt(1 - d);
            double l = nx * lx + ny * ly + nz * 0.6;
            double t = (l + 0.3) / 1.25 + bias;
            int i = (int)(t * ramp.Length);
            return ramp[Math.Clamp(i, 0, ramp.Length - 1)];
        };
    }
    public static Brush VGrad(int y0, int y1, uint[] ramp)
    {
        return (x, y) =>
        {
            double t = (y - y0) / (double)Math.Max(1, y1 - y0) * (ramp.Length - 1) + Bayer(x, y) - 0.5;
            return ramp[Math.Clamp((int)Math.Round(t), 0, ramp.Length - 1)];
        };
    }
    // chainmail: sphere shading shifted by checker pattern
    public static Brush Chain(double cx, double cy, double rx, double ry, uint[] ramp)
    {
        var sph = Sph(cx, cy, rx, ry, ramp);
        return (x, y) =>
        {
            uint c = sph(x, y); int i = Array.IndexOf(ramp, c);
            int o = ((x + (y % 2 == 0 ? 0 : 1)) % 2 == 0) ? 1 : -1;
            if (y % 2 == 1 && x % 2 == 0) o = 0;
            return ramp[Math.Clamp(i + o, 0, ramp.Length - 1)];
        };
    }
}

public class Cv
{
    public int W, H; public uint[] P; public bool[] E;
    public Cv(int w, int h) { W = w; H = h; P = new uint[w * h]; E = new bool[w * h]; }
    public bool In(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
    public uint G(int x, int y) => In(x, y) ? P[y * W + x] : 0;
    public void S(int x, int y, uint c)
    {
        if (!In(x, y)) return; int a = K.A(c); if (a == 0) return;
        int i = y * W + x; P[i] = a == 255 ? c : K.Over(P[i], c);
        if (a == 255) E[i] = false;
    }
    public void SE(int x, int y, uint c) { S(x, y, c); if (In(x, y)) E[y * W + x] = true; }
    public void Clear(int x, int y) { if (In(x, y)) P[y * W + x] = 0; }
    public void Fill(Func<double, double, bool> ins, Brush b, double x0, double y0, double x1, double y1, bool emis = false)
    {
        int ix0 = Math.Max(0, (int)Math.Floor(x0) - 1), iy0 = Math.Max(0, (int)Math.Floor(y0) - 1);
        int ix1 = Math.Min(W - 1, (int)Math.Ceiling(x1) + 1), iy1 = Math.Min(H - 1, (int)Math.Ceiling(y1) + 1);
        for (int y = iy0; y <= iy1; y++)
            for (int x = ix0; x <= ix1; x++)
                if (ins(x + 0.5, y + 0.5)) { if (emis) SE(x, y, b(x, y)); else S(x, y, b(x, y)); }
    }
    public void Rect(int x, int y, int w, int h, Brush b, bool emis = false)
    { for (int j = y; j < y + h; j++) for (int i = x; i < x + w; i++) { if (emis) SE(i, j, b(i, j)); else S(i, j, b(i, j)); } }
    public void Rect(int x, int y, int w, int h, uint c) => Rect(x, y, w, h, K.S(c));
    public void Ell(double cx, double cy, double rx, double ry, Brush b, bool emis = false, Func<double, double, bool> clip = null)
    {
        Fill((x, y) => { double dx = (x - cx) / rx, dy = (y - cy) / ry; return dx * dx + dy * dy <= 1 && (clip == null || clip(x, y)); },
            b, cx - rx, cy - ry, cx + rx, cy + ry, emis);
    }
    public void Poly(Brush b, params double[] p) => PolyX(b, false, p);
    public void PolyX(Brush b, bool emis, params double[] p)
    {
        int n = p.Length / 2; double mnx = 1e9, mny = 1e9, mxx = -1e9, mxy = -1e9;
        for (int i = 0; i < n; i++) { mnx = Math.Min(mnx, p[2 * i]); mxx = Math.Max(mxx, p[2 * i]); mny = Math.Min(mny, p[2 * i + 1]); mxy = Math.Max(mxy, p[2 * i + 1]); }
        Fill((x, y) =>
        {
            bool ins = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double xi = p[2 * i], yi = p[2 * i + 1], xj = p[2 * j], yj = p[2 * j + 1];
                if (((yi > y) != (yj > y)) && (x < (xj - xi) * (y - yi) / (yj - yi) + xi)) ins = !ins;
            }
            return ins;
        }, b, mnx, mny, mxx, mxy, emis);
    }
    public void Seg(double x0, double y0, double x1, double y1, double r0, double r1, Brush b, bool emis = false)
    {
        double dx = x1 - x0, dy = y1 - y0, L2 = dx * dx + dy * dy, rm = Math.Max(r0, r1);
        Fill((x, y) =>
        {
            double t = L2 == 0 ? 0 : ((x - x0) * dx + (y - y0) * dy) / L2; t = Math.Clamp(t, 0, 1);
            double px = x0 + dx * t - x, py = y0 + dy * t - y, r = r0 + (r1 - r0) * t;
            return px * px + py * py <= r * r;
        }, b, Math.Min(x0, x1) - rm, Math.Min(y0, y1) - rm, Math.Max(x0, x1) + rm, Math.Max(y0, y1) + rm, emis);
    }
    // polyline with radius interpolated along the total length
    public void Path(Brush b, double r0, double r1, params double[] p)
    {
        int n = p.Length / 2; double tot = 0; var len = new double[n];
        for (int i = 1; i < n; i++) { tot += Math.Sqrt(Math.Pow(p[2 * i] - p[2 * i - 2], 2) + Math.Pow(p[2 * i + 1] - p[2 * i - 1], 2)); len[i] = tot; }
        for (int i = 1; i < n; i++)
        {
            double ra = r0 + (r1 - r0) * len[i - 1] / tot, rb = r0 + (r1 - r0) * len[i] / tot;
            Seg(p[2 * i - 2], p[2 * i - 1], p[2 * i], p[2 * i + 1], ra, rb, b);
        }
    }
    public void Line(int x0, int y0, int x1, int y1, uint c, bool emis = false)
    {
        int dx = Math.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1, dy = -Math.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1, err = dx + dy;
        while (true)
        {
            if (emis) SE(x0, y0, c); else S(x0, y0, c);
            if (x0 == x1 && y0 == y1) break;
            int e2 = 2 * err; if (e2 >= dy) { err += dy; x0 += sx; } if (e2 <= dx) { err += dx; y0 += sy; }
        }
    }
    // blade along a->b, profile(t) scales half width, shade(s in -1..1 across, t along)
    public void Blade(double x0, double y0, double x1, double y1, double hw, Func<double, double> prof, Func<double, double, uint> sh, bool emis = false)
    {
        double dx = x1 - x0, dy = y1 - y0, L = Math.Sqrt(dx * dx + dy * dy), ux = dx / L, uy = dy / L, nx = -uy, ny = ux;
        int bx0 = (int)(Math.Min(x0, x1) - hw - 2), bx1 = (int)(Math.Max(x0, x1) + hw + 2), by0 = (int)(Math.Min(y0, y1) - hw - 2), by1 = (int)(Math.Max(y0, y1) + hw + 2);
        for (int y = by0; y <= by1; y++)
            for (int x = bx0; x <= bx1; x++)
            {
                double px = x + 0.5 - x0, py = y + 0.5 - y0, t = (px * ux + py * uy) / L, s = px * nx + py * ny;
                if (t < 0 || t > 1) continue;
                double w = hw * prof(t); if (w <= 0.2) continue;
                if (Math.Abs(s) <= w) { if (emis) SE(x, y, sh(s / w, t)); else S(x, y, sh(s / w, t)); }
            }
    }
    public void Outline(uint ink, double k = 0.72)
    {
        var src = (uint[])P.Clone();
        int[] ox = { 0, -1, 1, 0 }, oy = { -1, 0, 0, 1 };
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (K.A(src[y * W + x]) >= 128) continue;
                uint best = 0; bool f = false;
                for (int d = 0; d < 4 && !f; d++)
                {
                    int nx = x + ox[d], ny = y + oy[d];
                    if (!In(nx, ny)) continue; uint n = src[ny * W + nx];
                    if (K.A(n) >= 128) { best = n; f = true; }
                }
                if (f) P[y * W + x] = K.WithA(K.Mix(best, ink, k), 255);
            }
    }
    public void Mirror() { for (int y = 0; y < H; y++) for (int x = 0; x < W / 2; x++) { P[y * W + W - 1 - x] = P[y * W + x]; E[y * W + W - 1 - x] = E[y * W + x]; } }
    public void FlipH() { for (int y = 0; y < H; y++) Array.Reverse(P, y * W, W); }
    public void Glow(double cx, double cy, double r, uint c, double maxA)
    {
        for (int y = (int)(cy - r); y <= cy + r; y++)
            for (int x = (int)(cx - r); x <= cx + r; x++)
            {
                if (!In(x, y)) continue;
                double d = Math.Sqrt(Math.Pow(x + 0.5 - cx, 2) + Math.Pow(y + 0.5 - cy, 2)) / r; if (d >= 1) continue;
                double a = maxA * Math.Pow(1 - d, 1.6);
                a = Math.Floor(a * 4 + K.Bayer(x, y) * 0.999) / 4.0; if (a <= 0) continue;
                S(x, y, K.WithA(c, (int)(Math.Min(1, a) * 255)));
            }
    }
    public void Blit(Cv s, int ox, int oy) { for (int y = 0; y < s.H; y++) for (int x = 0; x < s.W; x++) S(ox + x, oy + y, s.P[y * s.W + x]); }
    public Cv Scale(int k)
    {
        var o = new Cv(W * k, H * k);
        for (int y = 0; y < o.H; y++) for (int x = 0; x < o.W; x++) o.P[y * o.W + x] = P[(y / k) * W + x / k];
        return o;
    }
    public void Save(string path)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)));
        Png.Write(path, W, H, P);
    }
}

public static class Png
{
    static uint[] tbl;
    static uint Crc(byte[] d, int off, int len, uint c = 0xFFFFFFFF)
    {
        if (tbl == null) { tbl = new uint[256]; for (uint n = 0; n < 256; n++) { uint v = n; for (int k = 0; k < 8; k++) v = (v & 1) != 0 ? 0xEDB88320 ^ (v >> 1) : v >> 1; tbl[n] = v; } }
        for (int i = off; i < off + len; i++) c = tbl[(c ^ d[i]) & 255] ^ (c >> 8);
        return c;
    }
    static void BE(Stream s, uint v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
    static void Chunk(Stream s, string type, byte[] data)
    {
        BE(s, (uint)data.Length);
        var td = new byte[4 + data.Length];
        for (int i = 0; i < 4; i++) td[i] = (byte)type[i];
        Array.Copy(data, 0, td, 4, data.Length);
        s.Write(td, 0, td.Length);
        BE(s, Crc(td, 0, td.Length) ^ 0xFFFFFFFF);
    }
    public static void Write(string path, int w, int h, uint[] px)
    {
        using var fs = File.Create(path);
        fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var ih = new MemoryStream(); BE(ih, (uint)w); BE(ih, (uint)h); ih.Write(new byte[] { 8, 6, 0, 0, 0 });
        Chunk(fs, "IHDR", ih.ToArray());
        var raw = new byte[h * (w * 4 + 1)]; int p = 0;
        for (int y = 0; y < h; y++)
        {
            raw[p++] = 0;
            for (int x = 0; x < w; x++) { uint c = px[y * w + x]; raw[p++] = (byte)(c >> 16); raw[p++] = (byte)(c >> 8); raw[p++] = (byte)c; raw[p++] = (byte)(c >> 24); }
        }
        var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.SmallestSize, true)) z.Write(raw, 0, raw.Length);
        Chunk(fs, "IDAT", ms.ToArray());
        Chunk(fs, "IEND", new byte[0]);
    }
}

public static partial class Gen
{
    static readonly uint INK = K.C("#120a14");
    static uint[] R(params string[] h) => K.R(h);
    static Brush Sph(double cx, double cy, double rx, double ry, uint[] r, double bias = 0) => K.Sph(cx, cy, rx, ry, r, bias);
    static Brush Sol(string h) => K.S(h);
    static Brush Sol(uint c) => K.S(c);

    // ---------- shared palettes ----------
    static readonly uint[] Skin = R("#7a3f30", "#b86c4c", "#e09a70", "#f6c9a0");
    static readonly uint[] Hair = R("#2a1610", "#4a2a1a", "#6e4228", "#8e5a36");
    static readonly uint[] Tunic = R("#1e2a48", "#2e4474", "#4266a0", "#6088c4");
    static readonly uint[] Pants = R("#2a2018", "#463626", "#62503a", "#7e6a50");
    static readonly uint[] Boot = R("#20140e", "#3a2418", "#5a3a24", "#7a5234");
    static readonly uint[] Leather = R("#3a1e0e", "#5e3418", "#8a5428", "#b47c42");
    static readonly uint[] Steel = R("#353c4a", "#5a6578", "#8a97aa", "#c2ccd8", "#eef2f6");
    static readonly uint[] Gold = R("#6a4210", "#a8701c", "#dca638", "#f8dc78");
    static readonly uint[] Red = R("#4a0c14", "#7a1420", "#a82430", "#d04848");
    static readonly uint[] Bronze = R("#4a2a10", "#80501e", "#b88238", "#e8b868");
    static readonly uint[] Rune = R("#141838", "#243070", "#3c5cb0", "#6c9ce4", "#b8e4ff");

    static Func<double, double> Straight(double tip = 0.8) => t => t < tip ? 1 : (1 - t) / (1 - tip);
    static Func<double, double> Leaf => t => t < 0.7 ? 0.8 + 0.35 * Math.Sin(Math.PI * t / 1.4) : (1 - t) / 0.3 * 1.1;
    static Func<double, double, uint> BladeShade(uint[] r, bool fuller = false) => (s, t) =>
    {
        if (fuller && Math.Abs(s) < 0.3 && t < 0.75) return r[1];
        if (s < -0.45) return r[r.Length - 1];
        if (s < 0.05) return r[r.Length - 2];
        if (s < 0.6) return r[Math.Max(0, r.Length - 3)];
        return r[0];
    };

    // =========================================================
    //  PLAYER WARRIOR  (64x64, faces right)  tiers 0..3
    // =========================================================
    public static Cv Warrior(int helm, int top, int bot, int sword)
    {
        var c = new Cv(64, 64);
        var skinD = Skin; var chainR = Steel;
        // ---- cape (plate set) ----
        if (top == 3)
            c.Poly(Sph(22, 42, 10, 16, Red, -0.1), 25, 30, 31, 30, 28, 46, 21, 57, 15, 55, 19, 42);
        // ---- back arm ----
        Brush backSleeve = top == 0 || top == 1 ? Sph(23, 35, 4, 6, Tunic, -0.25) : top == 2 ? K.Chain(23, 35, 4, 6, Steel) : Sph(23, 35, 4, 6, Steel, -0.2);
        c.Seg(24, 32, 22, 38, 2.3, 2.1, backSleeve);
        c.Seg(22, 38, 23, 43, 2.0, 1.9, top == 3 ? Sph(23, 41, 3, 4, Steel, -0.2) : Sph(23, 41, 3, 4, Skin, -0.25));
        if (sword == W_DAGGERS)
        {
            c.Blade(22, 46.5, 16.5, 54.5, 1.5, Straight(0.65), BladeShade(Steel));
            c.Seg(20, 45, 24.5, 48, 0.9, 0.9, Sph(22, 46, 3, 2, Steel, -0.2));
            c.Seg(23.5, 43.5, 25, 41.5, 1.0, 1.0, Sol(Leather[0]));
        }
        c.Ell(23, 44, 2.2, 2.1, top == 3 ? Sph(23, 44, 2.2, 2.1, Steel, -0.2) : Sph(23, 44, 2.2, 2.1, Skin, -0.2));
        // ---- legs ----
        DrawLeg(c, bot, 27, 46, 25.5, 52, 25.5, 56, true);
        DrawLeg(c, bot, 33, 46, 35, 52, 35, 56, false);
        DrawBoot(c, bot, 21, 55, true);
        DrawBoot(c, bot, 32, 55, false);
        // ---- torso ----
        if (top == 0 || top == 1) c.Poly(Sph(30, 36, 10, 10, Tunic), 23, 30, 37, 30, 38, 44, 22, 44);
        if (top == 1)
        {
            c.Poly(Sph(29, 36, 9, 10, Leather), 23, 30, 33, 30, 33, 44, 22, 44);
            c.Poly(Sph(34, 36, 6, 10, Leather), 35.5, 30, 37, 30, 38, 44, 35.5, 44);
            for (int y = 32; y < 42; y += 3) { c.S(33, y, Leather[3]); c.S(34, y + 1, Leather[3]); c.S(35, y, Leather[3]); }
            for (int y = 31; y < 44; y += 2) c.S(23, y, Leather[3]);
        }
        if (top == 2) c.Poly(K.Chain(30, 36, 10, 10, Steel), 23, 30, 37, 30, 38, 44, 22, 44);
        if (top == 3)
        {
            c.Poly(Sph(30, 35, 10, 11, Steel), 23, 30, 37, 30, 38, 44, 22, 44);
            c.Line(31, 31, 31, 41, Steel[4]);
            c.Rect(23, 30, 15, 1, Gold[2]); c.Rect(22, 41, 17, 1, Gold[1]);
            c.Ell(31, 35, 1.6, 1.6, Sol(Gold[3]));
        }
        // skirt / hem
        Brush hem = top == 2 ? K.Chain(30, 45, 10, 4, Steel) : top == 3 ? Sph(30, 44, 10, 5, Steel, -0.1) : Sph(30, 45, 10, 5, Tunic, -0.1);
        c.Poly(hem, 22, 43, 38, 43, 39.5, 48, 20.5, 48);
        if (top == 3) { c.Line(21, 47, 39, 47, Gold[2]); c.Line(30, 44, 30, 47, Steel[0]); c.Line(25, 44, 24, 47, Steel[0]); c.Line(35, 44, 36, 47, Steel[0]); }
        if (top == 2) c.Line(21, 47, 39, 47, Steel[1]);
        // belt
        c.Rect(22, 42, 17, 2, Leather[1]); c.Rect(22, 42, 17, 1, Leather[2]); c.Rect(29, 42, 3, 2, Gold[2]); c.S(30, 42, Gold[3]);
        // ---- neck + head ----
        c.Rect(28, 27, 4, 4, Sol(Skin[1]));
        c.Ell(30, 21, 8.5, 8, Sph(31, 20, 8.5, 8, Skin));
        if (helm != 3)
        {
            c.Ell(29.5, 17.5, 9.6, 6.2, Sph(31, 16, 10, 7, Hair), false, (x, y) => y < 19.5);
            c.Poly(Sph(24, 20, 5, 7, Hair, -0.15), 20.5, 15, 27, 15, 27.5, 26, 22, 27.5);
            c.Rect(36, 18, 2, 1, Hair[2]); c.S(38, 18, Hair[1]); c.S(37, 19, Hair[1]);
            c.Ell(27, 22, 1.4, 2.1, Sol(Skin[1]));
            c.S(27, 22, Skin[0]);
            // face
            c.S(34, 21, INK); c.S(34, 22, INK); c.S(35, 21, K.C("#f4f0f0")); c.S(35, 22, K.C("#3a5a9a"));
            c.Rect(33, 19, 3, 1, Hair[1]);
            c.S(39, 23, Skin[2]); c.S(39, 24, Skin[1]);
            c.Rect(36, 26, 2, 1, Skin[0]);
        }
        // ---- helmet ----
        if (helm == 1)
        {
            c.Ell(30, 18.3, 9.8, 7.2, Sph(31, 15, 10, 8, Leather), false, (x, y) => y < 19.5);
            c.Rect(21, 17, 19, 2, Leather[1]);
            for (int x = 22; x < 39; x += 2) c.S(x, 17, Leather[3]);
            c.Poly(Sph(25, 22, 4, 5, Leather, -0.1), 23, 18, 28, 18, 28, 25, 25, 26.5);
            c.Line(30, 11, 30, 16, Leather[1]);
        }
        if (helm == 2)
        {
            c.Ell(30, 20, 10, 9.4, Sph(31, 17, 10, 10, Steel), false, (x, y) => y < 26 && !(x > 32 && y > 19));
            c.Rect(21, 17, 19, 2, Steel[1]); c.Rect(21, 17, 19, 1, Steel[3]);
            for (int x = 23; x < 40; x += 3) c.S(x, 18, Steel[4]);
            c.Rect(36, 18, 2, 6, Sph(37, 20, 2, 5, Steel)); c.S(36, 18, Steel[4]);
            c.Poly(K.Chain(24, 25, 5, 4, Steel), 21, 22, 28, 22, 28, 29, 22, 29);
            c.Line(30, 11, 30, 16, Steel[4]);
        }
        if (helm == 3)
        {
            c.Ell(30, 16, 10, 6.5, Sph(31, 19, 11, 11, Steel));
            c.Rect(20, 16, 20, 12, Sph(31, 19, 11, 11, Steel));
            c.Rect(31, 20, 9, 1, INK); c.Rect(32, 21, 7, 1, Steel[0]);
            c.Rect(35, 12, 2, 16, Sph(36, 19, 2, 9, Gold));
            c.Rect(20, 27, 20, 1, Gold[1]); c.Rect(20, 16, 1, 11, Steel[2]);
            c.S(38, 24, INK); c.S(38, 26, INK); c.S(37, 25, INK);
            c.Path(Sph(20, 10, 8, 5, Red), 3.4, 1.4, 28, 10, 22, 7.5, 16, 10, 13, 16);
            c.Ell(28.5, 10.5, 2, 1.6, Sol(Gold[2]));
        }
        // ---- front arm ----
        Brush sleeve = top == 2 ? K.Chain(37, 34, 4, 5, Steel) : top == 3 ? Sph(37, 34, 4, 5, Steel) : Sph(37, 34, 4, 5, Tunic);
        c.Seg(35, 32, 39, 37, 2.4, 2.2, sleeve);
        c.Seg(39, 37, 42, 40, 2.1, 2.0, top == 3 ? Sph(41, 38, 3, 3, Steel) : Sph(41, 38, 3, 3, Skin));
        if (top == 1) c.Rect(39, 38, 2, 2, Leather[2]);
        if (top == 3)
        {
            c.Ell(35.5, 31.5, 4.6, 3.6, Sph(35, 30, 5, 4, Steel));
            c.Line(32, 33, 39, 33, Gold[2]);
        }
        // ---- sword ----
        if (sword > 0) DrawHeldSword(c, sword, 43.5, 36.5);
        Brush handB = top == 3 ? Sph(43, 39, 2.4, 2.4, Steel) : top == 1 ? Sph(43, 39, 2.4, 2.4, Leather) : Sph(43, 39, 2.4, 2.4, Skin);
        c.Ell(43.5, 40, 2.4, 2.3, handB);
        c.Outline(INK);
        if (sword == W_RUNE)
        {
            c.Glow(43.5, 24, 9, K.C("#60c0ff"), 0.35);
            for (int y = 16; y < 34; y += 4) c.SE(43, y, K.C("#b8f0ff"));
        }
        return c;
    }

    static void DrawLeg(Cv c, int tier, double x0, double y0, double x1, double y1, double x2, double y2, bool back)
    {
        double bias = back ? -0.2 : 0;
        uint[] r = tier == 0 ? Pants : tier == 1 ? Leather : Steel;
        c.Path(Sph((x0 + x2) / 2, (y0 + y2) / 2, 4, 6, tier >= 2 ? Pants : r, bias), 2.7, 2.5, x0, y0, x1, y1, x2, y2);
        if (tier == 1) { c.Ell(x1, y1, 1.6, 1.4, Sol(Leather[back ? 2 : 3])); c.Line((int)x0 + 1, (int)y0, (int)x2 + 1, (int)y2, Leather[1]); }
        if (tier >= 2)
        {
            c.Seg(x1, y1 + 1, x2, y2, 2.7, 2.6, Sph(x1, y1 + 2, 4, 5, Steel, bias));
            c.Ell(x1, y1, 2.8, 2.2, Sph(x1 - 1, y1 - 1, 3, 3, tier == 3 ? Gold : Steel, bias));
            c.Seg(x0, y0 + 1, x1, y1 - 2, 2.6, 2.6, Sph(x0, y0 + 2, 4, 4, Steel, bias - 0.1));
            if (tier == 3) c.Line((int)x2 - 2, (int)y2, (int)x2 + 2, (int)y2, Gold[back ? 1 : 2]);
        }
    }
    static void DrawBoot(Cv c, int tier, int x, int y, bool back)
    {
        double bias = back ? -0.2 : 0;
        uint[] r = tier >= 2 ? Steel : Boot;
        c.Rect(x, y, 7, 6, Sph(x + 3, y + 2, 5, 5, r, bias));
        c.Rect(x + 7, y + 3, 2, 3, Sph(x + 3, y + 2, 5, 5, r, bias - 0.15));
        c.Rect(x, y + 5, 9, 1, r[0]);
        if (tier == 3) c.Rect(x, y, 7, 1, Gold[back ? 1 : 2]);
        if (tier == 1) c.Rect(x, y, 7, 1, Leather[3]);
    }
    // weapon ids: 1 longsword, 2 rune blade, 3 mace, 4 bow, 5 dual daggers
    public const int W_LONG = 1, W_RUNE = 2, W_MACE = 3, W_BOW = 4, W_DAGGERS = 5;
    static readonly uint[] Wood = R("#3a2410", "#5c3a1c", "#80562a", "#a8763c");
    static void DrawHeldSword(Cv c, int tier, double cx, double gy)
    {
        if (tier == W_MACE)
        {
            c.Seg(cx, gy + 7, cx, gy - 11, 1.1, 1.1, Sph(cx, gy - 2, 2, 10, Wood));
            c.Rect((int)cx - 1, (int)gy + 1, 2, 6, Sol(Leather[1]));
            c.Rect((int)cx - 2, (int)gy - 12, 4, 2, Sph(cx, gy - 11, 2, 2, Gold));
            double hy = gy - 16;
            for (int k = 0; k < 6; k++) { double a = k * Math.PI / 3 + Math.PI / 6; c.Seg(cx, hy, cx + Math.Cos(a) * 6, hy + Math.Sin(a) * 6, 1.6, 0.4, Sph(cx - 1, hy - 1, 6, 6, Steel)); }
            c.Ell(cx, hy, 3.6, 3.8, Sph(cx - 1, hy - 1, 4, 4, Steel));
            c.Seg(cx, hy - 3, cx, hy - 7, 1.2, 0.3, Sol(Steel[3]));
            c.Ell(cx, gy + 7.5, 1.4, 1.4, Sph(cx, gy + 7, 2, 2, Steel));
        }
        else if (tier == W_BOW)
        {
            int n = 12; var top = new List<double>(); var bot = new List<double>();
            for (int i = 0; i <= n; i++)
            {
                double t = 0.5 - 0.5 * i / n, x = cx - 5 + 5 * Math.Sin(Math.PI * t), y = gy - 14 + 34 * t;
                top.Add(x); top.Add(y);
                double t2 = 0.5 + 0.5 * i / n; bot.Add(cx - 5 + 5 * Math.Sin(Math.PI * t2)); bot.Add(gy - 14 + 34 * t2);
            }
            c.Line((int)(cx - 5), (int)(gy - 14), (int)(cx - 5), (int)(gy + 20), K.C("#e8e0c8"));
            c.Path(Sph(cx - 2, gy - 6, 6, 18, Wood), 1.5, 0.7, top.ToArray());
            c.Path(Sph(cx - 2, gy + 6, 6, 18, Wood, -0.1), 1.5, 0.7, bot.ToArray());
            c.S((int)(cx - 5), (int)(gy - 14), Gold[2]); c.S((int)(cx - 5), (int)(gy + 19), Gold[1]);
        }
        else if (tier == W_DAGGERS)
        {
            c.Blade(cx, gy, cx, gy - 11, 1.6, Straight(0.65), BladeShade(Steel));
            c.Rect((int)cx - 3, (int)gy, 6, 2, Sph(cx, gy, 3, 2, Steel));
            c.Rect((int)cx - 1, (int)gy + 2, 2, 5, Sol(Leather[0]));
            c.Ell(cx, gy + 7, 1.2, 1.2, Sol(Steel[2]));
        }
        else if (tier == W_LONG)
        {
            c.Blade(cx, gy, cx, gy - 23, 1.7, Straight(0.85), BladeShade(Steel, true));
            c.Rect((int)cx - 5, (int)gy, 10, 2, Sph(cx, gy, 5, 2, Steel));
            c.Rect((int)cx - 1, (int)gy + 2, 2, 5, Sol(Leather[0]));
            c.Ell(cx, gy + 7.5, 1.6, 1.6, Sph(cx, gy + 7, 2, 2, Steel));
        }
        else
        {
            c.Blade(cx, gy, cx, gy - 25, 2.1, Straight(0.82), BladeShade(Rune));
            c.Poly(Sph(cx, gy, 6, 3, Gold), cx - 6, gy - 2, cx - 2, gy, cx + 2, gy, cx + 6, gy - 2, cx + 5, gy + 1.5, cx - 5, gy + 1.5);
            c.Ell(cx, gy + 0.3, 1.3, 1.3, Sol("#e02040"));
            c.Rect((int)cx - 1, (int)gy + 2, 2, 5, Sol("#3a1a4a"));
            c.Ell(cx, gy + 7.5, 1.6, 1.6, Sph(cx, gy + 7, 2, 2, Gold));
        }
    }

    // =========================================================
    //  ITEM ICONS (32x32)
    // =========================================================
    public static Cv Helmet(int t)
    {
        var c = new Cv(32, 32);
        if (t == 1)
        {
            c.Poly(Sph(12, 22, 3, 5, Leather, -0.1), 6, 18, 11, 18, 11, 26, 8, 27.5);
            c.Poly(Sph(22, 22, 3, 5, Leather, -0.15), 21, 18, 26, 18, 24, 27.5, 21, 26);
            c.Ell(16, 16, 11, 10, Sph(14, 12, 11, 11, Leather), false, (x, y) => y < 19);
            c.Rect(5, 16, 22, 4, Sph(14, 17, 12, 6, Leather, -0.15));
            for (int x = 6; x < 26; x += 2) { c.S(x, 17, Leather[3]); }
            c.Line(16, 6, 16, 15, Leather[1]);
            for (int y = 7; y < 15; y += 2) { c.S(15, y, Leather[3]); c.S(17, y + 1, Leather[3]); }
            c.Ell(8.5, 24, 1, 1, Sol(Gold[2])); c.Ell(23.5, 24, 1, 1, Sol(Gold[1]));
        }
        else if (t == 2)
        {
            c.Rect(8, 21, 16, 5, Sol("#1a1c22"));
            c.Ell(16, 17, 11.2, 12, Sph(13, 11, 12, 12, Steel), false, (x, y) => y < 21);
            c.Poly(Sph(8, 22, 3, 4, Steel), 4.8, 20, 9.5, 20, 9.5, 27, 6, 26);
            c.Poly(Sph(24, 22, 3, 4, Steel, -0.1), 22.5, 20, 27.2, 20, 26, 26, 22.5, 27);
            c.Rect(5, 18, 22, 3, Sph(13, 19, 12, 5, Steel, -0.1)); c.Rect(5, 18, 22, 1, Steel[3]);
            for (int x = 6; x < 27; x += 3) c.S(x, 19, Steel[4]);
            c.Line(16, 5, 16, 18, Steel[4]); c.Line(17, 6, 17, 18, Steel[1]);
            c.Rect(15, 20, 3, 8, Sph(15, 22, 3, 6, Steel)); c.S(15, 20, Steel[4]);
        }
        else
        {
            c.Path(Sph(20, 3, 8, 4, Red), 2.8, 1.2, 16, 6, 14, 2.5, 20, 1.5, 27, 5);
            c.Ell(16, 11, 9, 6.5, Sph(13, 14, 11, 13, Steel));
            c.Rect(7, 11, 18, 17, Sph(13, 14, 11, 13, Steel));
            c.Rect(8, 14, 16, 2, Sol(INK)); c.Rect(8, 16, 16, 1, Sol(Steel[0]));
            c.Rect(15, 6, 2, 22, Sph(15, 16, 2, 11, Gold));
            c.Rect(7, 26, 18, 2, Sph(14, 26, 9, 3, Gold));
            foreach (var (x, y) in new[] { (10, 19), (12, 20), (10, 21), (20, 19), (22, 20), (20, 21) }) c.S(x, y, INK);
            c.Ell(16, 6, 1.6, 1.4, Sol(Gold[3]));
        }
        c.Outline(INK);
        return c;
    }
    public static Cv TopArmor(int t)
    {
        var c = new Cv(32, 32);
        if (t == 1)
        {
            c.Poly(Sph(13, 14, 12, 14, Leather), 8, 5, 13, 5, 16, 11, 19, 5, 24, 5, 26, 13, 25, 27, 7, 27, 6, 13);
            c.Line(16, 11, 16, 26, Leather[0]);
            for (int y = 13; y < 25; y += 3) { c.S(15, y, K.C("#e8d8b0")); c.S(17, y, K.C("#e8d8b0")); c.S(16, y + 1, K.C("#c8b890")); }
            for (int y = 8; y < 26; y += 2) { c.S(8, y, Leather[3]); c.S(23, y, Leather[2]); }
            c.Rect(7, 24, 18, 2, Leather[1]);
            c.Rect(10, 17, 4, 3, Leather[1]); c.Rect(10, 17, 4, 1, Leather[2]);
        }
        else if (t == 2)
        {
            c.Poly(K.Chain(14, 13, 13, 15, Steel), 9, 4, 13, 4, 16, 7, 19, 4, 23, 4, 29, 9, 27, 15, 24, 13, 24, 28, 8, 28, 8, 13, 5, 15, 3, 9);
            c.Poly(Sol(Leather[2]), 9, 4, 13, 4, 16, 7, 19, 4, 23, 4, 21, 5.5, 16, 9, 11, 5.5);
            for (int x = 8; x < 24; x += 2) c.S(x, 28, Steel[1]);
            c.Rect(8, 18, 16, 2, Leather[1]); c.Rect(15, 18, 2, 2, Gold[2]);
        }
        else
        {
            c.Poly(Sph(14, 14, 11, 13, Steel), 9, 9, 13, 7, 16, 9, 19, 7, 23, 9, 24, 20, 21, 27, 11, 27, 8, 20);
            c.Line(16, 10, 16, 26, Steel[4]); c.Line(17, 10, 17, 26, Steel[1]);
            c.Line(13, 7, 16, 9, Gold[3]); c.Line(16, 9, 19, 7, Gold[2]);
            c.Line(11, 27, 21, 27, Gold[1]); c.Line(9, 21, 11, 26, Gold[2]); c.Line(23, 21, 21, 26, Gold[1]);
            c.Poly(Sph(15, 14, 3, 3, Gold), 16, 12, 19, 15, 16, 18, 13, 15);
            c.S(16, 15, K.C("#e02040")); c.S(15, 14, K.C("#ff7080"));
            c.Ell(7.5, 10, 5, 4.3, Sph(6, 8, 6, 5, Steel));
            c.Ell(24.5, 10, 5, 4.3, Sph(23, 8, 6, 5, Steel, -0.1));
            c.Line(3, 12, 11, 12, Gold[2]); c.Line(21, 12, 29, 12, Gold[1]);
            c.Rect(5, 13, 5, 2, Steel[1]); c.Rect(22, 13, 5, 2, Steel[0]);
        }
        c.Outline(INK);
        return c;
    }
    public static Cv BottomArmor(int t)
    {
        var c = new Cv(32, 32);
        if (t == 1)
        {
            c.Poly(Sph(13, 14, 12, 16, Leather), 8, 4, 24, 4, 25.5, 28, 18, 28, 16, 13, 14, 28, 6.5, 28);
            c.Rect(8, 4, 16, 3, Sol(Leather[0])); c.Rect(8, 4, 16, 1, Sol(Leather[1]));
            c.Rect(15, 4, 3, 3, Sol(Gold[2])); c.S(16, 5, Gold[0]);
            c.Ell(11, 18, 2.5, 2.2, Sol(Leather[1])); c.Ell(21, 18, 2.5, 2.2, Sol(Leather[0]));
            c.Line(11, 8, 10, 27, Leather[1]); c.Line(21, 8, 22, 27, Leather[1]);
            c.Rect(7, 26, 7, 2, Leather[1]); c.Rect(18, 26, 7, 2, Leather[0]);
        }
        else
        {
            if (t == 3)
            {
                c.Poly(Sph(14, 5, 12, 6, Steel), 6, 3, 26, 3, 27.5, 11, 4.5, 11);
                c.Line(6, 3, 26, 3, Gold[3]); c.Line(5, 10, 27, 10, Gold[1]); c.Line(5, 7, 27, 7, Steel[1]);
                c.Rect(15, 3, 2, 8, Steel[0]);
            }
            for (int s = 0; s < 2; s++)
            {
                double x = s == 0 ? 10 : 22; double b = s == 0 ? 0 : -0.15; int y0 = t == 3 ? 10 : 5;
                c.Seg(x, y0, x, 24, 3.6, 3.1, Sph(x - 1, 14, 5, 10, Steel, b));
                c.Line((int)x - 1, y0 + 1, (int)x - 1, 22, Steel[4]);
                c.Ell(x, 14, 4.2, 3.4, Sph(x - 1, 13, 4, 4, t == 3 ? Gold : Steel, b));
                c.S((int)x, 14, t == 3 ? Gold[3] : Steel[4]);
                c.Poly(Sph(x - 1, 25, 5, 4, Steel, b), x - 4, 23, x + 3.5, 23, x + 6, 28, x - 4.5, 28);
                c.Line((int)x - 4, 28, (int)x + 5, 28, t == 3 ? Gold[1] : Steel[0]);
                if (t == 2) { c.Rect((int)x - 3, 19, 7, 1, Leather[1]); c.Rect((int)x - 3, 8, 7, 1, Leather[1]); }
                if (t == 3) c.Rect((int)x - 3, 20, 7, 1, Gold[2]);
            }
        }
        c.Outline(INK);
        return c;
    }
    public static Cv Weapon(int t)
    {
        var c = new Cv(32, 32);
        double px = 5, py = 27; // pommel; axis toward upper-right
        double ux = 0.7071, uy = -0.7071;
        Func<double, (double, double)> at = d => (px + ux * d, py + uy * d);
        var (gx, gy) = at(6.5); // guard centre
        if (t == 3)
        {
            // mace
            var (a, b2) = at(1.5); var (hx, hy) = at(19.5);
            c.Seg(a, b2, hx, hy, 1.3, 1.3, Sph(14, 18, 8, 8, Wood));
            var (g0, g1) = at(6); c.Seg(a, b2, g0, g1, 1.5, 1.5, (x, y) => (x + y) % 2 == 0 ? Leather[1] : Leather[2]);
            var (cx, cy) = at(15); c.Seg(cx - 1.5, cy - 1.5, cx + 1.5, cy + 1.5, 1.3, 1.3, Sph(cx, cy, 2, 2, Gold));
            for (int k = 0; k < 6; k++) { double ang = k * Math.PI / 3 + 0.3; c.Seg(hx, hy, hx + Math.Cos(ang) * 7.5, hy + Math.Sin(ang) * 7.5, 2.0, 0.4, Sph(hx - 2, hy - 2, 8, 8, Steel)); }
            c.Ell(hx, hy, 4.6, 4.6, Sph(hx - 1.5, hy - 1.5, 5, 5, Steel));
            c.S((int)hx - 2, (int)hy - 2, Steel[4]);
            c.Ell(px + 0.5, py - 0.5, 1.9, 1.9, Sph(px, py - 1, 2, 2, Steel));
        }
        else if (t == 4)
        {
            // bow + nocked arrow
            int n = 14; var top = new List<double>(); var bot = new List<double>();
            for (int i = 0; i <= n; i++)
            {
                double tt = 0.5 - 0.5 * i / n; top.Add(9 + 12 * Math.Sin(Math.PI * tt)); top.Add(3 + 26 * tt);
                double t2 = 0.5 + 0.5 * i / n; bot.Add(9 + 12 * Math.Sin(Math.PI * t2)); bot.Add(3 + 26 * t2);
            }
            c.Line(9, 3, 9, 28, K.C("#e8e0c8"));
            c.Path(Sph(16, 9, 9, 10, Wood), 1.9, 0.8, top.ToArray());
            c.Path(Sph(16, 23, 9, 10, Wood, -0.1), 1.9, 0.8, bot.ToArray());
            c.Rect(19, 13, 3, 6, Sph(20, 15, 2, 4, Leather));
            c.Line(4, 16, 27, 16, Wood[2]); c.Line(5, 17, 26, 17, Wood[1]);
            c.Poly(Sph(28, 16, 3, 3, Steel), 26, 14, 30.5, 16.5, 26, 19);
            c.Poly(Sol(Red[2]), 3, 13, 8, 15, 8, 16, 3, 15); c.Poly(Sol(Red[1]), 3, 19, 8, 17, 8, 18, 3, 20);
            c.S(9, 3, Gold[3]); c.S(9, 28, Gold[2]);
        }
        else if (t == 5)
        {
            // crossed twin daggers
            for (int d = 1; d >= 0; d--)
            {
                double ox = d == 0 ? 5 : 27, sx = d == 0 ? 1 : -1;
                Func<double, (double, double)> q = l => (ox + sx * 0.7071 * l, 27 - 0.7071 * l);
                var (b0, b1) = q(6.5); var (t0, t1) = q(23);
                c.Blade(b0, b1, t0, t1, 2.0, Straight(0.6), BladeShade(Steel));
                var (g0, g1) = q(5.5); c.Seg(g0 - 3, g1 - 3 * sx, g0 + 3, g1 + 3 * sx, 1.1, 1.1, Sph(g0, g1, 4, 4, d == 0 ? Gold : Steel));
                var (h0, h1) = q(1.5); c.Seg(h0, h1, g0, g1, 1.2, 1.2, Sol(d == 0 ? Leather[1] : K.C("#3a1a4a")));
                c.Ell(ox, 27, 1.5, 1.5, Sph(ox, 26, 2, 2, d == 0 ? Gold : Steel));
            }
        }
        else if (t == 1)
        {
            var (bx, by) = at(7); var (tx, ty) = at(32);
            c.Blade(bx, by, tx, ty, 2.2, Straight(0.86), BladeShade(Steel, true));
            c.Seg(gx - 5, gy - 5, gx + 5, gy + 5, 1.3, 1.3, Sph(gx, gy, 6, 6, Steel));
            c.Ell(gx - 5, gy - 5, 1.4, 1.4, Sol(Steel[3])); c.Ell(gx + 5, gy + 5, 1.4, 1.4, Sol(Steel[1]));
            var (a, b2) = at(1.5); c.Seg(a, b2, gx, gy, 1.3, 1.3, (x, y) => (x + y) % 2 == 0 ? Leather[1] : Leather[2]);
            c.Ell(px + 0.5, py - 0.5, 2.1, 2.1, Sph(px, py - 1, 2, 2, Steel));
        }
        else
        {
            var (bx, by) = at(7); var (tx, ty) = at(32);
            c.Blade(bx, by, tx, ty, 2.6, Straight(0.8), BladeShade(Rune));
            for (int d = 10; d < 28; d += 3) { var (rx, ry) = at(d); c.SE((int)rx, (int)ry, K.C("#c8f4ff")); }
            c.Seg(gx - 5, gy - 5, gx + 5, gy + 5, 1.5, 1.5, Sph(gx, gy, 6, 6, Gold));
            c.Seg(gx - 5, gy - 5, gx - 7, gy - 3, 1.2, 0.6, Sol(Gold[3]));
            c.Seg(gx + 5, gy + 5, gx + 3, gy + 7, 1.2, 0.6, Sol(Gold[1]));
            c.Ell(gx, gy, 2, 2, Sph(gx - 1, gy - 1, 2, 2, R("#600818", "#b01030", "#f04060", "#ffb0c0")));
            var (a, b2) = at(1.5); c.Seg(a, b2, gx - 1, gy + 1, 1.3, 1.3, (x, y) => (x + y) % 2 == 0 ? K.C("#2a1238") : K.C("#4a2460"));
            c.Ell(px + 0.5, py - 0.5, 2.2, 2.2, Sph(px, py - 1, 2, 2, Gold));
            c.Outline(INK);
            var (mx, my) = at(20);
            c.Glow(mx, my, 13, K.C("#58b8ff"), 0.3);
            return c;
        }
        c.Outline(INK);
        return c;
    }
}

// =========================================================
//  MONSTERS (64x64 face left, dragon 128x128 front)
// =========================================================
public static partial class Gen
{
    public static Cv Goblin()
    {
        var c = new Cv(64, 64);
        var sk = R("#1e3214", "#3a5a1e", "#5e8a2c", "#8cb848", "#b8dc70");
        var rag = R("#2e2014", "#4a3420", "#6a4c30", "#8a6a44");
        var blade = R("#3e3a38", "#6a625a", "#9a9086", "#c8beae");
        c.Path(Sph(41, 50, 4, 6, sk, -0.25), 1.9, 1.6, 37, 45, 41, 50, 42, 54);
        c.Ell(42, 55, 2, 1.9, Sph(42, 55, 2, 2, sk, -0.2));
        c.Poly(Sph(42, 31, 7, 5, sk, -0.15), 36, 33, 49, 26, 45, 33, 37, 38);
        c.Poly(Sol("#a0505a"), 39, 33.5, 46, 29, 43, 33);
        c.Path(Sph(36, 56, 3, 5, sk, -0.25), 1.8, 1.7, 35, 52, 37, 57, 37, 60);
        c.Path(Sph(29, 56, 3, 5, sk), 1.9, 1.8, 30, 52, 28, 57, 28, 60);
        c.Ell(35.5, 60.5, 3, 1.6, Sph(35, 60, 3, 2, sk, -0.2));
        c.Ell(26, 60.5, 3.2, 1.6, Sph(26, 60, 3, 2, sk));
        c.Ell(33, 47, 7.5, 7, Sph(32, 45, 8, 8, sk));
        c.Poly(Sph(32, 47, 9, 8, rag), 25, 44, 40, 43, 42, 54, 39.5, 52, 37, 55, 34, 52, 31, 55, 28, 52, 25, 54);
        c.Line(25, 48, 41, 47, K.C("#8a7448"));
        c.S(29, 50, rag[0]); c.S(36, 46, rag[0]); c.S(38, 50, rag[3]);
        c.Ell(31, 35, 9, 8, Sph(29, 33, 9, 8, sk));
        c.Poly(Sph(17, 31, 8, 5, sk), 24, 32.5, 9, 26, 13, 31, 23, 38);
        c.Poly(Sol("#b8606a"), 22, 33.5, 13, 28.5, 16, 31.5, 22, 35.5);
        c.Line(22, 31, 28, 33, sk[0]); c.Line(29, 32, 32, 31, sk[0]);
        c.SE(24, 34, K.C("#f8e048")); c.SE(25, 34, K.C("#d01818")); c.SE(29, 34, K.C("#f8e048")); c.SE(30, 34, K.C("#d01818"));
        c.Poly(Sph(22, 37, 3, 3, sk), 24, 35, 18, 39.5, 22, 40.5, 25, 38);
        c.Line(21, 42, 28, 42, K.C("#2a0e0e")); c.Line(22, 43, 27, 43, K.C("#4a1818"));
        c.S(22, 41, K.C("#f0e8c8")); c.S(25, 42, K.C("#f0e8c8")); c.S(27, 41, K.C("#f0e8c8"));
        c.S(33, 27, sk[1]); c.S(34, 28, sk[1]); c.S(30, 27, sk[1]);
        c.Blade(17.5, 44.5, 12, 33, 1.7, Straight(0.7), BladeShade(blade));
        c.S(15, 39, K.C("#8a4a20")); c.S(14, 37, K.C("#7a3a18"));
        c.Seg(15.6, 46, 19.6, 44.2, 0.9, 0.9, Sol(K.C("#5a4030")));
        c.Path(Sph(23, 47, 4, 3, sk), 2.0, 1.7, 28, 45, 23, 48.5, 19.5, 47.5);
        c.Ell(18.8, 47, 2.1, 2.1, Sph(18, 46, 2, 2, sk));
        c.Outline(INK);
        return c;
    }

    public static Cv Skeleton()
    {
        var c = new Cv(64, 64);
        var bone = R("#5a5240", "#8c8268", "#c0b694", "#e8e0c4", "#fffaea");
        var rust = R("#2a1e1a", "#4a362c", "#6e5444", "#927560");
        var wood = R("#3a2412", "#5c3a1e", "#80562e", "#a47440");
        var cloth = R("#3a0c10", "#5e1418", "#82222a");
        var sblade = R("#3a3a40", "#646672", "#9498a4", "#c8ccd4");
        c.Blade(45, 17.5, 38, 1.5, 1.8, Straight(0.85), BladeShade(sblade));
        c.S(42, 10, K.C("#7a4a28")); c.S(41, 7, K.C("#6a3a20")); c.S(43, 13, K.C("#8a5a30"));
        c.Seg(42.6, 19.4, 47.6, 17.2, 0.9, 0.9, Sph(45, 18, 3, 2, rust));
        c.Seg(38, 32, 42, 26, 1.3, 1.2, Sph(40, 29, 3, 4, bone, -0.2));
        c.Seg(42, 26, 45, 20.5, 1.2, 1.1, Sph(43, 23, 3, 4, bone, -0.2));
        c.Ell(45.5, 20, 1.9, 1.9, Sph(45, 19, 2, 2, bone));
        c.Ell(46.5, 22.5, 1.1, 1.1, Sol(rust[2]));
        c.Path(Sph(37, 54, 2, 6, bone, -0.25), 1.3, 1.2, 35, 48, 37, 54, 38, 59);
        c.Seg(38.5, 60.2, 35, 60.2, 1.0, 1.0, Sol(bone[1]));
        c.Ell(37, 54, 1.6, 1.4, Sol(bone[2]));
        c.Ell(32, 47, 5, 2.6, Sph(31, 46, 5, 3, bone));
        c.Seg(33, 30, 33, 46, 1.1, 1.1, Sph(33, 38, 2, 9, bone));
        c.Ell(32, 37, 6.5, 6, Sph(31, 35, 7, 7, bone));
        foreach (int y in new[] { 35, 38, 41 }) for (int x = 25; x <= 39; x++) if (x < 32 || x > 33) c.Clear(x, y);
        for (int x = 26; x <= 38; x++) if (x < 32 || x > 33) c.Clear(x, 42);
        c.Seg(26, 31, 39, 31, 1.0, 1.0, Sph(32, 31, 7, 2, bone));
        c.Poly(Sph(32, 50, 5, 4, cloth), 28, 47, 36, 47, 37, 53, 34.5, 51, 32, 54.5, 30, 51, 27, 53);
        c.Path(Sph(29, 54, 2, 6, bone), 1.3, 1.2, 30, 48, 28, 54, 27, 59);
        c.Seg(27.5, 60.2, 23, 60.2, 1.0, 1.0, Sol(bone[2]));
        c.Ell(28, 54, 1.7, 1.5, Sol(bone[3]));
        c.Ell(31, 23, 6.5, 6.5, Sph(29, 21, 7, 7, bone));
        c.Rect(25, 27, 8, 3, Sph(28, 27, 5, 3, bone));
        c.Rect(26, 22, 2, 2, Sol(INK)); c.Rect(30, 22, 2, 2, Sol(INK));
        c.SE(26, 23, K.C("#ff3020")); c.SE(30, 23, K.C("#ff3020"));
        c.S(28, 25, INK); c.S(27, 25, bone[0]);
        for (int x = 25; x < 33; x += 2) c.S(x, 28, bone[0]);
        c.Line(25, 27, 32, 27, bone[1]);
        c.Ell(31, 20, 8, 5.5, Sph(29, 16, 8, 6, rust), false, (x, y) => y < 20.5);
        c.Rect(21, 19, 21, 2, Sph(30, 19, 11, 3, rust, -0.1)); c.Rect(21, 19, 21, 1, rust[3]);
        c.S(27, 16, rust[0]); c.S(34, 17, K.C("#8a4a28")); c.S(24, 18, K.C("#8a4a28"));
        c.Seg(27, 32, 24, 38, 1.3, 1.3, Sph(25, 35, 3, 4, bone));
        c.Ell(22, 42, 6, 8.5, Sph(20, 40, 6, 9, rust));
        c.Ell(22, 42, 4.8, 7.3, Sph(20, 40, 6, 9, wood));
        c.Line(20, 35, 20, 49, wood[0]); c.Line(24, 35, 24, 49, wood[0]);
        c.Ell(21.5, 42, 2, 2, Sph(21, 41, 2, 2, rust));
        c.S(21, 41, rust[3]);
        c.Outline(INK);
        c.Glow(28, 23, 5, K.C("#ff4020"), 0.25);
        return c;
    }

    public static Cv Orc()
    {
        var c = new Cv(64, 64);
        var sk = R("#1e2a1c", "#344830", "#4e6a40", "#6e8c52", "#92b06c");
        var lea = R("#24160e", "#3e2618", "#5c3a22", "#7e5232");
        var iron = R("#22252c", "#3c424c", "#5e6670", "#8a929c", "#c0c6cc");
        var wood = R("#3a2410", "#5a3a1c", "#7c5428", "#9a6c38");
        var hair = R("#0e0a0a", "#1e1616", "#322626");
        c.Path(Sph(49, 38, 5, 9, sk, -0.25), 4.5, 3.8, 46, 30, 50, 40, 51, 45);
        c.Rect(47, 41, 8, 3, Sph(51, 42, 4, 2, lea));
        c.Ell(51, 48, 3.6, 3.3, Sph(50, 47, 4, 4, sk, -0.2));
        c.Path(Sph(42, 55, 5, 6, lea, -0.2), 4.5, 4.2, 41, 50, 43, 55, 43, 58);
        c.Poly(Sph(43, 58, 6, 4, lea, -0.3), 37.5, 57, 48, 57, 48.5, 61, 37, 61);
        c.Ell(35, 36, 14, 13, Sph(32, 32, 14, 14, sk));
        c.Line(27, 39, 31, 41, sk[1]); c.Line(36, 39, 40, 41, sk[1]); c.Line(33, 31, 33, 40, sk[1]);
        c.Seg(24, 28, 46, 46, 1.4, 1.4, Sol(lea[1]));
        c.Ell(35, 37, 1.6, 1.6, Sph(35, 36, 2, 2, iron));
        c.Poly(Sph(34, 50, 13, 6, lea), 23, 46, 47, 46, 49, 55, 44, 53, 40, 56.5, 36, 53, 32, 56.5, 28, 53, 22.5, 55);
        c.Line(30, 48, 29, 55, lea[0]); c.Line(38, 48, 38, 55, lea[0]);
        c.Rect(23, 45, 25, 3, Sol(lea[0])); c.Rect(23, 45, 25, 1, Sol(lea[2]));
        c.Rect(32, 44, 5, 5, Sph(33, 45, 3, 3, iron)); c.S(33, 46, INK); c.S(35, 46, INK);
        c.Path(Sph(28, 55, 5, 6, lea), 4.5, 4.2, 29, 51, 27, 56, 27, 58);
        c.Poly(Sph(26, 58, 7, 4, lea, -0.1), 20.5, 57, 32, 57, 32.5, 61, 20, 61);
        c.Line(21, 57, 31, 57, lea[3]);
        c.Poly(Sph(33, 12, 4, 6, sk, -0.1), 31, 16, 39, 10, 34, 20);
        c.Ell(26, 19, 7.5, 7.5, Sph(24, 17, 8, 8, sk));
        c.Poly(Sph(24, 25, 7, 5, sk), 17.5, 21, 30, 21, 31, 28.5, 19.5, 28.5);
        c.Poly(Sph(27, 10, 6, 4, hair), 21, 12, 25, 9, 31, 8.5, 34, 13, 31, 13, 24, 13.5);
        c.Rect(18, 15, 10, 2, Sol(sk[1])); c.Rect(18, 15, 10, 1, Sol(sk[2]));
        c.SE(20, 17, K.C("#ff4020")); c.SE(21, 17, K.C("#ffb030")); c.SE(25, 17, K.C("#ff4020"));
        c.S(17, 19, sk[2]); c.S(17, 20, sk[1]); c.S(18, 20, sk[0]);
        c.Line(19, 24, 27, 24, sk[0]);
        var tusk = R("#8a7c5c", "#c8bc98", "#f0e8cc");
        c.Seg(20.5, 26.5, 19.5, 21.8, 1.1, 0.5, Sph(19, 23, 2, 3, tusk));
        c.Seg(26.5, 26.5, 26, 22.5, 1.0, 0.5, Sph(25, 23, 2, 3, tusk));
        c.S(23, 26, sk[1]); c.S(29, 26, sk[1]);
        c.Ell(22, 29.5, 6.8, 5, Sph(20, 27, 7, 6, iron));
        c.Seg(18.5, 26, 16.5, 20.5, 1.5, 0.3, Sph(17, 22, 2, 4, iron));
        c.Seg(23.5, 25, 23.5, 19, 1.5, 0.3, Sph(23, 21, 2, 4, iron));
        c.S(19, 30, iron[4]); c.S(25, 31, iron[4]);
        c.Seg(12.5, 61, 13, 12, 1.3, 1.3, Sph(12, 36, 2, 25, wood));
        c.Poly(Sph(6, 17, 8, 12, iron), 12, 13, 3, 6.5, 0.5, 18, 2.5, 30.5, 12, 24);
        c.Line(3, 7, 1, 18, iron[4]); c.Line(1, 19, 3, 30, iron[3]);
        c.Rect(11, 13, 4, 11, Sph(13, 18, 3, 6, iron)); c.S(12, 15, iron[4]); c.S(12, 21, iron[4]);
        c.S(6, 14, K.C("#6a1010")); c.S(5, 15, K.C("#8a1818")); c.S(7, 22, K.C("#6a1010"));
        c.Path(Sph(18, 39, 5, 9, sk), 4.3, 3.6, 21, 32, 16.5, 41, 15, 46);
        c.Rect(11, 41, 9, 4, Sph(15, 42, 5, 3, lea)); c.Line(11, 42, 19, 42, iron[3]);
        c.Ell(14, 48, 3.7, 3.5, Sph(13, 47, 4, 4, sk));
        c.Outline(INK);
        return c;
    }

    public static Cv Slime()
    {
        var c = new Cv(64, 64);
        var gel = R("#0e3a2a", "#1a6a3e", "#2e9a4e", "#56c860", "#9ae88a", "#e0ffd0");
        var inner = R("#0a2a1e", "#145032");
        Func<double, double, bool> below = (x, y) => y < 60.5;
        // puddle + body
        c.Ell(32, 59.5, 19, 2.6, Sph(30, 58, 19, 4, gel, -0.15));
        c.Ell(32, 49, 16.5, 14, Sph(30, 46, 18, 16, gel, 0.12), false, below);
        c.Poly(Sph(35, 36, 5, 6, gel), 30, 37, 36.5, 28.5, 40, 38);
        // swallowed things (seen through the gel)
        c.Ell(39, 53, 5.5, 3.5, Sol(gel[2]));
        c.Seg(35, 55, 43, 52, 1.0, 1.0, Sol(K.C("#b8c8a0")));
        c.S(34, 55, K.C("#d8e8c0")); c.S(44, 52, K.C("#d8e8c0"));
        c.Ell(43, 45, 2, 2, Sol(K.C("#c89a30"))); c.S(42, 44, K.C("#f0d070"));
        // bubbles
        foreach (var (bx, by, br) in new[] { (36.0, 42.0, 1.6), (44.0, 49.0, 1.2), (28.0, 55.0, 1.0), (40.0, 39.0, 0.9) })
        { c.Ell(bx, by, br, br, Sol(gel[4])); c.S((int)(bx - br * 0.5), (int)(by - br * 0.5), gel[5]); }
        // face (looking left)
        c.Ell(22, 45, 3.2, 3.8, Sol(K.C("#f4fff0"))); c.Ell(30, 45, 3.2, 3.8, Sol(K.C("#f4fff0")));
        c.Rect(20, 45, 2, 3, Sol(INK)); c.Rect(28, 45, 2, 3, Sol(INK));
        c.S(21, 45, K.C("#ffffff")); c.S(29, 45, K.C("#ffffff"));
        c.Poly(Sol(inner[0]), 20, 52, 29, 52, 27, 56, 22, 56);
        c.Rect(23, 55, 3, 1, K.C("#c04050"));
        c.S(21, 52, K.C("#f0fff0")); c.S(27, 52, K.C("#f0fff0"));
        // shine
        c.Ell(23, 38, 4, 2.2, Sol(gel[5])); c.S(19, 41, gel[5]); c.S(18, 43, gel[4]);
        // drips
        c.Seg(15, 52, 14.5, 57, 1.2, 0.9, Sol(gel[2])); c.Seg(48, 50, 49, 56, 1.2, 0.8, Sol(gel[1]));
        c.Outline(INK, 0.7);
        return c;
    }

    public static Cv Succubus()
    {
        var c = new Cv(64, 64);
        var sk = R("#5a3a66", "#8a669a", "#b896c4", "#dcc4e4", "#f4e8f6");
        var hair = R("#120a18", "#22142e", "#382048", "#503068");
        var dress = R("#1e0a1e", "#3a1238", "#581c50", "#7a2c6c", "#9c4488");
        var wing = R("#1a0c26", "#2e1844", "#46265e", "#603878");
        var wbone = R("#3a2050", "#5e3e7e", "#8466a4");
        var horn = R("#141018", "#2a2430", "#46404e", "#6a6272");
        c.Poly(Sph(16, 24, 12, 14, wing, -0.2), 28, 28, 20, 14, 12, 11, 5, 23, 10, 26, 7, 34, 14, 33, 15, 40, 26, 35);
        c.Path(Sol(wbone[0]), 1.1, 0.6, 28, 28, 20, 14, 12, 11);
        c.Seg(12, 11, 10, 26, 0.6, 0.6, Sol(wbone[0])); c.Seg(12, 11, 14, 33, 0.6, 0.6, Sol(wbone[0]));
        c.Poly(Sph(48, 22, 14, 16, wing), 35, 28, 46, 10, 58, 5, 62.5, 22, 56, 21, 59, 32, 52, 29, 52, 40, 44, 35, 38, 40);
        c.Path(Sph(46, 15, 12, 10, wbone), 1.4, 0.7, 35, 28, 46, 10, 58, 5);
        c.Seg(58, 5, 56, 21, 0.7, 0.6, Sol(wbone[1])); c.Seg(58, 5, 52, 29, 0.7, 0.6, Sol(wbone[1]));
        c.Seg(46, 10, 44, 35, 0.6, 0.6, Sol(wbone[0]));
        c.Seg(58, 5, 60, 2, 0.9, 0.2, Sol(horn[3]));
        c.Path(Sph(48, 50, 8, 6, sk, -0.25), 1.4, 0.9, 38, 48, 48, 55, 54, 52, 55, 46);
        c.Poly(Sph(55, 44, 3, 4, dress), 55, 47.5, 51.5, 44.5, 55, 39.5, 58.5, 44.5);
        c.Poly(Sph(36, 26, 6, 14, hair, -0.1), 30, 14, 37.5, 15, 40.5, 26, 40, 38, 35, 41, 33, 30);
        c.Poly(Sph(30, 42, 12, 18, dress), 28, 29, 36, 29, 37, 37, 38.5, 44, 44, 60.5, 20.5, 60.5, 25.5, 44, 26.5, 37);
        c.Line(31, 41, 27, 59, dress[1]); c.Line(35, 42, 38, 59, dress[1]);
        c.Line(21, 59, 43, 59, Gold[2]); c.Line(21, 60, 44, 60, Gold[0]);
        c.Rect(26, 37, 12, 2, Sph(31, 37, 6, 2, Gold));
        c.Poly(Sph(31, 30, 5, 3, dress), 27, 29, 37, 29, 34, 33, 30, 33);
        c.SE(32, 31, K.C("#ff50c0"));
        c.Rect(29, 25, 4, 5, Sol(sk[1]));
        c.Ell(30, 20, 6, 6.5, Sph(28, 18, 6, 7, sk));
        c.Poly(Sph(31, 14, 6, 4, hair), 26.5, 14, 30, 11.5, 36.5, 13, 37, 21, 34, 16, 30, 16.5, 27.5, 18);
        c.SE(25, 20, K.C("#ffd040")); c.SE(26, 20, K.C("#ffd040")); c.S(25, 19, hair[1]); c.S(26, 19, hair[1]);
        c.S(24, 22, sk[2]); c.S(25, 24, K.C("#8a2048")); c.S(26, 24, K.C("#6a1838"));
        c.Path(Sph(24, 10, 4, 4, horn), 1.7, 0.4, 29, 14, 26, 9, 22, 7.5, 20.5, 10);
        c.Path(Sph(37, 9, 4, 4, horn, -0.1), 1.7, 0.4, 33, 13, 35, 8, 39, 6, 41, 8.5);
        c.Path(Sph(24, 34, 5, 4, sk), 1.6, 1.3, 28, 31, 24, 37, 19, 36);
        c.Ell(18.3, 35.5, 1.7, 1.7, Sph(18, 35, 2, 2, sk));
        c.Outline(INK);
        c.Ell(15, 32, 3.2, 3.2, Sph(14, 31, 3, 3, R("#6a0a5a", "#c020a0", "#ff60e0", "#ffd0f8")), true);
        c.Glow(15, 32, 9, K.C("#ff40d0"), 0.45);
        c.Glow(25.5, 20, 3, K.C("#ffd040"), 0.3);
        return c;
    }

    public static Cv Dragon()
    {
        var c = new Cv(128, 128);
        var red = R("#2e0608", "#5a0e10", "#8a1a18", "#b82c22", "#e04a30", "#f87a50");
        var gold = R("#5a3410", "#8e5a1c", "#c48a2c", "#e8bc4a", "#fce48a");
        var memb = R("#2a0408", "#4a0a10", "#6e141a", "#92202a");
        var horn = R("#3a3024", "#6a5a44", "#a8987c", "#e0d4b8");
        c.Poly(Sph(28, 46, 30, 40, memb), 52, 52, 24, 14, 8, 34, 15, 40, 6, 58, 18, 61, 14, 77, 31, 74, 46, 86);
        c.Path(Sph(38, 30, 16, 20, red), 3.2, 2.0, 55, 56, 38, 30, 24, 14);
        c.Seg(24, 14, 8, 34, 1.5, 0.7, Sol(red[2])); c.Seg(24, 14, 6, 58, 1.5, 0.7, Sol(red[2])); c.Seg(24, 14, 14, 77, 1.4, 0.7, Sol(red[2]));
        c.Seg(24, 14, 20, 6, 1.8, 0.3, Sph(22, 9, 3, 5, horn));
        c.Ell(40, 101, 11, 13, Sph(37, 97, 11, 13, red, -0.15));
        c.Ell(33, 116, 7, 4.5, Sph(32, 114, 7, 5, red, -0.2));
        foreach (var x in new[] { 27.5, 31.5, 35.5 }) c.Seg(x, 118, x - 1, 124, 1.3, 0.4, Sph(x - 1, 120, 2, 3, horn));
        c.Ell(64, 84, 22, 26, Sph(56, 76, 24, 28, red));
        c.Ell(64, 88, 12, 22, Sph(60, 82, 13, 24, gold));
        for (int y = 70; y < 110; y += 4) for (int x = 52; x < 64; x++) { double dx = (x + 0.5 - 64) / 12.0, dy = (y + 0.5 - 88) / 22.0; if (dx * dx + dy * dy < 0.95) c.S(x, y, gold[1]); }
        for (int y = 60; y < 110; y += 3) for (int x = 42; x < 52; x += 3) { if (c.G(x, y) != 0 && K.Hash(x, y, 7) < 0.5) c.S(x + (y % 2), y, red[1]); }
        c.Path(Sph(46, 92, 7, 18, red), 6, 5, 50, 74, 46, 96, 46, 108);
        c.Ell(45, 113, 7.5, 5, Sph(43, 111, 8, 6, red));
        foreach (var x in new[] { 39.5, 44.0, 48.5 }) c.Seg(x, 116, x - 0.5, 124, 1.5, 0.4, Sph(x - 1, 119, 2, 4, horn));
        c.Ell(64, 54, 10.5, 16, Sph(60, 50, 11, 17, red));
        c.Ell(64, 58, 5, 12, Sph(62, 55, 6, 13, gold));
        for (int y = 48; y < 70; y += 3) for (int x = 59; x < 64; x++) { double dx = (x + 0.5 - 64) / 5.0, dy = (y + 0.5 - 58) / 12.0; if (dx * dx + dy * dy < 0.9) c.S(x, y, gold[1]); }
        c.Poly(Sph(44, 36, 8, 8, red, -0.15), 51, 28, 39, 33, 44, 36, 38, 43, 46, 41, 51, 40);
        c.Ell(64, 32, 15, 11, Sph(58, 26, 15, 12, red));
        c.Poly(Sph(60, 38, 11, 16, red), 53, 31, 75, 31, 73, 53, 55, 53);
        c.Path(Sph(44, 12, 8, 12, horn), 3.4, 0.6, 54, 24, 47, 16, 41, 7, 43, 1.5);
        c.Seg(51, 40, 46, 47, 1.4, 0.3, Sph(48, 43, 3, 4, horn));
        c.Poly(Sol(red[1]), 51, 27, 63, 30, 62, 33, 51, 30);
        c.PolyX(Sph(56, 31, 4, 2, R("#c86010", "#ffb020", "#fff080")), true, 52.5, 31, 60.5, 32, 59.5, 34.5, 54, 33.5);
        c.Rect(57, 31, 1, 4, K.S(INK));
        c.Rect(58, 44, 2, 2, K.S(INK)); c.S(59, 43, red[1]);
        c.Line(56, 40, 63, 41, red[2]);
        c.Rect(55, 48, 9, 6, Sol("#2a0404"));
        c.Rect(57, 50, 7, 3, K.S(K.C("#ff8020")), true); c.Rect(59, 51, 5, 1, K.S(K.C("#ffe060")), true);
        foreach (var x in new[] { 56, 59, 62 }) { c.S(x, 48, horn[3]); c.S(x, 49, horn[2]); }
        c.S(57, 53, horn[3]); c.S(61, 53, horn[3]);
        c.Poly(Sph(63, 18, 3, 4, horn), 61, 22, 64, 14, 64, 22);
        c.Seg(57, 53, 55, 58, 1.2, 0.3, Sph(55, 55, 2, 3, horn));
        c.Mirror();
        c.Path(Sph(104, 112, 14, 8, red), 5.5, 1.4, 84, 108, 96, 118, 110, 117, 119, 108, 121, 100);
        c.Poly(Sph(121, 96, 3, 4, horn), 121, 101, 118, 97, 121, 91, 124, 97);
        foreach (var (x, y) in new[] { (95, 112), (104, 112), (112, 111) }) c.Seg(x, y, x + 1, y - 4, 1.3, 0.3, Sol(horn[2]));
        c.Outline(INK, 0.78);
        c.Glow(56.5, 32.5, 5, K.C("#ffd040"), 0.4); c.Glow(71.5, 32.5, 5, K.C("#ffd040"), 0.4);
        c.Glow(64, 51, 9, K.C("#ff7020"), 0.45);
        return c;
    }
}

// =========================================================
//  BACKGROUNDS (320x180) – stage 1..5, darker each stage
// =========================================================
public class Bg
{
    public Cv c = new Cv(320, 180);
    public double Amb = 1, Ar = 1, Ag = 1, Ab = 1;
    public List<double[]> Lights = new List<double[]>();
    public void Light(double x, double y, double r, double i, double cr, double cg, double cb) => Lights.Add(new[] { x, y, r, i, cr, cg, cb });
    public Cv Finish()
    {
        var o = new Cv(c.W, c.H);
        for (int y = 0; y < c.H; y++)
            for (int x = 0; x < c.W; x++)
            {
                int i = y * c.W + x; uint p = c.P[i];
                if (c.E[i]) { o.P[i] = p; continue; }
                double dx = (x - 160) / 170.0, dy = (y - 95) / 120.0;
                double vig = 1 - 0.55 * (dx * dx + dy * dy);
                double lr = Amb * Ar * vig, lg = Amb * Ag * vig, lb = Amb * Ab * vig;
                foreach (var L in Lights)
                {
                    double d = Math.Sqrt((x - L[0]) * (x - L[0]) + (y - L[1]) * (y - L[1])) / L[2];
                    if (d >= 1) continue; double f = (1 - d) * (1 - d) * L[3];
                    lr += f * L[4]; lg += f * L[5]; lb += f * L[6];
                }
                double b = K.Bayer(x, y);
                Func<double, double> q = v => Math.Min(1.3, Math.Max(0.04, Math.Floor(v * 7 + b) / 7.0));
                o.P[i] = K.Make(255, K.Rr(p) * q(lr), K.Gg(p) * q(lg), K.Bb(p) * q(lb));
            }
        return o;
    }

    // ---- helpers ----
    public void Bricks(int x0, int y0, int x1, int y1, int bw, int bh, uint[] r, uint mortar, int seed, double crack = 0.15)
    {
        c.Rect(x0, y0, x1 - x0, y1 - y0, mortar);
        for (int row = 0; y0 + row * bh < y1; row++)
        {
            int y = y0 + row * bh; int off = (row % 2) * (bw / 2) + (int)(K.Hash(row, 1, seed) * 4);
            for (int bx = x0 - off - bw; bx < x1; bx += bw)
            {
                int w = bw; int sh = 1 + (int)(K.Hash(bx, row, seed) * (r.Length - 2));
                for (int yy = y; yy < Math.Min(y + bh - 1, y1); yy++)
                    for (int xx = bx; xx < bx + w - 1; xx++)
                    {
                        if (xx < x0 || xx >= x1) continue;
                        int k = sh;
                        if (yy == y) k = Math.Min(sh + 1, r.Length - 1);
                        else if (yy == y + bh - 2 || xx == bx + w - 2) k = sh - 1;
                        else if (xx == bx) k = Math.Min(sh + 1, r.Length - 1);
                        double n = K.Hash(xx, yy, seed + 3);
                        if (n < 0.07) k = Math.Max(0, k - 1); else if (n > 0.96) k = Math.Min(r.Length - 1, k + 1);
                        c.P[yy * c.W + xx] = r[k];
                    }
                if (K.Hash(bx, row, seed + 9) < crack)
                {
                    int cx = bx + 3 + (int)(K.Hash(bx, row, seed + 4) * (w - 6)), cy = y + 1;
                    for (int s = 0; s < bh - 3; s++) { c.S(cx, cy + s, r[0]); cx += K.Hash(cx, s, seed) < 0.5 ? 1 : 0; }
                }
            }
        }
    }
    public void Floor(int y0, uint[] r, uint gap, int seed)
    {
        c.Rect(0, y0, 320, 180 - y0, gap);
        int[] hs = { 6, 8, 10, 12, 14, 16 }; int y = y0 + 1, row = 0;
        while (y < 180)
        {
            int h = hs[Math.Min(row, hs.Length - 1)];
            int x = -(int)(K.Hash(row, 0, seed) * 30);
            while (x < 320)
            {
                int w = 20 + (int)(K.Hash(x, row, seed) * 22) + row * 5;
                int sh = 1 + (int)(K.Hash(x, row, seed + 1) * (r.Length - 2));
                for (int yy = y; yy < Math.Min(180, y + h - 1); yy++)
                    for (int xx = Math.Max(0, x); xx < Math.Min(320, x + w - 1); xx++)
                    {
                        int k = sh;
                        if (yy == y) k = Math.Min(sh + 1, r.Length - 1);
                        else if (yy == y + h - 2 || xx == x + w - 2) k = sh - 1;
                        double n = K.Hash(xx, yy, seed + 2);
                        if (n < 0.06) k = Math.Max(0, k - 1);
                        c.P[yy * 320 + xx] = r[k];
                    }
                x += w;
            }
            y += h; row++;
        }
        c.Rect(0, y0 - 2, 320, 2, K.Mix(gap, 0xFF000000, 0.3));
    }
    public void Torch(int x, int y, double li = 1.0)
    {
        var iron = K.R("#1a1a1e", "#34343c", "#55555f");
        c.Rect(x - 1, y, 3, 8, iron[1]); c.Rect(x - 1, y, 1, 8, iron[2]);
        c.Rect(x - 3, y - 2, 7, 3, iron[1]); c.Rect(x - 3, y - 2, 7, 1, iron[2]);
        c.Rect(x - 2, y + 7, 5, 1, iron[0]);
        c.Ell(x + 0.5, y - 6, 3.2, 5.5, K.S(K.C("#e04010")), true);
        c.Ell(x + 0.5, y - 5, 2.3, 3.8, K.S(K.C("#ff9a20")), true);
        c.Ell(x + 0.5, y - 4, 1.2, 2.0, K.S(K.C("#fff0a0")), true);
        c.SE(x, y - 12, K.C("#e04010")); c.SE(x + 1, y - 13, K.C("#a02008"));
        Light(x, y - 6, 75 * li, 0.9 * li, 1.0, 0.68, 0.38);
    }
    public void ArchDoor(int x, int y, int w, int h, uint[] wood, uint[] iron, uint[] stone, int seed)
    {
        double r = w / 2.0, cx = x + r, cy = y + r;
        Func<double, double, double, bool> inside = (px, py, pad) => (py >= cy && px >= x - pad && px < x + w + pad && py < y + h) || ((px - cx) * (px - cx) + (py - cy) * (py - cy) <= (r + pad) * (r + pad) && py < cy + 1);
        // stone frame
        c.Fill((px, py) => inside(px, py, 6), (px, py) =>
        {
            double ang = Math.Atan2(py + 0.5 - cy, px + 0.5 - cx);
            int blk = py + 0.5 < cy ? (int)((ang + Math.PI) / (Math.PI / 7)) : (int)((py - cy) / 10) + 20 + (px < cx ? 0 : 50);
            bool edge = py + 0.5 < cy ? Math.Abs(((ang + Math.PI) / (Math.PI / 7)) % 1) < 0.08 : (py - (int)cy) % 10 == 0;
            int k = 1 + (int)(K.Hash(blk, 3, seed) * (stone.Length - 2));
            return edge ? stone[0] : stone[k];
        }, x - 7, y - 7, x + w + 7, y + h);
        // door leaves
        c.Fill((px, py) => inside(px, py, 0), (px, py) =>
        {
            int pl = (px - x) / 6; int k = 1 + (int)(K.Hash(pl, 0, seed) * (wood.Length - 2));
            if ((px - x) % 6 == 5) return wood[0];
            if ((px - x) % 6 == 0) k = Math.Min(wood.Length - 1, k + 1);
            if (K.Noise(px * 0.7, py * 0.08, seed + pl) < 0.3) k = Math.Max(0, k - 1);
            return wood[k];
        }, x, y, x + w, y + h);
        c.Rect((int)cx - 1, (int)(cy - r), 2, h, wood[0]);
        foreach (int by in new[] { (int)cy + 6, y + h - 14 })
        {
            c.Rect(x, by, w, 3, iron[1]); c.Rect(x, by, w, 1, iron[2]);
            for (int bx = x + 3; bx < x + w; bx += 6) c.S(bx, by + 1, iron[3]);
        }
        c.Ell(cx - 5, cy + 22, 2.6, 2.6, K.S(iron[2])); c.Ell(cx - 5, cy + 22, 1.4, 1.4, K.S(wood[0]));
        c.Ell(cx + 4, cy + 22, 2.6, 2.6, K.S(iron[2])); c.Ell(cx + 4, cy + 22, 1.4, 1.4, K.S(wood[0]));
    }
    public void Vine(int x, int y, int len, int seed)
    {
        var g = K.R("#1e3a14", "#2e5a1e", "#4a8a2c", "#78b848");
        for (int i = 0; i < len; i++)
        {
            c.S(x, y + i, g[1]);
            if (K.Hash(x, i, seed) < 0.3) { int s = K.Hash(i, x, seed) < 0.5 ? -1 : 1; c.S(x + s, y + i, g[2]); c.S(x + s * 2, y + i, g[3]); c.S(x + s, y + i + 1, g[1]); }
            if (K.Hash(i, y, seed + 1) < 0.25) x += K.Hash(i, 3, seed) < 0.5 ? -1 : 1;
        }
    }
}

public static partial class Gen
{
    // ---------- Stage 1: dungeon gate (daylight) ----------
    public static Cv Bg1()
    {
        var b = new Bg(); var c = b.c; b.Amb = 0.95; b.Ar = 1; b.Ag = 0.97; b.Ab = 0.9;
        var stone = R("#2e342c", "#454c40", "#5e6656", "#78806c", "#949a84");
        b.Bricks(0, 0, 320, 132, 32, 16, stone, K.C("#1c201a"), 11, 0.2);
        // moss
        var moss = R("#2a4a1a", "#3e6a24", "#5a8a30");
        for (int y = 0; y < 132; y++) for (int x = 0; x < 320; x++)
            {
                double n = K.Fbm(x * 0.05, y * 0.08, 5);
                double bias = y > 100 ? (y - 100) * 0.006 : 0;
                if (n + bias > 0.66) c.P[y * 320 + x] = moss[(int)Math.Min(2, (n + bias - 0.66) * 20 + K.Bayer(x, y))];
            }
        // big arch opening to outside
        double ax = 66, ar = 44, ay = 64;
        Func<double, double, double, bool> open = (px, py, pad) => (py >= ay && px >= ax - ar - pad && px < ax + ar + pad && py < 132) || ((px - ax) * (px - ax) + (py - ay) * (py - ay) <= (ar + pad) * (ar + pad));
        c.Fill((px, py) => open(px, py, 7), (px, py) =>
        {
            double ang = Math.Atan2(py + 0.5 - ay, px + 0.5 - ax); bool ab = py + 0.5 < ay;
            double seg = ab ? (ang + Math.PI) / (Math.PI / 9) : (py - ay) / 12.0;
            int blk = (int)seg + (px < ax ? 0 : 40);
            bool edge = (seg % 1) < (ab ? 0.12 : 0.09);
            return edge ? stone[0] : stone[2 + (int)(K.Hash(blk, 1, 3) * 3)];
        }, ax - ar - 8, ay - ar - 8, ax + ar + 8, 132);
        var sky = R("#5a8ad0", "#7aa8e0", "#9cc4ec", "#c4e0f4", "#e8f4f8");
        c.Fill((px, py) => open(px, py, 0), K.VGrad(20, 118, sky), ax - ar, ay - ar, ax + ar, 132, true);
        // distant hills & trees
        for (int x = (int)(ax - ar); x < ax + ar; x++)
        {
            int h1 = 100 + (int)(Math.Sin(x * 0.07) * 5 + Math.Sin(x * 0.19) * 2);
            int h2 = 110 + (int)(Math.Sin(x * 0.11 + 2) * 4 + K.Hash(x, 0, 2) * 2);
            for (int y = h1; y < 132; y++) if (open(x + 0.5, y + 0.5, 0)) c.SE(x, y, y < h2 ? K.C("#6a90a8") : K.C("#4a7a48"));
            for (int y = h2; y < 132; y++) if (open(x + 0.5, y + 0.5, 0)) c.SE(x, y, y < 120 ? K.C("#4a7a48") : y < 126 ? K.C("#5a9a40") : K.C("#78b048"));
        }
        for (int i = 0; i < 9; i++) { double tx = ax - 38 + i * 9.5 + K.Hash(i, 0, 4) * 4; double ty = 108 + K.Hash(i, 1, 4) * 5; c.Ell(tx, ty, 3.5, 6, K.S(K.C("#2e5a3a")), true, (px, py) => open(px, py, 0)); c.Ell(tx - 1, ty - 1, 2, 4, K.S(K.C("#3e7048")), true, (px, py) => open(px, py, 0)); }
        c.Ell(ax + 18, ay - 18, 5, 5, K.S(K.C("#fff8d8")), true); c.Ell(ax + 18, ay - 18, 3.5, 3.5, K.S(K.C("#ffffff")), true);
        // vines
        foreach (var (vx, l) in new[] { (12, 40), (24, 18), (130, 52), (150, 26), (176, 44), (214, 22), (310, 34) }) b.Vine(vx, 0, l, vx);
        // door & torches
        b.ArchDoor(250, 64, 48, 68, R("#2a1a0e", "#4a2e18", "#6a4426", "#8a5c34"), R("#1a1a1e", "#3a3a44", "#5a5a66", "#8a8a96"), stone, 21);
        b.Torch(234, 82); b.Torch(314, 82);
        // floor
        b.Floor(132, R("#3a3830", "#55524a", "#706c60", "#8c8678"), K.C("#24221c"), 31);
        var grass = R("#2e5a1e", "#4a8a2c", "#78b848");
        for (int i = 0; i < 60; i++)
        {
            int gx = (int)(K.Hash(i, 0, 40) * 320), gy = 133 + (int)(Math.Pow(K.Hash(i, 1, 40), 1.4) * 46);
            if (gx > 140 && K.Hash(i, 2, 40) < 0.6) continue;
            for (int k = 0; k < 4; k++) c.S(gx + k - 1, gy - (k % 2) - (k == 1 ? 1 : 0), grass[k % 3]);
        }
        for (int x = (int)(ax - ar); x < ax + ar; x++) for (int y = 132; y < 140; y++) if (K.Hash(x, y, 9) < 0.5 - (y - 132) * 0.06) c.S(x, y, grass[(x + y) % 3]);
        b.Light(66, 100, 170, 0.45, 1.0, 1.0, 0.92);
        return b.Finish();
    }

    // ---------- Stage 2: torch-lit corridor ----------
    public static Cv Bg2()
    {
        var b = new Bg(); var c = b.c; b.Amb = 0.62; b.Ar = 1.0; b.Ag = 0.9; b.Ab = 0.8;
        var brick = R("#2a201c", "#46382e", "#62503e", "#80684e", "#9a8060");
        b.Bricks(0, 0, 320, 132, 20, 10, brick, K.C("#140e0c"), 12, 0.12);
        var pil = R("#3a3430", "#5a524a", "#7a7064", "#9a8e7e", "#bcae9a");
        foreach (int px in new[] { 4, 150 })
        {
            c.Rect(px, 0, 26, 132, (x, y) => { double t = (x - px) / 26.0; int k = t < 0.15 ? 3 : t < 0.45 ? 2 : t < 0.8 ? 1 : 0; if (y % 18 == 0) k = 0; if (K.Hash(x, y, 5) < 0.05) k = Math.Max(0, k - 1); return pil[k]; });
            c.Rect(px - 3, 112, 32, 20, (x, y) => pil[y == 112 ? 4 : (x - px + 3) < 8 ? 3 : 1]);
            c.Rect(px - 3, 6, 32, 8, (x, y) => pil[y == 6 ? 4 : y == 13 ? 0 : 2]);
            b.Torch(px + 13, 62);
        }
        // banners
        foreach (int bx in new[] { 74, 102 })
        {
            c.Rect(bx - 2, 12, 22, 2, K.C("#3a2a1a"));
            c.Poly(K.Sph(bx + 7, 34, 12, 24, Red), bx, 14, bx + 18, 14, bx + 18, 58, bx + 9, 66, bx, 58);
            c.Line(bx + 1, 15, bx + 1, 57, Gold[1]); c.Line(bx + 17, 15, bx + 17, 57, Gold[0]);
            // dice emblem
            c.Rect(bx + 4, 28, 11, 11, K.S(Gold[2])); c.Rect(bx + 4, 28, 11, 1, Gold[3]); c.Rect(bx + 4, 38, 11, 1, Gold[0]);
            foreach (var (dx, dy) in new[] { (2, 2), (5, 5), (8, 8), (8, 2), (2, 8) }) c.Rect(bx + 4 + dx, 28 + dy, 2, 2, Red[0]);
        }
        // chains
        for (int y = 0; y < 44; y++) { c.S(206 + (y % 4 < 2 ? 0 : 1), y, y % 4 == 0 ? K.C("#6a6a72") : K.C("#3a3a40")); }
        c.Ell(206.5, 46, 3, 3, K.S(K.C("#4a4a52"))); c.Ell(206.5, 46, 1.6, 1.6, K.S(brick[1]));
        b.ArchDoor(250, 58, 50, 74, R("#24160c", "#40281a", "#5e3c24", "#7a5030"), R("#18181c", "#363640", "#565662", "#86869a"), pil, 22);
        b.Torch(236, 80, 0.9);
        b.Floor(132, R("#2a241e", "#443a30", "#5e5244", "#7a6a56"), K.C("#16120e"), 32);
        // debris
        for (int i = 0; i < 14; i++) { int x = (int)(K.Hash(i, 0, 50) * 320), y = 134 + (int)(K.Hash(i, 1, 50) * 44); c.Rect(x, y, 2, 1, brick[3]); c.S(x, y + 1, brick[0]); }
        return b.Finish();
    }

    // ---------- Stage 3: catacombs ----------
    public static Cv Bg3()
    {
        var b = new Bg(); var c = b.c; b.Amb = 0.5; b.Ar = 0.78; b.Ag = 0.86; b.Ab = 1.1;
        var st = R("#1a1e28", "#2a3040", "#3c4658", "#525e74", "#6a7890");
        b.Bricks(0, 0, 320, 132, 24, 12, st, K.C("#0c0e14"), 13, 0.18);
        var bone = R("#5a5444", "#8a8268", "#b8ae90", "#e0d8bc");
        int ni = 0;
        foreach (int ny in new[] { 22, 70 })
            for (int nx = 8; nx < 224; nx += 36)
            {
                ni++;
                double cx = nx + 12, top = ny;
                c.Fill((px, py) => (py >= top + 8 && py < top + 30 && px >= nx && px < nx + 24) || ((px - cx) * (px - cx) + (py - top - 8) * (py - top - 8) <= 144 && py < top + 9), (x, y) => K.Hash(x, y, 2) < 0.1 ? K.C("#10121a") : K.C("#080a0e"), nx, top - 4, nx + 24, top + 30);
                c.Rect(nx - 2, (int)top + 30, 28, 3, (x, y) => y == top + 30 ? st[4] : st[2]);
                // contents: skulls & bones
                for (int s = 0; s < 2; s++)
                {
                    double sx = nx + 7 + s * 10 + K.Hash(ni, s, 3) * 2, sy = top + 25;
                    if (K.Hash(ni, s, 8) < 0.7)
                    {
                        c.Ell(sx, sy, 3.6, 3.3, K.Sph(sx - 1, sy - 1, 4, 4, bone));
                        c.S((int)sx - 2, (int)sy, K.C("#0a0a0e")); c.S((int)sx + 1, (int)sy, K.C("#0a0a0e")); c.S((int)sx, (int)sy + 2, bone[0]);
                    }
                    else { c.Line((int)sx - 4, (int)sy + 3, (int)sx + 4, (int)sy + 1, bone[2]); c.S((int)sx - 4, (int)sy + 2, bone[3]); c.S((int)sx + 4, (int)sy, bone[3]); }
                }
                c.Line(nx + 2, (int)top + 29, nx + 21, (int)top + 29, bone[1]);
                if (ni % 3 == 1)
                {
                    int kx = nx + 20, ky = (int)top + 26;
                    c.Rect(kx, ky, 2, 4, K.C("#e8e0c0")); c.S(kx, ky, K.C("#fff8e0"));
                    c.SE(kx, ky - 1, K.C("#ffb040")); c.SE(kx, ky - 2, K.C("#fff0a0")); c.SE(kx + 1, ky - 1, K.C("#ff8020"));
                    b.Light(kx, ky - 2, 34, 0.75, 1.0, 0.7, 0.4);
                }
            }
        // cobwebs
        foreach (var (wx, wy, sx) in new[] { (0, 0, 1), (319, 0, -1) })
        {
            uint web = K.WithA(K.C("#c8d0dc"), 120);
            for (int k = 0; k < 5; k++) { double a = k * Math.PI / 8; c.Line(wx, wy, wx + sx * (int)(Math.Cos(a) * 34), wy + (int)(Math.Sin(a) * 34), web); }
            for (int rr = 8; rr <= 32; rr += 8) for (double a = 0; a <= Math.PI / 2; a += 0.03) c.S(wx + sx * (int)(Math.Cos(a) * rr * (1 + 0.1 * Math.Sin(a * 8))), wy + (int)(Math.Sin(a) * rr), web);
        }
        // portcullis gate
        var iron = R("#101218", "#262a34", "#3e4452", "#5c6474");
        double gcx = 274, gr = 26, gtop = 60;
        c.Fill((px, py) => (py >= gtop + gr && px >= gcx - gr - 6 && px < gcx + gr + 6 && py < 132) || ((px - gcx) * (px - gcx) + (py - gtop - gr) * (py - gtop - gr) <= (gr + 6) * (gr + 6)), (x, y) => st[(int)(K.Hash(x / 6, y / 8, 4) * 2) + 2], gcx - gr - 6, gtop - 6, gcx + gr + 6, 132);
        c.Fill((px, py) => (py >= gtop + gr && px >= gcx - gr && px < gcx + gr && py < 132) || ((px - gcx) * (px - gcx) + (py - gtop - gr) * (py - gtop - gr) <= gr * gr), (x, y) => K.C("#04050a"), gcx - gr, gtop, gcx + gr, 132);
        for (int x = (int)(gcx - gr) + 3; x < gcx + gr; x += 6) c.Fill((px, py) => ((px - gcx) * (px - gcx) + (py - gtop - gr) * (py - gtop - gr) <= gr * gr || py >= gtop + gr) && py < 132, (xx, yy) => xx == x ? iron[3] : iron[1], x, gtop, x + 1, 131);
        for (int y = (int)gtop + 14; y < 132; y += 12) c.Fill((px, py) => ((px - gcx) * (px - gcx) + (py - gtop - gr) * (py - gtop - gr) <= gr * gr || py >= gtop + gr) && px >= gcx - gr && px < gcx + gr, (xx, yy) => yy == y ? iron[3] : iron[1], gcx - gr, y, gcx + gr, y + 1);
        for (int x = (int)(gcx - gr) + 3; x < gcx + gr; x += 6) { c.S(x, 131, iron[3]); c.S(x, 130, iron[2]); }
        b.Floor(132, R("#161a22", "#262c38", "#384050", "#4c566a"), K.C("#0a0c10"), 33);
        for (int i = 0; i < 18; i++)
        {
            int x = (int)(K.Hash(i, 0, 60) * 320), y = 136 + (int)(K.Hash(i, 1, 60) * 40);
            if (K.Hash(i, 2, 60) < 0.25) { c.Ell(x, y, 3, 2.6, K.Sph(x - 1, y - 1, 3, 3, bone)); c.S(x - 1, y, K.C("#101014")); c.S(x + 1, y, K.C("#101014")); }
            else { int len = 3 + (int)(K.Hash(i, 3, 60) * 4); c.Line(x, y, x + len, y - (i % 2), bone[2]); c.S(x - 1, y, bone[3]); c.S(x + len + 1, y - (i % 2), bone[3]); }
        }
        b.Light(160, 40, 220, 0.12, 0.7, 0.8, 1.0);
        return b.Finish();
    }

    // ---------- Stage 4: abyss crystal cave ----------
    public static Cv Bg4()
    {
        var b = new Bg(); var c = b.c; b.Amb = 0.4; b.Ar = 0.85; b.Ag = 0.72; b.Ab = 1.1;
        var rock = R("#110e18", "#1e1828", "#2c243a", "#3c3250", "#504468");
        for (int y = 0; y < 180; y++) for (int x = 0; x < 320; x++)
            {
                double n = K.Fbm(x * 0.03, y * 0.05, 77, 5);
                double ridge = Math.Abs(K.Noise(x * 0.04, y * 0.09, 78) - 0.5) * 2;
                double v = n * 0.75 + ridge * 0.3;
                int k = (int)(v * 5.2 + K.Bayer(x, y) * 0.6 - 0.6);
                if (ridge < 0.06) k = 0;
                c.P[y * 320 + x] = rock[Math.Clamp(k, 0, 4)];
            }
        // stalactites
        for (int i = 0; i < 16; i++)
        {
            double sx = i * 21 + K.Hash(i, 0, 5) * 12, len = 10 + K.Hash(i, 1, 5) * 26, w = 4 + K.Hash(i, 2, 5) * 6;
            c.Poly(K.Sph(sx - w / 3, len / 3, w, len, rock), sx - w, 0, sx + w, 0, sx + 1, len);
        }
        // floor
        int[] fl = new int[320];
        for (int x = 0; x < 320; x++) fl[x] = 130 + (int)(K.Fbm(x * 0.04, 0, 90, 3) * 8 - 4);
        for (int x = 0; x < 320; x++) for (int y = fl[x]; y < 180; y++)
            {
                double n = K.Fbm(x * 0.06, y * 0.12, 91, 3); int k = (int)(n * 4 + K.Bayer(x, y) * 0.5) - (y - fl[x] > 2 ? 0 : -1);
                if (y == fl[x]) k = 4; c.P[y * 320 + x] = rock[Math.Clamp(k, 0, 4)];
            }
        for (int i = 0; i < 12; i++) { double rx = K.Hash(i, 0, 92) * 320, ry = 145 + K.Hash(i, 1, 92) * 32, rr = 2 + K.Hash(i, 2, 92) * 4; c.Ell(rx, ry, rr * 1.4, rr, K.Sph(rx - 1, ry - 1, rr * 1.4, rr, rock)); }
        // rune-sealed slab door
        var slab = R("#1a1626", "#2a2438", "#3c344e", "#524868");
        c.Poly(K.Sph(266, 90, 30, 50, slab), 246, 132, 248, 70, 258, 56, 282, 56, 292, 70, 294, 132);
        c.Line(270, 56, 270, 131, slab[0]);
        var rune = K.C("#e070ff");
        for (double a = 0; a < Math.PI * 2; a += 0.02) { c.SE((int)(270 + Math.Cos(a) * 14), (int)(94 + Math.Sin(a) * 14), rune); }
        for (double a = 0; a < Math.PI * 2; a += 0.03) { c.SE((int)(270 + Math.Cos(a) * 10), (int)(94 + Math.Sin(a) * 10), K.C("#9040c0")); }
        for (int k = 0; k < 6; k++) { double a = k * Math.PI / 3; c.Line((int)(270 + Math.Cos(a) * 10), (int)(94 + Math.Sin(a) * 10), (int)(270 + Math.Cos(a + Math.PI * 2 / 3) * 10), (int)(94 + Math.Sin(a + Math.PI * 2 / 3) * 10), rune, true); }
        for (int k = 0; k < 8; k++) { double a = k * Math.PI / 4; int rx = (int)(270 + Math.Cos(a) * 18), ry = (int)(94 + Math.Sin(a) * 18); c.SE(rx, ry, rune); c.SE(rx + 1, ry, K.C("#9040c0")); }
        b.Light(270, 94, 60, 0.7, 0.9, 0.45, 1.0);
        // crystals
        var cry = R("#3a1050", "#7a2898", "#b850d8", "#f0a0ff");
        foreach (var (cx, cy, s) in new[] { (30, 132, 1.3), (118, 134, 0.9), (196, 131, 1.1), (232, 134, 0.7), (310, 133, 1.0), (70, 40, 0.6), (180, 30, 0.7) })
        {
            bool ceil = cy < 100;
            for (int k = -1; k <= 1; k++)
            {
                double h = (16 + Math.Abs(k) * -5) * s, w = 3.2 * s, ox = cx + k * 6 * s, tilt = k * 4 * s;
                double dir = ceil ? 1 : -1;
                c.PolyX((x, y) => { double t = (x - (ox + tilt * 0.5)) / w; return t < -0.3 ? cry[3] : t < 0.3 ? cry[2] : cry[1]; }, true,
                    ox - w, cy, ox - w + tilt * 0.6, cy + dir * h * 0.75, ox + tilt, cy + dir * h, ox + w + tilt * 0.6, cy + dir * h * 0.75, ox + w, cy);
            }
            b.Light(cx, cy + (ceil ? 10 : -10), 70 * s, 0.85, 0.85, 0.4, 1.0);
        }
        return b.Finish();
    }

    // ---------- Stage 5: dragon's lair ----------
    public static Cv Bg5()
    {
        var b = new Bg(); var c = b.c; b.Amb = 0.26; b.Ar = 1.1; b.Ag = 0.6; b.Ab = 0.55;
        var rock = R("#120808", "#22100c", "#341a12", "#4c261a", "#663624");
        for (int y = 0; y < 180; y++) for (int x = 0; x < 320; x++)
            {
                double n = K.Fbm(x * 0.025, y * 0.04, 120, 5); double ridge = Math.Abs(K.Noise(x * 0.03, y * 0.07, 121) - 0.5) * 2;
                int k = (int)((n * 0.8 + ridge * 0.25) * 5.4 + K.Bayer(x, y) * 0.6 - 0.8); if (ridge < 0.05) k = 0;
                c.P[y * 320 + x] = rock[Math.Clamp(k, 0, 4)];
            }
        var lava = R("#8a1804", "#c83a08", "#f07010", "#ffb030", "#fff080");
        // lava falls
        foreach (var (fx, fw) in new[] { (34, 7), (126, 5), (200, 6) })
        {
            int top = 8 + fx % 20;
            for (int y = top; y < 122; y++) for (int x = fx - fw / 2 - (y - top) / 40; x <= fx + fw / 2 + (y - top) / 40; x++)
                {
                    double t = Math.Abs(x - fx) / (fw / 2.0 + 1);
                    int k = (int)((1 - t) * 3 + K.Noise(x * 0.5, y * 0.25, 7) * 1.6); c.SE(x, y, lava[Math.Clamp(k, 0, 4)]);
                }
            c.Rect(fx - 5, top - 3, 11, 3, rock[1]);
            b.Light(fx, 70, 60, 0.6, 1.0, 0.5, 0.2);
        }
        // lava river
        for (int y = 114; y < 128; y++) for (int x = 0; x < 320; x++)
            {
                double n = K.Noise(x * 0.12, y * 0.4, 130) + Math.Sin(x * 0.15 + y) * 0.15;
                int k = (int)(n * 4.2 + (y - 114) * 0.06 + K.Bayer(x, y) * 0.5); if (K.Noise(x * 0.08, y * 0.3, 131) > 0.72) k = -1;
                if (k < 0) c.P[y * 320 + x] = rock[1]; else c.SE(x, y, lava[Math.Clamp(k, 0, 4)]);
            }
        for (int x = 0; x < 320; x += 40) b.Light(x + 20, 120, 80, 0.75, 1.0, 0.42, 0.15);
        // floor ledge
        for (int x = 0; x < 320; x++) { int top = 128 + (int)(K.Noise(x * 0.1, 0, 140) * 4); for (int y = top; y < 180; y++) { double n = K.Fbm(x * 0.05, y * 0.1, 141, 3); int k = y <= top + 1 ? 4 : (int)(n * 4.2 + K.Bayer(x, y) * 0.5) - 1; c.P[y * 320 + x] = rock[Math.Clamp(k, 0, 4)]; } }
        // gold hoard piles
        var gold = R("#5a3410", "#9a6418", "#d49a2c", "#f4cc50", "#fff4b0");
        foreach (var (gx, gy, gw, gh) in new[] { (36.0, 160.0, 34.0, 14.0), (150.0, 172.0, 44.0, 12.0), (300.0, 165.0, 30.0, 14.0), (104, 150, 16, 6) })
        {
            c.Ell(gx, gy, gw, gh, (x, y) => { var bs = K.Sph(gx - gw * 0.3, gy - gh, gw, gh * 1.3, gold)(x, y); return K.Hash(x, y, 150) < 0.12 ? gold[0] : bs; }, false, (x, y) => y < gy + 2);
            for (int i = 0; i < 18; i++) { int cx = (int)(gx + (K.Hash(i, 0, (int)gx) - 0.5) * gw * 1.6), cy = (int)(gy - K.Hash(i, 1, (int)gx) * gh * 0.8); if (c.G(cx, cy) == 0) continue; c.S(cx, cy, gold[4]); c.S(cx + 1, cy, gold[2]); }
            for (int i = 0; i < 4; i++) { int sx = (int)(gx + (K.Hash(i, 3, (int)gx) - 0.5) * gw), sy = (int)(gy - gh * 0.5 - K.Hash(i, 4, (int)gx) * gh * 0.4); c.SE(sx, sy, K.C("#ffffff")); c.SE(sx - 1, sy, gold[4]); c.SE(sx + 1, sy, gold[4]); c.SE(sx, sy - 1, gold[4]); c.SE(sx, sy + 1, gold[4]); }
            b.Light(gx, gy - gh, gw * 1.8, 0.7, 1.0, 0.85, 0.4);
        }
        // chest
        c.Rect(92, 140, 16, 9, K.Sph(96, 142, 10, 8, R("#2a1408", "#4a2810", "#6a3c1a")));
        c.Rect(92, 137, 16, 3, K.S(K.C("#6a3c1a"))); c.Rect(92, 140, 16, 1, Gold[2]); c.Rect(99, 141, 2, 3, Gold[3]);
        // giant iron gate
        var iron = R("#0e0c0e", "#201c20", "#363036", "#504850", "#706870");
        c.Poly(K.S(rock[3]), 228, 132, 228, 52, 240, 34, 304, 34, 316, 52, 316, 132);
        c.Poly(K.Sph(262, 70, 40, 60, iron), 234, 132, 234, 56, 244, 42, 300, 42, 310, 56, 310, 132);
        c.Line(272, 42, 272, 131, iron[0]);
        for (int y = 54; y < 132; y += 16) { c.Line(235, y, 309, y, iron[3]); for (int x = 238; x < 308; x += 7) c.S(x, y + 2, iron[4]); }
        c.Ell(272, 80, 12, 12, K.Sph(268, 76, 12, 12, Gold));
        c.Ell(272, 80, 8, 8, K.S(iron[1]));
        c.Poly(K.S(Gold[2]), 266, 76, 272, 72, 278, 76, 276, 86, 272, 89, 268, 86);
        c.SE(269, 79, K.C("#ff3010")); c.SE(275, 79, K.C("#ff3010"));
        c.Ell(262, 104, 3.5, 3.5, K.S(Gold[1])); c.Ell(262, 104, 2, 2, K.S(iron[1])); c.Ell(282, 104, 3.5, 3.5, K.S(Gold[1])); c.Ell(282, 104, 2, 2, K.S(iron[1]));
        b.Light(272, 80, 70, 0.55, 1.0, 0.55, 0.3);
        // embers
        for (int i = 0; i < 40; i++) { int x = (int)(K.Hash(i, 0, 160) * 320), y = (int)(K.Hash(i, 1, 160) * 120); c.SE(x, y, K.Hash(i, 2, 160) < 0.5 ? K.C("#ff9030") : K.C("#ffd060")); }
        // bones
        var bone = R("#5a5040", "#8a7e64", "#b8aa88");
        c.Ell(208, 150, 6, 4.5, K.Sph(206, 148, 6, 5, bone)); c.S(205, 150, K.C("#100808")); c.S(209, 150, K.C("#100808"));
        c.Line(214, 154, 226, 150, bone[2]); c.Line(186, 158, 196, 160, bone[1]);
        return b.Finish();
    }
}

// =========================================================
//  RUN
// =========================================================
public static partial class Gen
{
    static void Save(Cv c, string root, string rel, int scale)
    {
        c.Save(Path.Combine(root, rel));
        c.Scale(scale).Save(Path.Combine(root, "preview", Path.GetFileNameWithoutExtension(rel) + "_x" + scale + ".png"));
    }
    static Cv Shadow(Cv bg, int cx, int y, int rx)
    {
        for (int yy = -2; yy <= 2; yy++) for (int xx = -rx; xx <= rx; xx++) { double d = (xx * xx) / (double)(rx * rx) + (yy * yy) / 4.0; if (d <= 1) bg.S(cx + xx, y + yy, K.WithA(0xFF000000, 110)); }
        return bg;
    }
    public static void Run(string root)
    {
        Directory.CreateDirectory(root);
        var bgs = new[] { Bg1(), Bg2(), Bg3(), Bg4(), Bg5() };
        string[] bgn = { "bg_stage1_gate", "bg_stage2_corridor", "bg_stage3_catacomb", "bg_stage4_abyss", "bg_stage5_lair" };
        for (int i = 0; i < 5; i++) Save(bgs[i], root, "backgrounds/" + bgn[i] + ".png", 4);

        var mons = new[] { Goblin(), Skeleton(), Orc(), Succubus() };
        string[] mn = { "goblin", "skeleton_soldier", "orc", "succubus" };
        for (int i = 0; i < 4; i++) Save(mons[i], root, "monsters/" + mn[i] + ".png", 8);
        var dragon = Dragon(); Save(dragon, root, "monsters/red_dragon_boss.png", 5);
        var slime = Slime(); Save(slime, root, "monsters/slime.png", 8);

        // weapon ids: 1 longsword, 2 rune blade, 3 mace, 4 bow, 5 dual daggers
        string[] wn = { "", "longsword", "runeblade", "mace", "bow", "dual_daggers" };
        int[] setWeapon = { 0, W_MACE, W_LONG, W_RUNE };
        Save(Warrior(0, 0, 0, 0), root, "player/warrior_base.png", 8);
        for (int t = 1; t <= 3; t++) Save(Warrior(t, t, t, setWeapon[t]), root, "player/warrior_fullset_t" + t + ".png", 8);
        for (int w = 1; w <= 5; w++) Save(Warrior(0, 0, 0, w), root, "player/warrior_weapon_" + wn[w] + ".png", 8);

        for (int t = 1; t <= 3; t++)
        {
            Save(Helmet(t), root, "items/helmet_" + t + ".png", 8);
            Save(TopArmor(t), root, "items/armor_top_" + t + ".png", 8);
            Save(BottomArmor(t), root, "items/armor_bottom_" + t + ".png", 8);
        }
        for (int w = 1; w <= 5; w++) Save(Weapon(w), root, "items/weapon_" + wn[w] + ".png", 8);

        // ---- stage mockups: progressive equipment ----
        int[][] eq = { new[] { 0, 0, 0, 0 }, new[] { 0, 0, 0, W_RUNE }, new[] { 3, 0, 0, W_RUNE }, new[] { 3, 3, 0, W_RUNE }, new[] { 3, 3, 3, W_RUNE } };
        int floorY = 152;
        for (int s = 0; s < 5; s++)
        {
            var m = new Cv(320, 180); m.Blit(bgs[s], 0, 0);
            Shadow(m, 88, floorY, 12);
            m.Blit(Warrior(eq[s][0], eq[s][1], eq[s][2], eq[s][3]), 56, floorY - 61);
            if (s < 4) { Shadow(m, 232, floorY, s == 2 ? 16 : 12); m.Blit(mons[s], 200, floorY - 61); }
            else { Shadow(m, 244, floorY + 1, 34); m.Blit(dragon, 180, floorY - 124); }
            m.Scale(4).Save(Path.Combine(root, "preview", "mockup_stage" + (s + 1) + "_x4.png"));
        }

        // ---- lineup sheets ----
        uint bgc = K.C("#1a1622");
        var line = new Cv(8 + 7 * 68 + 132, 140);
        for (int i = 0; i < line.P.Length; i++) line.P[i] = bgc;
        var lineup = new List<Cv> { Warrior(0, 0, 0, 0), Warrior(3, 3, 3, W_RUNE), slime, mons[0], mons[1], mons[2], mons[3] };
        for (int i = 0; i < lineup.Count; i++) line.Blit(lineup[i], 6 + i * 68, 70);
        line.Blit(dragon, 6 + 7 * 68, 6);
        line.Scale(4).Save(Path.Combine(root, "preview", "sheet_characters_x4.png"));

        var items = new Cv(4 + 5 * 36, 4 + 4 * 36);
        for (int i = 0; i < items.P.Length; i++) items.P[i] = bgc;
        Func<int, Cv>[] rows = { Helmet, TopArmor, BottomArmor, Weapon };
        for (int r = 0; r < 4; r++) for (int t = 1; t <= (r == 3 ? 5 : 3); t++)
            {
                var slot = K.C("#2a2434");
                items.Rect(2 + (t - 1) * 36, 2 + r * 36, 34, 34, slot);
                items.Blit(rows[r](t), 3 + (t - 1) * 36, 3 + r * 36);
            }
        items.Scale(6).Save(Path.Combine(root, "preview", "sheet_items_x6.png"));

        var ws = new Cv(4 + 5 * 66, 68);
        for (int i = 0; i < ws.P.Length; i++) ws.P[i] = bgc;
        for (int w = 1; w <= 5; w++) ws.Blit(Warrior(2, 2, 2, w), 2 + (w - 1) * 66, 2);
        ws.Scale(5).Save(Path.Combine(root, "preview", "sheet_warrior_weapons_x5.png"));

        var bgsheet = new Cv(320 * 2 + 6, 180 * 3 + 8);
        for (int i = 0; i < bgsheet.P.Length; i++) bgsheet.P[i] = bgc;
        for (int i = 0; i < 5; i++) bgsheet.Blit(bgs[i], 2 + (i % 2) * 322, 2 + (i / 2) * 182);
        bgsheet.Scale(2).Save(Path.Combine(root, "preview", "sheet_backgrounds_x2.png"));
        Console.WriteLine("done -> " + Path.GetFullPath(root));
    }
}
