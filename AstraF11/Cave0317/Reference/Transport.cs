using System;
using System.Collections.Generic;

namespace PhoenixUltraGI.Reference
{
    // CPU mirror of PhoenixGI.hlsl 0.3.8 (PhxGiDirect, PhxGiGather, PhxGiTrace face interpolation),
    // single precision where the shader is, for offline numerical tests and for comparison with the
    // same kernels executed on the GPU by GpuHarness. The gather here is Jacobi (reads the previous
    // frame's E_i); the GPU kernel updates in place. Both converge to the same fixed point.
    internal struct V3
    {
        public float X, Y, Z;
        public V3(float x, float y, float z) { X = x; Y = y; Z = z; }
        public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V3 operator *(V3 a, float s) => new V3(a.X * s, a.Y * s, a.Z * s);
        public static V3 operator *(V3 a, V3 b) => new V3(a.X * b.X, a.Y * b.Y, a.Z * b.Z);
        public static float Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        public static V3 Cross(V3 a, V3 b) => new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        public V3 Normalized() { float l = MathF.Sqrt(Dot(this, this)); return this * (1f / l); }
        public float Luma => 0.2126f * X + 0.7152f * Y + 0.0722f * Z;
        public float this[int i] => i == 0 ? X : i == 1 ? Y : Z;
        public override string ToString() => FormattableString.Invariant($"({X:G5}, {Y:G5}, {Z:G5})");
    }

