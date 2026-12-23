using System;
using System.Collections.Generic;
using C = InferSSD.PhoenixUltraGI.Shaders.PhoenixShaderContract;

namespace PhoenixUltraGI
{
    // 0.3.12 GI Stability change spheres (_PhxGiChange, PhoenixGI.hlsl PhxGiNearChange), without any Unity
    // dependency (the offline acceptance tests use the same rules). Every used light is compared, by its
    // instance id and in world coordinates, with its state at its last recorded change. A light that
    // appears, disappears, moves GiChangeMove or more, or changes colour, intensity, range, cone or
    // direction by GiChangeColour / 1 degree or more opens a sphere of its range + the trace distance + 1
    // cell (old and new place) for GiStableBoostSeconds: the faces inside accumulate at the 0.3.11 rate.
    // A directional light (the sun, tolerances GiChangeSunColour / 5 degrees) and block edits open a sphere
    // over the whole window. Drifts are measured against the last recorded state, so a slow drift triggers
    // once per tolerance step, not every frame.
    internal sealed class GiChangeTracker
    {
        struct Light { public float[] World; public bool Seen; }
        readonly Dictionary<int, Light> lights = new Dictionary<int, Light>();
        readonly List<(float x, float y, float z, float r, double until)> spheres = new List<(float, float, float, float, double)>();
        readonly List<int> gone = new List<int>();
        internal int Changes, Appeared, Removed, Global, Overflows;

        internal static bool Directional(float[] l) => (int)(l[3] + 0.5f) == GiLightMath.Directional;

        // lights: this frame's used lights (GiLightMath.Pack layout, window-local positions) with their ids;
        // origin: world position of window cell (0, 0, 0); reach: trace distance in cells.
        internal void Update(double now, IReadOnlyList<(int id, float[] packed)> used, float ox, float oy, float oz, float reach)
        {
            spheres.RemoveAll(s => s.until <= now);
            gone.Clear();
            foreach (var id in lights.Keys) gone.Add(id);
            foreach (var id in gone) { var l = lights[id]; l.Seen = false; lights[id] = l; }
            foreach (var (id, packed) in used)
            {
                var w = (float[])packed.Clone();
                if (!Directional(w)) { w[0] += ox; w[1] += oy; w[2] += oz; }
                if (!lights.TryGetValue(id, out var l)) { Open(w, now, reach); Appeared++; lights[id] = new Light { World = w, Seen = true }; continue; }
                if (Differs(l.World, w)) { Open(l.World, now, reach); Open(w, now, reach); Changes++; l.World = w; }
                l.Seen = true;
                lights[id] = l;
            }
            gone.Clear();
            foreach (var kv in lights) if (!kv.Value.Seen) gone.Add(kv.Key);
            foreach (var id in gone) { Open(lights[id].World, now, reach); lights.Remove(id); Removed++; }
        }

        // Blocks were placed or removed in the window: one sphere over the whole window.
        internal void Geometry(double now) { Add((0f, 0f, 0f, C.GiChangeGlobal), now + C.GiStableBoostSeconds); Global++; }

        // A sphere inside an active one only renews that one (a flickering light keeps one sphere); more than
        // 64 at once become one whole-window sphere, so Fill's merge stays small.
        void Open(float[] w, double now, float reach)
        {
            double until = now + C.GiStableBoostSeconds;
            if (Directional(w)) { Add((0f, 0f, 0f, C.GiChangeGlobal), until); Global++; return; }
            Add((w[0], w[1], w[2], Math.Max(0f, w[7]) + Math.Max(0f, reach) + 1f), until);
        }
        void Add((float x, float y, float z, float r) s, double until)
        {
            for (int i = 0; i < spheres.Count; i++)
            {
                var o = spheres[i];
                float dx = s.x - o.x, dy = s.y - o.y, dz = s.z - o.z;
                bool inside = o.r >= C.GiChangeGlobal || (float)Math.Sqrt(dx * dx + dy * dy + dz * dz) + s.r <= o.r * 1.0001f;
                // A whole-window sphere is renewed only by another whole-window change.
                if (inside && (o.r < C.GiChangeGlobal || s.r >= C.GiChangeGlobal)) { spheres[i] = (o.x, o.y, o.z, o.r, Math.Max(o.until, until)); return; }
            }
            spheres.Add((s.x, s.y, s.z, s.r, until));
            if (spheres.Count > 64) { spheres.Clear(); spheres.Add((0f, 0f, 0f, C.GiChangeGlobal, until)); Overflows++; }
        }

        internal static bool Differs(float[] a, float[] b)
        {
            if ((int)(a[3] + 0.5f) != (int)(b[3] + 0.5f)) return true;
            if (!Directional(a))
            {
                float dx = a[0] - b[0], dy = a[1] - b[1], dz = a[2] - b[2];
                if (dx * dx + dy * dy + dz * dz >= C.GiChangeMove * C.GiChangeMove) return true;
            }
            bool sun = Directional(a);
            float colour = sun ? C.GiChangeSunColour : C.GiChangeColour, angle = sun ? C.GiChangeSunAngleCos : C.GiChangeAngleCos;
            float peak = Math.Max(Math.Max(Math.Max(a[4], a[5]), a[6]), Math.Max(Math.Max(b[4], b[5]), b[6]));
            for (int c = 4; c < 7; c++) if (Math.Abs(a[c] - b[c]) > colour * Math.Max(peak, 1e-6f)) return true;
            float dot = a[8] * b[8] + a[9] * b[9] + a[10] * b[10];
            float la = a[8] * a[8] + a[9] * a[9] + a[10] * a[10], lb = b[8] * b[8] + b[9] * b[9] + b[10] * b[10];
            if (la > 1e-12f && lb > 1e-12f && dot < angle * (float)Math.Sqrt(la * lb)) return true;
            foreach (int i in new[] { 7, 11, 12, 13, 14 })
                if (Math.Abs(a[i] - b[i]) > C.GiChangeColour * Math.Max(Math.Max(Math.Abs(a[i]), Math.Abs(b[i])), 1e-3f)) return true;
            return false;
        }

        // The active spheres in window coordinates of origin, x y z r per sphere, unused entries 0. More than
        // GiChangeSpheres at once are merged pairwise (smallest bounding sphere first): a light carried along a
        // path becomes one sphere around the path. Any whole-window sphere gives one sphere over the window.
        readonly List<(float x, float y, float z, float r)> work = new List<(float, float, float, float)>();
        internal int Fill(float[] dst, float ox, float oy, float oz)
        {
            Array.Clear(dst, 0, dst.Length);
            work.Clear();
            foreach (var s in spheres)
            {
                if (s.r >= C.GiChangeGlobal) { dst[3] = C.GiChangeGlobal; return 1; }
                work.Add((s.x - ox, s.y - oy, s.z - oz, s.r));
            }
            if (work.Count > C.GiChangeSpheres) Overflows++;
            while (work.Count > C.GiChangeSpheres)
            {
                int bi = 0, bj = 1; float best = float.MaxValue; (float x, float y, float z, float r) bs = default;
                for (int i = 0; i < work.Count; i++)
                    for (int j = i + 1; j < work.Count; j++)
                    {
                        var m = Merge(work[i], work[j]);
                        if (m.r < best) { best = m.r; bi = i; bj = j; bs = m; }
                    }
                work[bi] = bs; work.RemoveAt(bj);
            }
            for (int i = 0; i < work.Count; i++) { dst[i * 4] = work[i].x; dst[i * 4 + 1] = work[i].y; dst[i * 4 + 2] = work[i].z; dst[i * 4 + 3] = work[i].r; }
            return work.Count;
        }

        // Smallest sphere containing both.
        internal static (float x, float y, float z, float r) Merge((float x, float y, float z, float r) a, (float x, float y, float z, float r) b)
        {
            float dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z, d = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (d + b.r <= a.r) return a;
            if (d + a.r <= b.r) return b;
            float r = 0.5f * (d + a.r + b.r), t = (r - a.r) / d;
            return (a.x + dx * t, a.y + dy * t, a.z + dz * t, r);
        }

        internal int Active => spheres.Count;
        internal string Describe() => FormattableString.Invariant($"changes={Changes} appeared={Appeared} removed={Removed} global={Global} overflows={Overflows} active={spheres.Count}");
    }
}