    internal struct I3
    {
        public int X, Y, Z;
        public I3(int x, int y, int z) { X = x; Y = y; Z = z; }
        public static I3 operator +(I3 a, I3 b) => new I3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static I3 operator -(I3 a, I3 b) => new I3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static I3 operator *(I3 a, int s) => new I3(a.X * s, a.Y * s, a.Z * s);
        public static bool operator ==(I3 a, I3 b) => a.X == b.X && a.Y == b.Y && a.Z == b.Z;
        public static bool operator !=(I3 a, I3 b) => !(a == b);
        public override bool Equals(object o) => o is I3 b && this == b;
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);
        public override string ToString() => $"({X},{Y},{Z})";
    }

    internal static class Rgb9e5
    {
        // 0.3.8 face caches: PhxGiPackE / PhxGiUnpackE = RGB9E5 of the value x GiStoreScale (lux in, lux out).
        public const float Store = InferSSD.PhoenixUltraGI.Shaders.PhoenixShaderContract.GiStoreScale, Load = 1f / Store;
        public static uint Pack(V3 c) => PackRaw(c * Store);
        public static V3 Unpack(uint v) => UnpackRaw(v) * Load;
        // Same rules as PhxPackRGB9E5 / PhxUnpackRGB9E5.
        public static uint PackRaw(V3 c)
        {
            if (!float.IsFinite(c.X) || !float.IsFinite(c.Y) || !float.IsFinite(c.Z)) c = default;
            c = new V3(Math.Clamp(c.X, 0f, 65408f), Math.Clamp(c.Y, 0f, 65408f), Math.Clamp(c.Z, 0f, 65408f));
            float m = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
            if (m < 5.9604645e-8f) return 0u;
            int e = Math.Max(-16, (int)MathF.Floor(MathF.Log2(m))) + 16;
            float scale = MathF.Pow(2f, e - 24);
            if ((uint)MathF.Floor(m / scale + 0.5f) == 512u) { e += 1; scale *= 2f; }
            uint r = Math.Min((uint)MathF.Floor(c.X / scale + 0.5f), 511u);
            uint g = Math.Min((uint)MathF.Floor(c.Y / scale + 0.5f), 511u);
            uint b = Math.Min((uint)MathF.Floor(c.Z / scale + 0.5f), 511u);
            return r | (g << 9) | (b << 18) | ((uint)e << 27);
        }
        // PhxPackRGB9E5Dither: stochastic rounding with u in [0, 1) per channel (GI Stability display mean).
        // 0.3.13: only exact 0 packs to 0 (0.3.12 flushed values below the smallest quantum before the dither).
        public static uint PackDither(V3 c, V3 u) => PackRawDither(c * Store, u);
        public static uint PackRawDither(V3 c, V3 u)
        {
            if (!float.IsFinite(c.X) || !float.IsFinite(c.Y) || !float.IsFinite(c.Z)) c = default;
            c = new V3(Math.Clamp(c.X, 0f, 65408f), Math.Clamp(c.Y, 0f, 65408f), Math.Clamp(c.Z, 0f, 65408f));
            float m = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
            if (m <= 0f) return 0u;
            int e = Math.Max(-16, (int)MathF.Floor(MathF.Log2(m))) + 16;
            float scale = MathF.Pow(2f, e - 24);
            if ((uint)MathF.Floor(m / scale + 0.5f) == 512u) { e += 1; scale *= 2f; }
            uint r = Math.Min((uint)MathF.Floor(c.X / scale + Math.Clamp(u.X, 0f, 1f)), 511u);
            uint g = Math.Min((uint)MathF.Floor(c.Y / scale + Math.Clamp(u.Y, 0f, 1f)), 511u);
            uint b = Math.Min((uint)MathF.Floor(c.Z / scale + Math.Clamp(u.Z, 0f, 1f)), 511u);
            return r | (g << 9) | (b << 18) | ((uint)e << 27);
        }
        public static V3 UnpackRaw(uint v)
        {
            float scale = MathF.Pow(2f, (int)(v >> 27) - 24);
            return new V3(v & 511u, (v >> 9) & 511u, (v >> 18) & 511u) * scale;
        }
    }

    // One window: block types (window-linear), palette (3 entries per type, rgb + flags), lights.
    internal sealed class Scene
    {
        public const int N = 128;
        public readonly ushort[] Types = new ushort[N * N * N];
        public readonly List<(V3 albedo, uint flags)[]> PaletteByType = new List<(V3, uint)[]>();
        public readonly List<float[]> Lights = new List<float[]>();
        public string Name;
        // 0.3.8 _PhxGiSky: sun ray sky factor = saturate((exitY + x) * y + z) if w > 0.5, else 1.
        public float[] Sky = { 0f, 0f, 0f, 0f };
        public float SkyFactor(I3 exit) => Sky[3] > 0.5f ? Math.Clamp((exit.Y + Sky[0]) * Sky[1] + Sky[2], 0f, 1f) : 1f;

        public Scene(string name)
        {
            Name = name;
            // Type 0 unknown, 1 air, 2 neutral grey rock (0.5), further types added by AddType.
            AddType(default, 0); AddType(default, 0);
            AddType(new V3(0.5f, 0.5f, 0.5f), 3);
        }
        public ushort AddType(V3 albedo, uint flags) { PaletteByType.Add(new[] { (albedo, flags), (albedo, flags), (albedo, flags) }); return (ushort)(PaletteByType.Count - 1); }
        public ushort AddType(V3 top, V3 side, V3 bottom, uint flags) { PaletteByType.Add(new[] { (top, flags), (side, flags), (bottom, flags) }); return (ushort)(PaletteByType.Count - 1); }
        public static int Linear(int x, int y, int z) => x + N * (y + N * z);
        public ushort Type(I3 c) => Types[Linear(c.X, c.Y, c.Z)];
        public void Fill(int x0, int y0, int z0, int x1, int y1, int z1, ushort t)
        {
            for (int z = z0; z <= z1; z++) for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) Types[Linear(x, y, z)] = t;
        }
        // Hollow box: walls of type 'wall' from (x0..x1) inclusive, air inside.
        public void Room(int x0, int y0, int z0, int x1, int y1, int z1, ushort wall)
        {
            Fill(x0, y0, z0, x1, y1, z1, wall);
            Fill(x0 + 1, y0 + 1, z0 + 1, x1 - 1, y1 - 1, z1 - 1, 1);
        }
        public float[] PaletteFloats()
        {
            var p = new float[PaletteByType.Count * 3 * 4];
            for (int t = 0; t < PaletteByType.Count; t++)
                for (int f = 0; f < 3; f++)
                {
                    var (a, fl) = PaletteByType[t][f];
                    int i = (t * 3 + f) * 4;
                    p[i] = a.X; p[i + 1] = a.Y; p[i + 2] = a.Z; p[i + 3] = fl;
                }
            return p;
        }
        public uint[] PackedTypes()
        {
            var u = new uint[Types.Length / 2];
            for (int i = 0; i < u.Length; i++) u[i] = Types[2 * i] | ((uint)Types[2 * i + 1] << 16);
            return u;
        }
    }

    internal sealed class Transport
    {
        public const int N = Scene.N;
        const float Pi = 3.14159265f;
        readonly Scene scene;
        public readonly uint[] Ed, Ei;
        public uint Frame;
        public int Rays = 8;
        public float MaxT = 32f, Alpha = 1f;
        public float StableAlpha { get; set; }   // GI Stability display alpha (_PhxGiTune.y, 0.3.13: PhxGiSmooth); 0 = off
        public float[] Spheres { get; set; } = new float[32]; // 0.3.12 _PhxGiChange (window cells, w radius)
        public int[] Wrap = { 0, 0, 0 };
        public bool History;
        public readonly List<(I3 air, int k)> Faces = new List<(I3, int)>();

        public Transport(Scene s)
        {
            scene = s;
            Ed = new uint[N * N * N * 6];
            Ei = new uint[N * N * N * 6];
            for (int z = 0; z < N; z++) for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                var a = new I3(x, y, z);
                if (!Air(a)) continue;
                for (int k = 0; k < 6; k++) if (Albedo(a, k).ok) Faces.Add((a, k));
            }
        }

        // ---- mirrors of the HLSL helpers ----
        public static bool InWindow(I3 c) => c.X >= 0 && c.Y >= 0 && c.Z >= 0 && c.X < N && c.Y < N && c.Z < N;
        uint Flags(ushort t) => t < scene.PaletteByType.Count ? scene.PaletteByType[t][0].flags : 0u;
        public bool Occluder(I3 w) => (Flags(scene.Type(w)) & 1u) != 0u;
        public bool Air(I3 w) { ushort t = scene.Type(w); return t != 0 && (Flags(t) & 1u) == 0u; }
        public static I3 Dir(int k) { int s = (k & 1) != 0 ? -1 : 1; return new I3(k < 2 ? s : 0, (k >> 1) == 1 ? s : 0, k >= 4 ? s : 0); }
        static int PaletteFaceK(int k) => k == 3 ? 0 : (k == 2 ? 2 : 1);
        public int Storage(I3 w) => ((w.X + Wrap[0]) & (N - 1)) + N * (((w.Y + Wrap[1]) & (N - 1)) + N * ((w.Z + Wrap[2]) & (N - 1)));
        public int FaceIndex(I3 air, int k) => Storage(air) * 6 + k;

        public (V3 albedo, bool ok) Albedo(I3 air, int k)
        {
            var solid = air + Dir(k);
            if (!InWindow(solid)) return (default, false);
            ushort t = scene.Type(solid);
            if (t >= scene.PaletteByType.Count) return (default, false);
            var (a, f) = scene.PaletteByType[t][PaletteFaceK(k)];
            bool ok = (f & 1u) != 0u && (f & 2u) != 0u;
            return ok ? (new V3(Math.Clamp(a.X, 0f, 1f), Math.Clamp(a.Y, 0f, 1f), Math.Clamp(a.Z, 0f, 1f)), true) : (default, false);
        }

        V3 Radiance(I3 air, int k, uint[] ei)
        {
            var (a, ok) = Albedo(air, k);
            if (!ok) return default;
            int i = FaceIndex(air, k);
            // PhxGiFaceRadiance: E_i of the hit face only with valid history (the window never shifts here).
            return a * (1f / Pi) * (Rgb9e5.Unpack(Ed[i]) + (History ? Rgb9e5.Unpack(ei[i]) : default));
        }

        public struct Walk { public int Kind; public I3 Prev; public int K; }

        public Walk March(V3 o, V3 dir, I3 cell, float maxT, I3 target, int maxSteps)
        {
            var r = new Walk { Kind = 0, Prev = cell, K = 0 };
            int sx = dir.X > 0 ? 1 : dir.X < 0 ? -1 : 0, sy = dir.Y > 0 ? 1 : dir.Y < 0 ? -1 : 0, sz = dir.Z > 0 ? 1 : dir.Z < 0 ? -1 : 0;
            float dx = MathF.Abs(dir.X) > 1e-7f ? 1f / MathF.Abs(dir.X) : 1e30f;
            float dy = MathF.Abs(dir.Y) > 1e-7f ? 1f / MathF.Abs(dir.Y) : 1e30f;
            float dz = MathF.Abs(dir.Z) > 1e-7f ? 1f / MathF.Abs(dir.Z) : 1e30f;
            float nx = sx > 0 ? (cell.X + 1f - o.X) * dx : sx < 0 ? (o.X - cell.X) * dx : 1e30f;
            float ny = sy > 0 ? (cell.Y + 1f - o.Y) * dy : sy < 0 ? (o.Y - cell.Y) * dy : 1e30f;
            float nz = sz > 0 ? (cell.Z + 1f - o.Z) * dz : sz < 0 ? (o.Z - cell.Z) * dz : 1e30f;
            for (int i = 0; i < maxSteps; i++)
            {
                float t; int k;
                if (nx <= ny && nx <= nz) { t = nx; nx += dx; cell.X += sx; k = sx > 0 ? 0 : 1; }
                else if (ny <= nz) { t = ny; ny += dy; cell.Y += sy; k = sy > 0 ? 2 : 3; }
                else { t = nz; nz += dz; cell.Z += sz; k = sz > 0 ? 4 : 5; }
                if (t >= maxT) { r.Kind = 0; return r; }
                if (cell == target) { r.Kind = 0; return r; }
                if (!InWindow(cell)) { r.Kind = 2; r.Prev = cell; return r; }
                ushort type = scene.Type(cell);
                if (type == 0) { r.Kind = 3; return r; }
                if ((Flags(type) & 1u) != 0u) { r.Kind = 1; r.K = k; return r; }
                r.Prev = cell;
            }
            r.Kind = 4;
            return r;
        }

        public static V3 FacePoint(I3 air, int k, float u, float v)
        {
            var d = Dir(k);
            float along = (d.X + d.Y + d.Z) > 0 ? 0.999f : 0.001f;
            var ad = new V3(Math.Abs(d.X), Math.Abs(d.Y), Math.Abs(d.Z));
            var tang = k < 2 ? new V3(0, u, v) : k < 4 ? new V3(u, 0, v) : new V3(u, v, 0);
            return new V3(air.X, air.Y, air.Z) + ad * along + tang * (new V3(1, 1, 1) - ad);
        }

        static float Saturate(float v) => Math.Clamp(v, 0f, 1f);

        public V3 LightAt(I3 air, int k, V3 p, float[] l, out bool tested, out bool shadowed)
        {
            tested = shadowed = false;
            var dk = Dir(k);
            var n = new V3(-dk.X, -dk.Y, -dk.Z);
            int type = (int)(l[3] + 0.5f);
            V3 L; float dist, atten;
            var target = new I3(-100000, -100000, -100000);
            if (type == 2) { L = new V3(l[0], l[1], l[2]); dist = 1e30f; atten = 1f; }
            else
            {
                var v = new V3(l[0], l[1], l[2]) - p;
                float d2 = MathF.Max(V3.Dot(v, v), 1e-8f);
                if (d2 >= l[7] * l[7]) return default;
                dist = MathF.Sqrt(d2);
                L = v * (1f / dist);
                float window = Saturate(l[14] - (d2 * l[13]) * (d2 * l[13]));
                float a = MathF.Min(1f / dist, 100f) * window;
                atten = a * a;
                if (type == 1)
                {
                    float s = Saturate(V3.Dot(L * -1f, new V3(l[8], l[9], l[10])) * l[11] + l[12]);
                    atten *= s * s;
                }
                atten *= type == 3 ? Saturate(V3.Dot(L * -1f, new V3(l[8], l[9], l[10]))) : 1f; // rectangle: one-sided
                target = new I3((int)MathF.Floor(l[0]), (int)MathF.Floor(l[1]), (int)MathF.Floor(l[2]));
            }
            float cosn = V3.Dot(n, L);
            if (cosn <= 0f || atten <= 0f) return default;
            tested = true;
            float vis = type == 2 ? SunVisibility(p, L, air) : (March(p, L, air, dist, target, 2 * N).Kind == 0 ? 1f : 0f);
            if (vis <= 0f) { shadowed = true; return default; }
            return new V3(l[4], l[5], l[6]) * (cosn * atten * vis);
        }

        // PhxGiSunVisibility: sky factor of the exit height if the ray leaves the window through air.
        public float SunVisibility(V3 o, V3 towardSun, I3 cell)
        {
            var w = March(o, towardSun, cell, 1e30f, new I3(-100000, -100000, -100000), 3 * N);
            return w.Kind == 2 ? scene.SkyFactor(w.Prev) : 0f;
        }

        // ---- 0.3.9 near-field injection (mirror of PhxGiLightNear / PhxGiLightFace) ----
        public const float NearBegin = 2f, NearEnd = 3f;
        public const int NearCells = 8;
        static float RectCorner(float x, float y, float h) => MathF.Atan(x * y / (h * MathF.Sqrt(x * x + y * y + h * h)));
        static float SmoothStep(float a, float b, float x) { float t = Saturate((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        static float Shape(float[] l, int type, V3 q)
        {
            var v = new V3(l[0], l[1], l[2]) - q;
            float d2 = MathF.Max(V3.Dot(v, v), 1e-8f);
            if (d2 >= l[7] * l[7]) return 0f;
            float window = Saturate(l[14] - (d2 * l[13]) * (d2 * l[13]));
            float w = window * window;
            if (type == 1)
            {
                float s = Saturate(V3.Dot(v * (-1f / MathF.Sqrt(d2)), new V3(l[8], l[9], l[10])) * l[11] + l[12]);
                w *= s * s;
            }
            return w;
        }

        // Mean irradiance over face (air, k) from punctual light l: I x sum(Omega x window2 x spot2 x vis) / 1 m2,
        // 8 x 8 cells uniform in the angle seen from the light, exact solid angles, one shadow ray per quadrant.
        public V3 LightNear(I3 air, int k, float[] l, out bool tested, out bool shadowed)
        {
            tested = shadowed = false;
            int type = (int)(l[3] + 0.5f);
            var dk = Dir(k);
            var n = new V3(-dk.X, -dk.Y, -dk.Z);
            var p0 = FacePoint(air, k, 0f, 0f);
            var ta = k < 2 ? new V3(0, 1, 0) : new V3(1, 0, 0);
            var tb = k < 4 ? new V3(0, 0, 1) : new V3(0, 1, 0);
            var lp = new V3(l[0], l[1], l[2]);
            var rel = lp - p0;
            float h = V3.Dot(rel, n);
            if (h <= 1e-4f) return default;
            float lu = V3.Dot(rel, ta), lv = V3.Dot(rel, tb);
            var target = new I3((int)MathF.Floor(l[0]), (int)MathF.Floor(l[1]), (int)MathF.Floor(l[2]));
            const int M = NearCells;
            float ax0 = MathF.Atan(-lu / h), ax1 = MathF.Atan((1f - lu) / h), ay0 = MathF.Atan(-lv / h), ay1 = MathF.Atan((1f - lv) / h);
            float da = (ax1 - ax0) / M, db = (ay1 - ay0) / M;
            var part = new float[4];
            for (int cell = 0; cell < M * M; cell++)
            {
                float ca = ax0 + da * (cell % M), cb = ay0 + db * (cell / M);
                float x0 = h * MathF.Tan(ca), x1 = h * MathF.Tan(ca + da), y0 = h * MathF.Tan(cb), y1 = h * MathF.Tan(cb + db);
                float omega = RectCorner(x1, y1, h) - RectCorner(x0, y1, h) - RectCorner(x1, y0, h) + RectCorner(x0, y0, h);
                float xa = h * MathF.Tan(ca + 0.25f * da), xb = h * MathF.Tan(ca + 0.75f * da), ya = h * MathF.Tan(cb + 0.25f * db), yb = h * MathF.Tan(cb + 0.75f * db);
                float shape = Shape(l, type, FacePoint(air, k, Saturate(lu + xa), Saturate(lv + ya))) + Shape(l, type, FacePoint(air, k, Saturate(lu + xb), Saturate(lv + ya)))
                            + Shape(l, type, FacePoint(air, k, Saturate(lu + xa), Saturate(lv + yb))) + Shape(l, type, FacePoint(air, k, Saturate(lu + xb), Saturate(lv + yb)));
                float u = Saturate(lu + h * MathF.Tan(ca + 0.5f * da)), w2 = Saturate(lv + h * MathF.Tan(cb + 0.5f * db));
                part[(u >= 0.5f ? 1 : 0) + (w2 >= 0.5f ? 2 : 0)] += MathF.Max(omega, 0f) * 0.25f * shape;
            }
            float lit = 0f, open = 0f;
            for (int q = 0; q < 4; q++)
            {
                if (!(part[q] > 0f)) continue;
                var pq = FacePoint(air, k, (q & 1) * 0.5f + 0.25f, (q >> 1) * 0.5f + 0.25f);
                var v = lp - pq;
                float dq = MathF.Max(MathF.Sqrt(V3.Dot(v, v)), 1e-4f);
                open += part[q];
                if (March(pq, v * (1f / dq), air, dq, target, 2 * N).Kind == 0) lit += part[q];
            }
            tested = open > 0f;
            shadowed = open > 0f && !(lit > 0f);
            return new V3(l[4], l[5], l[6]) * lit;
        }

        // E_d contribution of light l to face (air, k): near field blended into the centre value 2..3 m out.
        public V3 LightFace(I3 air, int k, float[] l, out bool tested, out bool shadowed)
        {
            var p = FacePoint(air, k, 0.5f, 0.5f);
            int type = (int)(l[3] + 0.5f);
            float wn = 0f;
            if (type <= 1)
            {
                var v = new V3(l[0], l[1], l[2]) - p;
                float dc = MathF.Sqrt(V3.Dot(v, v));
                wn = dc - 0.7072f >= l[7] ? 0f : 1f - SmoothStep(NearBegin, NearEnd, dc);
            }
            bool t0 = false, t1 = false;
            V3 e = default;
            if (wn < 1f) e += LightAt(air, k, p, l, out t0, out _) * (1f - wn);
            if (wn > 0f) e += LightNear(air, k, l, out t1, out _) * wn;
            tested = t0 || t1;
            shadowed = tested && !(e.Luma > 0f);
            return e;
        }

        public V3 DirectFace(I3 air, int k)
        {
            V3 e = default;
            foreach (var l in scene.Lights) e += LightFace(air, k, l, out _, out _);
            return e;
        }

        public static float Hash(uint qx, uint qy, uint qz, uint salt)
        {
            uint h = unchecked(qx * 73856093u ^ qy * 19349663u ^ qz * 83492791u ^ salt * 2654435761u);
            h ^= h >> 13; h = unchecked(h * 0x5bd1e995u); h ^= h >> 15;
            return (h & 0xFFFFu) / 65536f;
        }

        public V3 GatherFace(I3 air, int k, uint[] ei, out int hits)
        {
            hits = 0;
            var dk = Dir(k);
            var n = new V3(-dk.X, -dk.Y, -dk.Z);
            var up = MathF.Abs(n.Y) < 0.999f ? new V3(0, 1, 0) : new V3(1, 0, 0);
            var t = V3.Cross(up, n).Normalized();
            var b = V3.Cross(n, t);
            uint frame = Frame;
            uint ax = (uint)air.X, ay = (uint)air.Y, az = (uint)air.Z, uk = (uint)k;
            float rot = 6.2831853f * Hash(ax + uk * 7u, ay, az, frame);
            V3 sum = default;
            for (int r = 0; r < Rays; r++)
            {
                uint ur = (uint)r;
                float u = (r + Hash(ax, ay, az, frame * 31u + ur * 7u + uk)) / Rays;
                float rad = MathF.Sqrt(u);
                float phi = rot + 2.39996323f * r;
                var dir = (t * (rad * MathF.Cos(phi)) + b * (rad * MathF.Sin(phi)) + n * MathF.Sqrt(MathF.Max(1f - u, 0f))).Normalized();
                float jx = Hash(ax + ur, ay + uk, az + 1u, frame), jy = Hash(ax + uk, ay + ur, az + 2u, frame);
                var o = FacePoint(air, k, 0.02f + 0.96f * jx, 0.02f + 0.96f * jy);
                var w = March(o, dir, air, MaxT, new I3(-100000, -100000, -100000), 4 * N);
                if (w.Kind == 1) { hits++; sum += Radiance(w.Prev, w.K, ei); }
            }
            return Rays == 0 ? default : sum * (Pi / Rays);
        }

        // One GI frame: direct for every face, then a Jacobi gather from the previous E_i.
        public void Step()
        {
            foreach (var (a, k) in Faces) Ed[FaceIndex(a, k)] = Rgb9e5.Pack(DirectFace(a, k));
            // Jacobi: every gather reads the previous frame's E_i; results are written afterwards.
            var next = new uint[Faces.Count];
            System.Threading.Tasks.Parallel.For(0, Faces.Count, j =>
            {
                var (a, k) = Faces[j];
                int i = FaceIndex(a, k);
                var fresh = GatherFace(a, k, Ei, out _);
                var old = History ? Rgb9e5.Unpack(Ei[i]) : fresh;
                // 0.3.13: the 0.3.11 accumulation for every GI Stability setting (Stability is a display mean).
                next[j] = Rgb9e5.Pack(old + (fresh - old) * Alpha);
            });
            for (int j = 0; j < Faces.Count; j++) Ei[FaceIndex(Faces[j].air, Faces[j].k)] = next[j];
            History = true;
            Frame++;
        }

        // ---- mirrors of PhxGiNearChange / PhxGiSmooth (0.3.12; 0.3.13 local linear fit + display mean) ----
        public bool NearChange(I3 a)
        {
            for (int s = 0; s < 8; s++)
            {
                float dx = a.X + 0.5f - Spheres[s * 4], dy = a.Y + 0.5f - Spheres[s * 4 + 1], dz = a.Z + 0.5f - Spheres[s * 4 + 2], r = Spheres[s * 4 + 3];
                if (r > 0f && dx * dx + dy * dy + dz * dz < r * r) return true;
            }
            return false;
        }
        static uint Grow5(uint m) => (m | ((m << 1) & 0x1EF7BDEu) | ((m >> 1) & 0x0F7BDEFu) | (m << 5) | (m >> 5)) & 0x1FFFFFFu;
        // 0.3.13 mirror of PhxGiLocalLinear: intercept of the weighted least-squares plane, ridge 1e-4, clamped to the patch range.
        public static V3 LocalLinear(float s0, float su, float sv, float suu, float suv, float svv, V3 y0, V3 yu, V3 yv, V3 lo, V3 hi)
        {
            float ridge = 1e-4f * s0, uu = suu + ridge, vv = svv + ridge;
            float c00 = uu * vv - suv * suv, c01 = -(su * vv - suv * sv), c02 = su * suv - uu * sv;
            float det = s0 * c00 + su * c01 + sv * c02;
            V3 a = det > 1e-6f * s0 * s0 * s0 ? (y0 * c00 + yu * c01 + yv * c02) * (1f / det) : y0 * (1f / MathF.Max(s0, 1e-6f));
            return new V3(Math.Clamp(a.X, lo.X, hi.X), Math.Clamp(a.Y, lo.Y, hi.Y), Math.Clamp(a.Z, lo.Z, hi.Z));
        }
        // Softened field: per receiving face, the weighted local linear fit (0.3.13; 0.3.12: Gaussian mean) over the
        // 5 x 5 coplanar patch faces that receive and are 4-connected to it; 0 elsewhere (PhxGiSmooth).
        public uint[] Smooth(uint[] field, float sigma)
        {
            var o = new uint[field.Length];
            float s = MathF.Max(sigma, 0.05f), falloff = 0.5f / (s * s);
            System.Threading.Tasks.Parallel.For(0, Faces.Count, j =>
            {
                var (air, k) = Faces[j];
                var d = Dir(k);
                var ta = k < 2 ? new I3(0, 1, 0) : new I3(1, 0, 0);
                var tb = k < 4 ? new I3(0, 0, 1) : new I3(0, 1, 0);
                uint valid = 0u;
                for (int q = 0; q < 25; q++)
                {
                    var a = air + ta * (q % 5 - 2) + tb * (q / 5 - 2);
                    if (InWindow(a) && InWindow(a + d) && Air(a) && Albedo(a, k).ok) valid |= 1u << q;
                }
                uint reach = valid & (1u << 12);
                for (int it = 0; it < 8; it++) reach = Grow5(reach) & valid;
                float s0 = 0f, su = 0f, sv = 0f, suu = 0f, suv = 0f, svv = 0f;
                V3 y0 = default, yu = default, yv = default, lo = new V3(1e30f, 1e30f, 1e30f), hi = default;
                for (int q = 0; q < 25; q++)
                {
                    if ((reach & (1u << q)) == 0) continue;
                    int da = q % 5 - 2, db = q / 5 - 2;
                    float u = da, v = db;
                    float w = MathF.Exp(-(da * da + db * db) * falloff);
                    var e = Rgb9e5.Unpack(field[FaceIndex(air + ta * da + tb * db, k)]);
                    s0 += w; su += w * u; sv += w * v; suu += w * u * u; suv += w * u * v; svv += w * v * v;
                    y0 += e * w; yu += e * (w * u); yv += e * (w * v);
                    lo = new V3(MathF.Min(lo.X, e.X), MathF.Min(lo.Y, e.Y), MathF.Min(lo.Z, e.Z)); hi = new V3(MathF.Max(hi.X, e.X), MathF.Max(hi.Y, e.Y), MathF.Max(hi.Z, e.Z));
                }
                o[FaceIndex(air, k)] = Rgb9e5.Pack(LocalLinear(s0, su, sv, suu, suv, svv, y0, yu, yv, lo, hi));
            });
            return o;
        }
        // 0.3.13 mirror of the whole PhxGiSmooth: spatial fit (sigma > 0) or the face's own E_i, then the GI
        // Stability display mean into 'es' (in place) with alpha StableAlpha where esHistory holds and the
        // cell is outside the change spheres; dithered RGB9E5 with the kernel's hash.
        public void Display(uint[] es, float sigma, bool esHistory)
        {
            var shown = sigma > 0f ? Smooth(Ei, sigma) : Ei;
            float al = StableAlpha;
            System.Threading.Tasks.Parallel.For(0, Faces.Count, j =>
            {
                var (a, k) = Faces[j];
                int i = FaceIndex(a, k);
                var v = Rgb9e5.Unpack(shown[i]);
                bool temporal = al > 0f && al < 1f && esHistory && !NearChange(a);
                if (!temporal) { es[i] = Rgb9e5.Pack(v); return; }
                var m = Rgb9e5.Unpack(es[i]);
                float u = Hash((uint)a.X + (uint)k * 3u, (uint)a.Y + 5u, (uint)a.Z + 11u, Frame * 13u + 3u);
                static float Frac(float x) => x - MathF.Floor(x);
                es[i] = Rgb9e5.PackDither(m + (v - m) * al, new V3(Frac(u), Frac(u + 0.6180340f), Frac(u + 0.2360680f)));
            });
        }

        public V3 FaceEd(I3 a, int k) => Rgb9e5.Unpack(Ed[FaceIndex(a, k)]);
        public V3 FaceEi(I3 a, int k) => Rgb9e5.Unpack(Ei[FaceIndex(a, k)]);

        // Mirror of PhxGiFaceIrradiance (0.3.9): E_i at cell coordinate c on face (air, k), uniform cubic
        // B-spline over the 4 x 4 coplanar faces that exist, receive and are 4-connected to the pixel's face.
        public static float BSpline(float t, int i)
        {
            float s = 1f - t;
            return i == 0 ? s * s * s / 6f : i == 1 ? (3f * t * t * t - 6f * t * t + 4f) / 6f : i == 2 ? (-3f * t * t * t + 3f * t * t + 3f * t + 1f) / 6f : t * t * t / 6f;
        }
        static uint Grow4(uint m) => (m | ((m << 1) & 0xEEEEu) | ((m >> 1) & 0x7777u) | (m << 4) | (m >> 4)) & 0xFFFFu;
        public V3 PixelIrradiance(V3 c, I3 air, int k, out float wsum) => PixelIrradiance(c, air, k, Ei, out wsum);
        public V3 PixelIrradiance(V3 c, I3 air, int k, uint[] field, out float wsum)
        {
            var d = Dir(k);
            var ta = k < 2 ? new I3(0, 1, 0) : new I3(1, 0, 0);
            var tb = k < 4 ? new I3(0, 0, 1) : new I3(0, 1, 0);
            var rel = c - new V3(air.X + 0.5f, air.Y + 0.5f, air.Z + 0.5f);
            float fa = Math.Clamp(V3.Dot(rel, new V3(ta.X, ta.Y, ta.Z)), -0.5f, 0.5f), fb = Math.Clamp(V3.Dot(rel, new V3(tb.X, tb.Y, tb.Z)), -0.5f, 0.5f);
            int ba = fa >= 0 ? 0 : -1, bb = fb >= 0 ? 0 : -1;
            float ua = fa - ba, ub = fb - bb;
            uint valid = 0u;
            for (int j = 0; j < 16; j++)
            {
                var a = air + ta * (ba - 1 + (j & 3)) + tb * (bb - 1 + (j >> 2));
                if (InWindow(a) && InWindow(a + d) && Air(a) && Albedo(a, k).ok) valid |= 1u << j;
            }
            uint reach = valid & (1u << ((1 - bb) * 4 + (1 - ba)));
            for (int it = 0; it < 6; it++) reach = Grow4(reach) & valid;
            V3 sum = default; wsum = 0f;
            for (int q = 0; q < 16; q++)
            {
                if ((reach & (1u << q)) == 0) continue;
                var a = air + ta * (ba - 1 + (q & 3)) + tb * (bb - 1 + (q >> 2));
                float w = BSpline(ua, q & 3) * BSpline(ub, q >> 2);
                sum += Rgb9e5.Unpack(field[FaceIndex(a, k)]) * w;
                wsum += w;
            }
            return wsum > 1e-6f ? sum * (1f / wsum) : default;
        }
    }
}
