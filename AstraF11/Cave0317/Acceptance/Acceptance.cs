using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using PhoenixUltraGI;
using PhoenixUltraGI.Reference;
using C = InferSSD.PhoenixUltraGI.Shaders.PhoenixShaderContract;

// Phoenix Ultra GI 0.3.8 practical acceptance scenes (offline, 2026-12-23).
// Every face value comes from the production PhxGiClear / PhxGiDirect / PhxGiGather kernels
// (FXC cs_5_0 /O3 DXBC of Cave038/PhoenixUltraGI) run on this machine's GPU by GpuHarness.exe
// with the production gather settings. The CPU only builds the scenes, checks the numbers and
// renders the GPU face caches into four panels per scene (same exposure in all four):
//   top left  DIRECT     rho * E_direct(pixel) / pi   (CPU mirror of PhxGiLightAt at the pixel)
//   top right INCIDENT   E_i(pixel) / pi              (GPU E_i, CPU mirror of PhxGiFaceIrradiance)
//   bottom l. REFLECTED  rho * E_i(pixel) / pi        (what GI adds)
//   bottom r. FINAL      DIRECT + REFLECTED
// This is not the HDRP composite: the panels show transport, not HDRP shading or tonemapping.
//   Acceptance <GpuHarness.exe> <dxbcDir> <workDir> <outDir>
static class Acceptance
{
    static readonly List<string> log = new List<string>();
    static int pass, fail;
    static string exe, dxbc, work, outDir, dxbcOld, dxbc039, dxbc0311, dxbc0312;
    const float Pi = 3.14159265f;
    const int Frames = 300, Rays = 8;
    static readonly float Alpha = 1f - MathF.Exp(-(1f / 60f) / C.GiGatherTau);

    static void Line(string s) { Console.WriteLine(s); log.Add(s); }
    static void Check(bool ok, string name, string detail = "")
    {
        if (ok) pass++; else fail++;
        Line((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? "  " + detail : ""));
    }
    static string F(double v) => v.ToString("G4", System.Globalization.CultureInfo.InvariantCulture);
    static float Rel(float a, float b) => MathF.Abs(a - b) / MathF.Max(MathF.Abs(b), 1e-12f);

    static float[] Point(float x, float y, float z, float i, float range) =>
        GiLightMath.Pack(GiLightMath.Point, x, y, z, i, i, i, range, 0, 0, 1, 0, 0, true);
    static float[] Sun(float fx, float fy, float fz, float lux) =>
        GiLightMath.Pack(GiLightMath.Directional, 0, 0, 0, lux, lux, lux, 0, fx, fy, fz, 0, 0, true);

    static int Main(string[] args)
    {
        if (args.Length < 4 || args.Length > 8) { Console.WriteLine("Acceptance <GpuHarness.exe> <dxbcDir> <workDir> <outDir> [<0.3.8 dxbcDir> [<0.3.9 dxbcDir> [<0.3.11 dxbcDir> [<0.3.12 dxbcDir>]]]]"); return 2; }
        (exe, dxbc, work, outDir) = (args[0], args[1], args[2], args[3]);
        dxbcOld = args.Length >= 5 ? args[4] : null;
        dxbc039 = args.Length >= 6 ? args[5] : null;
        dxbc0311 = args.Length >= 7 ? args[6] : null;
        dxbc0312 = args.Length == 8 ? args[7] : null;
        Directory.CreateDirectory(work); Directory.CreateDirectory(outDir);
        Line("Phoenix Ultra GI 0.3.13 acceptance scenes " + DateTime.UtcNow.ToString("o"));
        Line($"production gather: {Rays} rays, max 32 cells, alpha {F(Alpha)} (60 fps, tau {F(C.GiGatherTau)} s), {Frames} frames, GiStoreScale {F(C.GiStoreScale)}");
        Line("panels: top left DIRECT rho E_d/pi | top right INCIDENT E_i/pi | bottom left REFLECTED rho E_i/pi | bottom right FINAL; one exposure per scene");
        // PHX_ACCEPTANCE_ONLY=<section number> runs one section (diagnosis only; evidence runs use all).
        string only = Environment.GetEnvironmentVariable("PHX_ACCEPTANCE_ONLY");
        var sections = new Action[] { BaseWalls, WhiteLight, SandSnow, CaveRock, Doorway, Overhang, EnclosedDark,
            IntensityChain, DoorwaySun, RobotLight, RaySweep, VoxelScale, ResolutionSweep, SoftnessStability, Falloff, FalloffScreen, LateralProfile };
        for (int si = 0; si < sections.Length; si++) if (string.IsNullOrEmpty(only) || only == (si + 1).ToString()) sections[si]();
        if (!string.IsNullOrEmpty(only)) Line("PARTIAL RUN: only section " + only);
        Line($"TOTAL pass={pass} fail={fail}");
        File.WriteAllLines(Path.Combine(outDir, "acceptance.txt"), log);
        return fail == 0 ? 0 : 1;
    }

    static Transport Run(Scene s)
    {
        var t = new Transport(s) { Rays = Rays, Alpha = Alpha };
        var g = GpuHarness.Run(exe, dxbc, work, s, Rays, 32f, Alpha, Frames, out string info);
        Line($"gpu {s.Name}: {info}");
        if (g == null) { Check(false, "GPU run " + s.Name); return null; }
        Array.Copy(g.Ed, t.Ed, t.Ed.Length);
        Array.Copy(g.Ei, t.Ei, t.Ei.Length);
        return t;
    }

    // Closed enclosure of one albedo: total indirect = rho / (1 - rho) x total direct (all faces have
    // area 1). Holds per channel for every shape as long as every gather ray hits inside 32 cells.
    static void Energy(Transport t, Func<I3, bool> inside, V3 rho, string what)
    {
        double[] d = new double[3], i = new double[3];
        foreach (var (a, k) in t.Faces.Where(f => inside(f.air)))
        {
            var ed = t.FaceEd(a, k); var ei = t.FaceEi(a, k);
            for (int c = 0; c < 3; c++) { d[c] += ed[c]; i[c] += ei[c]; }
        }
        for (int c = 0; c < 3; c++)
        {
            double expect = rho[c] / (1 - rho[c]), got = i[c] / d[c];
            Check(Math.Abs(got / expect - 1) < 0.05, $"{what}: energy {"RGB"[c]} sum E_i / sum E_d = rho/(1-rho) within 5 %", $"{F(got)} vs {F(expect)}");
        }
    }

    // ---- 1. bright base walls, white light ------------------------------------------------------------
    static void BaseWalls()
    {
        Line("--- 1. bright base walls (rho 0.80 / 0.78 / 0.74) under a white point light, closed room");
        var s = new Scene("base_walls");
        var rho = new V3(0.80f, 0.78f, 0.74f);
        ushort wall = s.AddType(rho, 3);
        s.Room(50, 40, 50, 66, 56, 66, wall);
        s.Fill(56, 41, 56, 60, 44, 60, wall); // a block of furniture
        s.Lights.Add(Point(58.5f, 54.5f, 58.5f, 200f, 40f));
        var t = Run(s); if (t == null) return;
        Energy(t, a => a.X > 50 && a.X < 66 && a.Y > 40 && a.Y < 56 && a.Z > 50 && a.Z < 66, rho, "base walls");
        var floorBack = new I3(52, 41, 64);
        Line($"  floor corner: E_d {F(t.FaceEd(floorBack, 3).Luma)} lux, E_i {F(t.FaceEi(floorBack, 3).Luma)} lux (a bright room: GI exceeds direct in the corners)");
        Render(t, s, "base_walls", new V3(51.5f, 49f, 51.5f), new V3(62f, 45f, 63f));
    }

    // ---- 2. white light on white walls: colour neutrality ---------------------------------------------
    static void WhiteLight()
    {
        Line("--- 2. white artificial light on neutral walls (rho 0.80): no colour shift, energy 4.0");
        var s = new Scene("white_light");
        var rho = new V3(0.8f, 0.8f, 0.8f);
        ushort wall = s.AddType(rho, 3);
        s.Room(50, 40, 50, 66, 52, 66, wall);
        s.Lights.Add(Point(53.5f, 50.5f, 53.5f, 150f, 40f));
        var t = Run(s); if (t == null) return;
        var room = t.Faces.Where(f => f.air.X > 50 && f.air.X < 66 && f.air.Y > 40 && f.air.Y < 52 && f.air.Z > 50 && f.air.Z < 66).ToList();
        int tinted = room.Count(f => { var e = t.FaceEi(f.air, f.k); var d = t.FaceEd(f.air, f.k); return e.X != e.Y || e.Y != e.Z || d.X != d.Y || d.Y != d.Z; });
        Check(tinted == 0, $"all {room.Count} faces: E_d and E_i exactly R = G = B");
        Energy(t, a => a.X > 50 && a.X < 66 && a.Y > 40 && a.Y < 52 && a.Z > 50 && a.Z < 66, rho, "white room");
        Render(t, s, "white_light", new V3(64.5f, 46f, 64.5f), new V3(52f, 44f, 52f));
    }

    // ---- 3. sand and snow under the sun: bounce colour on a white wall --------------------------------
    static void SandSnow()
    {
        Line("--- 3. sand (0.45 0.40 0.30) and snow (0.85 0.85 0.88) under a 1e5 lux sun, white wall (0.80) beside them");
        var s = new Scene("sand_snow");
        var sandRho = new V3(0.45f, 0.40f, 0.30f); var snowRho = new V3(0.85f, 0.85f, 0.88f);
        ushort sand = s.AddType(sandRho, 3), snow = s.AddType(snowRho, 3), white = s.AddType(new V3(0.8f, 0.8f, 0.8f), 3);
        s.Fill(0, 0, 0, 127, 40, 127, 2);
        s.Fill(0, 40, 0, 63, 40, 127, sand);
        s.Fill(64, 40, 0, 127, 40, 127, snow);
        s.Fill(0, 41, 0, 127, 127, 127, 1);
        s.Fill(10, 41, 64, 117, 56, 64, white);  // wall, its +z face towards the sun
        s.Sky = new[] { 0f, 1f / 16f, 2f, 1f };
        s.Lights.Add(Sun(0f, -0.8f, -0.6f, 1.0e5f)); // the sun stands in the +z sky
        var t = Run(s); if (t == null) return;
        V3 Mean(int x0, int x1) { V3 m = default; int n = 0; for (int x = x0; x <= x1; x++) for (int y = 42; y <= 50; y++) { m += t.FaceEi(new I3(x, y, 65), 5); n++; } return m * (1f / n); }
        var overSand = Mean(20, 44); var overSnow = Mean(84, 108);
        float ratio = overSnow.Luma / overSand.Luma;
        Line($"  wall E_i over sand {overSand} lux, over snow {overSnow} lux, E_d {F(t.FaceEd(new I3(30, 45, 65), 5).X)} lux");
        Check(ratio > 1.5f && ratio < 2.6f, "wall indirect over snow / over sand follows the ground albedo (0.85 / ~0.40)", F(ratio));
        Check(overSand.X / overSand.Z > 1.25f && Math.Abs(overSnow.X / overSnow.Z - 1f) < 0.1f, "bounce colour: warm over sand, neutral over snow",
            $"R/B sand {F(overSand.X / overSand.Z)}, snow {F(overSnow.X / overSnow.Z)}");
        var shade = new I3(30, 41, 60); // ground on the shadow side of the wall
        Check(t.FaceEd(shade, 3).X == 0f && t.FaceEi(shade, 3).X > 0f, "ground in the wall's shadow: no direct sun, lit indirectly", F(t.FaceEi(shade, 3).Luma) + " lux");
        Render(t, s, "sand_snow", new V3(64.5f, 52f, 96.5f), new V3(64f, 46f, 64f));
    }

    // ---- 4. dark cave rock -------------------------------------------------------------------------
    static void CaveRock()
    {
        Line("--- 4. dark cave rock (0.045 0.040 0.035, the Phoenix palette range) under a white light, closed cave");
        var s = new Scene("cave_rock");
        var rho = new V3(0.045f, 0.040f, 0.035f);
        ushort rock = s.AddType(rho, 3);
        s.Room(48, 40, 48, 66, 54, 66, rock);
        s.Fill(53, 41, 55, 54, 53, 56, rock); // pillar
        s.Fill(60, 41, 50, 65, 43, 53, rock); // ledge
        s.Lights.Add(Point(57.5f, 51.5f, 57.5f, 200f, 40f));
        var t = Run(s); if (t == null) return;
        Energy(t, a => a.X > 48 && a.X < 66 && a.Y > 40 && a.Y < 54 && a.Z > 48 && a.Z < 66, rho, "cave rock");
        Line("  physical consequence: on rock of albedo 0.04 the indirect light is ~4 % of the direct light; GI cannot be bright here without breaking energy conservation");
        Render(t, s, "cave_rock", new V3(49.5f, 46f, 49.5f), new V3(60f, 44f, 62f));
    }

    // ---- 5. open doorway with a sunlit exterior -------------------------------------------------------
    static void Doorway()
    {
        Line("--- 5. open doorway with a sunlit exterior (1e5 lux), camera inside the building");
        var s = new Scene("doorway");
        ushort ground = s.AddType(new V3(0.45f, 0.40f, 0.30f), 3), wall = s.AddType(new V3(0.75f, 0.74f, 0.72f), 3);
        s.Fill(0, 0, 0, 127, 40, 127, ground);
        s.Fill(0, 41, 0, 127, 127, 127, 1);
        s.Room(40, 40, 40, 60, 50, 60, wall);
        s.Fill(48, 41, 40, 52, 46, 40, 1);       // doorway 5 x 6 in the -z wall
        s.Room(80, 40, 80, 90, 48, 90, wall);    // sealed room in the same sunlight
        s.Sky = new[] { 0f, 1f / 16f, 2f, 1f };
        s.Lights.Add(Sun(0f, -0.6f, 0.8f, 1.0e5f));
        var t = Run(s); if (t == null) return;
        var patch = new I3(50, 41, 43); var back = new I3(50, 41, 57); var ceil = new I3(50, 49, 50);
        Check(Rel(t.FaceEd(patch, 3).X, 6.0e4f) < 0.003f, "floor inside the doorway: direct sun 1e5 x cos = 6e4 lux", F(t.FaceEd(patch, 3).X));
        Check(t.FaceEd(back, 3).X == 0f && t.FaceEi(back, 3).X > 0f, "back of the room: no direct sun, indirect from the sunlit patch", F(t.FaceEi(back, 3).Luma) + " lux");
        Check(t.FaceEd(ceil, 2).X == 0f && t.FaceEi(ceil, 2).X > 0f, "ceiling: shadowed by the roof, lit by the bounce", F(t.FaceEi(ceil, 2).Luma) + " lux");
        int sealedLit = t.Faces.Count(f => f.air.X > 80 && f.air.X < 90 && f.air.Z > 80 && f.air.Z < 90 && f.air.Y > 40 && f.air.Y < 48 &&
            (t.FaceEd(f.air, f.k).Luma > 0 || t.FaceEi(f.air, f.k).Luma > 0));
        Check(sealedLit == 0, "sealed room in the same sunlight: exactly 0");
        Line("  in the game a player room sets the native sun to 0; 0.3.8 transports the unsuppressed sun through the voxels,");
        Line("  so DIRECT here is the share the composite restores (sunMissing x sun factor of the trace), FINAL what the player should see");
        Render(t, s, "doorway", new V3(50.5f, 45f, 58.5f), new V3(50.5f, 43f, 40f));
    }

    // ---- 6. terrain overhang ---------------------------------------------------------------------------
    static void Overhang()
    {
        Line("--- 6. terrain overhang (rock 0.30, 4 blocks high, 14 deep) under a 1e5 lux sun");
        var s = new Scene("overhang");
        ushort rock = s.AddType(new V3(0.32f, 0.30f, 0.28f), 3);
        s.Fill(0, 0, 0, 127, 40, 127, rock);
        s.Fill(0, 41, 0, 127, 127, 127, 1);
        s.Fill(20, 45, 50, 108, 60, 64, rock);   // overhanging cliff, open towards -z
        s.Fill(20, 41, 64, 108, 44, 64, rock);   // cliff back wall
        s.Sky = new[] { 0f, 1f / 16f, 2f, 1f };
        s.Lights.Add(Sun(0f, -0.9f, 0.43f, 1.0e5f)); // sun in the -z sky, high
        var t = Run(s); if (t == null) return;
        var open = new I3(64, 41, 40); var deep = new I3(64, 41, 62); var edge = new I3(64, 41, 51);
        float eOpen = t.FaceEd(open, 3).X;
        Line($"  open ground E_d {F(eOpen)} lux; under the edge E_d {F(t.FaceEd(edge, 3).X)}, E_i {F(t.FaceEi(edge, 3).Luma)}; deep E_d {F(t.FaceEd(deep, 3).X)}, E_i {F(t.FaceEi(deep, 3).Luma)}");
        Check(t.FaceEd(deep, 3).X == 0f && t.FaceEi(deep, 3).Luma > 0f && t.FaceEi(deep, 3).Luma < 0.3f * eOpen,
            "deep under the overhang: no direct sun, indirect a finite fraction (< rho) of the open sun");
        Check(t.FaceEi(edge, 3).Luma > t.FaceEi(deep, 3).Luma, "indirect light falls off from the edge to the back (no step at the shadow line)");
        Render(t, s, "overhang", new V3(64.5f, 43.5f, 62.5f), new V3(64f, 42f, 40f));
    }

    // ---- 7. completely enclosed dark room ----------------------------------------------------------------
    static void EnclosedDark()
    {
        Line("--- 7. completely enclosed room beside sunlit ground (1e5 lux), no light inside");
        var s = new Scene("enclosed_dark");
        ushort wall = s.AddType(new V3(0.75f, 0.75f, 0.75f), 3);
        s.Fill(0, 0, 0, 127, 40, 127, 2);
        s.Fill(0, 41, 0, 127, 127, 127, 1);
        s.Room(50, 40, 50, 66, 50, 66, wall);
        s.Sky = new[] { 0f, 1f / 16f, 2f, 1f };
        s.Lights.Add(Sun(0.3f, -0.8f, 0.5f, 1.0e5f));
        var t = Run(s); if (t == null) return;
        var room = t.Faces.Where(f => f.air.X > 50 && f.air.X < 66 && f.air.Y > 40 && f.air.Y < 50 && f.air.Z > 50 && f.air.Z < 66).ToList();
        int lit = room.Count(f => t.FaceEd(f.air, f.k).Luma > 0 || t.FaceEi(f.air, f.k).Luma > 0);
        Check(room.Count > 0 && lit == 0, $"all {room.Count} interior faces exactly 0 (no leak through walls)");
        var stats = Render(t, s, "enclosed_dark", new V3(51.5f, 45f, 51.5f), new V3(64f, 43f, 64f), fixedExposure: 1f);
        Check(stats.final == 0f && stats.incident == 0f, "rendered panels: every pixel exactly 0");
    }

    // ---- 0.3.9 screen stage: the production trace, composite (pass 4 / 5) and compare on the GPU ----------
    const int SW = 480, SH = 300;
    sealed class Cam { public Screen S; public bool[] Hit; public V3[] Albedo; public I3[] Air; public int[] K; public V3[] Pos; }

    static uint EncodeNormal(V3 n)
    {
        float s = MathF.Abs(n.X) + MathF.Abs(n.Y) + MathF.Abs(n.Z);
        float ox = n.X / s, oy = n.Y / s;
        if (n.Z < 0f) { float tx = (1f - MathF.Abs(oy)) * (ox >= 0f ? 1f : -1f), ty = (1f - MathF.Abs(ox)) * (oy >= 0f ? 1f : -1f); ox = tx; oy = ty; }
        uint vx = (uint)MathF.Round((ox * 0.5f + 0.5f) * 4095f), vy = (uint)MathF.Round((oy * 0.5f + 0.5f) * 4095f);
        return (vx & 255u) | ((vy & 255u) << 8) | (((vx >> 8) | ((vy >> 8) << 4)) << 16) | (255u << 24);
    }

    static double[] Invert(double[] a)
    {
        var m = new double[4, 8];
        for (int r = 0; r < 4; r++) { for (int c = 0; c < 4; c++) m[r, c] = a[r * 4 + c]; m[r, 4 + r] = 1; }
        for (int c = 0; c < 4; c++)
        {
            int piv = c; for (int r = c + 1; r < 4; r++) if (Math.Abs(m[r, c]) > Math.Abs(m[piv, c])) piv = r;
            for (int k = 0; k < 8; k++) (m[c, k], m[piv, k]) = (m[piv, k], m[c, k]);
            double d = m[c, c]; for (int k = 0; k < 8; k++) m[c, k] /= d;
            for (int r = 0; r < 4; r++) if (r != c) { double f = m[r, c]; for (int k = 0; k < 8; k++) m[r, k] -= f * m[c, k]; }
        }
        var o = new double[16]; for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) o[r * 4 + c] = m[r, 4 + c];
        return o;
    }

    // Camera G-buffer of the scene as HDRP would hand it to the GI pass: reversed-Z depth (near / view z),
    // octahedral 12x2 normal buffer, GBuffer0 albedo, and a native colour = albedo x direct irradiance / pi x
    // exposure (point-evaluated, like HDRP's per-pixel lighting), all in pre-exposed units.
    static Cam Camera(Transport t, Scene s, V3 eye, V3 target, float exposure, int SW = SW, int SH = SH)
    {
        var f = (target - eye).Normalized(); var r = V3.Cross(f, new V3(0, 1, 0)).Normalized(); var u = V3.Cross(r, f);
        float tanH = MathF.Tan(37.5f * Pi / 180f), aspect = (float)SW / SH, near = 0.05f;
        var sc = new Screen { W = SW, H = SH, AlbedoMode = 1u };
        var c = new Cam { S = sc, Hit = new bool[SW * SH], Albedo = new V3[SW * SH], Air = new I3[SW * SH], K = new int[SW * SH], Pos = new V3[SW * SH] };
        sc.Depth = new float[SW * SH]; sc.Normal = new uint[SW * SH]; sc.Base = new float[SW * SH * 4]; sc.Colour = new float[SW * SH * 4];
        sc.Camera = new[] { eye.X, eye.Y, eye.Z, 0f }; sc.Exposure = new[] { exposure, 0f, 0f, 0f };
        int rw = Math.Max(1, SW / 8), rh = Math.Max(1, SH / 8);
        sc.Roi = new[] { (uint)((SW - rw) / 2), (uint)((SH - rh) / 2), (uint)rw, (uint)rh };
        double sx = 1.0 / (tanH * aspect), sy = 1.0 / tanH;
        var m = new double[] { sx * r.X, sx * r.Y, sx * r.Z, -sx * V3.Dot(r, eye), sy * u.X, sy * u.Y, sy * u.Z, -sy * V3.Dot(u, eye),
            0, 0, 0, near, f.X, f.Y, f.Z, -V3.Dot(f, eye) };
        var inv = Invert(m);
        for (int i = 0; i < 16; i++) sc.InvViewProj[i] = (float)inv[i];
        System.Threading.Tasks.Parallel.For(0, SH, y =>
        {
            for (int x = 0; x < SW; x++)
            {
                float nx = (2f * (x + 0.5f) / SW - 1f) * tanH * aspect, ny = (1f - 2f * (y + 0.5f) / SH) * tanH;
                var dir = (f + r * nx + u * ny).Normalized();
                int i = y * SW + x;
                if (!Cast(t, eye, dir, out var air, out int k, out var p)) continue;
                var (rho, ok) = t.Albedo(air, k);
                sc.Depth[i] = near / V3.Dot(p - eye, f);
                var dk = Transport.Dir(k);
                sc.Normal[i] = EncodeNormal(new V3(-dk.X, -dk.Y, -dk.Z));
                if (!ok) continue;
                c.Hit[i] = true; c.Albedo[i] = rho; c.Air[i] = air; c.K[i] = k; c.Pos[i] = p;
                sc.Base[i * 4] = rho.X; sc.Base[i * 4 + 1] = rho.Y; sc.Base[i * 4 + 2] = rho.Z; sc.Base[i * 4 + 3] = 1f;
                var q = SurfacePoint(air, k, p);
                V3 e = default;
                foreach (var l in s.Lights) e += t.LightAt(air, k, q, l, out _, out _);
                var col = rho * e * (exposure / Pi);
                sc.Colour[i * 4] = col.X; sc.Colour[i * 4 + 1] = col.Y; sc.Colour[i * 4 + 2] = col.Z; sc.Colour[i * 4 + 3] = 1f;
            }
        });
        return c;
    }

    static GpuResult RunScreen(Scene s, Transport t, Screen sc, string kernels = null, int frames = Frames)
    {
        var g = GpuHarness.Run(exe, kernels ?? dxbc, work, s, Rays, 32f, Alpha, frames, out string info, sc);
        Line($"gpu {s.Name} (screen, {sc.Runs.Count} runs{(kernels != null ? ", 0.3.8 kernels" : "")}): {info}");
        if (g == null) { Check(false, "GPU screen run " + s.Name); return null; }
        Array.Copy(g.Ed, t.Ed, t.Ed.Length); Array.Copy(g.Ei, t.Ei, t.Ei.Length);
        return g;
    }

    static float H16(float v) => (float)(System.Half)v;
    static V3 Px(float[] img, int i) => new V3(img[i * 4], img[i * 4 + 1], img[i * 4 + 2]);
    static V3 Native(Cam c, int i) => new V3(H16(c.S.Colour[i * 4]), H16(c.S.Colour[i * 4 + 1]), H16(c.S.Colour[i * 4 + 2]));
    static double Cmp(uint[] m, int word, double scale = C.GiCmpScale) => m[word] / scale;

    // Screen PNG: left the native colour, right the composited result (same display scale).
    static void ScreenPng(string name, Cam c, float[] image, float scale)
    {
        int iw = 2 * SW + Gap; var img = new byte[iw * SH * 3];
        for (int y = 0; y < SH; y++) for (int x = 0; x < SW; x++)
        {
            int i = y * SW + x;
            var a = Native(c, i) * scale; var b = Px(image, i) * scale;
            int o = (y * iw + x) * 3, o2 = (y * iw + SW + Gap + x) * 3;
            img[o] = Srgb(a.X); img[o + 1] = Srgb(a.Y); img[o + 2] = Srgb(a.Z);
            img[o2] = Srgb(b.X); img[o2 + 1] = Srgb(b.Y); img[o2 + 2] = Srgb(b.Z);
        }
        Png(Path.Combine(outDir, name + ".png"), iw, SH, img);
    }

    // ---- 8. P1 + P4: GI Intensity and the view modes through the production composite -------------------
    static void IntensityChain()
    {
        Line("--- 8. GI Intensity and view modes through the production PhxGiTrace + composite (pass 4 / 5) + PhxGiCompare");
        var s = new Scene("intensity_chain");
        var rho = new V3(0.80f, 0.78f, 0.74f);
        ushort wall = s.AddType(rho, 3);
        s.Room(50, 40, 50, 66, 56, 66, wall);
        s.Fill(56, 41, 56, 60, 44, 60, wall);
        s.Lights.Add(Point(58.5f, 54.5f, 58.5f, 200f, 40f));
        var t = new Transport(s) { Rays = Rays, Alpha = Alpha };
        var cam = Camera(t, s, new V3(51.5f, 49f, 51.5f), new V3(62f, 45f, 63f), 0.05f);
        var sc = cam.S;
        float[] gains = { 0f, 1f, 2f, 4f, 8f };
        foreach (var gain in gains) sc.Runs.Add((0u, gain));
        sc.Runs.Add((1u, 1f)); sc.Runs.Add((2u, 1f)); sc.Runs.Add((3u, 1f)); sc.Runs.Add((4u, 1f)); sc.Runs.Add((0u, 1f));
        var g = RunScreen(s, t, sc); if (g == null) return;
        int n = SW * SH, accepted = 0;
        var add = new V3[gains.Length][];
        for (int gi = 0; gi < gains.Length; gi++) { add[gi] = new V3[n]; for (int i = 0; i < n; i++) add[gi][i] = Px(g.Runs[gi].Image, i) - Native(cam, i); }
        for (int i = 0; i < n; i++) if (cam.Hit[i]) accepted++;
        // a. 0x: bit-identical to the native colour.
        int changed0 = 0; for (int i = 0; i < n; i++) { var d = add[0][i]; if (d.X != 0f || d.Y != 0f || d.Z != 0f) changed0++; }
        Check(changed0 == 0, "0x: every pixel bit-identical to the native colour (native direct lighting untouched)", $"{changed0} of {n} changed");
        // b. linear sums: predicted (float, compare kernel) and the drawn image (FP16 target).
        int R = C.GiCmpRoi, Fu = C.GiCmpFull;
        double p1 = Cmp(g.Runs[1].Compare, R + C.GiCmpPredicted), full1 = add[1].Sum(v => (double)v.Luma);
        Line($"  ROI predicted luma sum at 1x {F(p1)}, accepted {F(100.0 * accepted / n)} % of pixels, full-frame added luma {F(full1)}");
        for (int gi = 2; gi < gains.Length; gi++)
        {
            double pi = Cmp(g.Runs[gi].Compare, R + C.GiCmpPredicted), fi = add[gi].Sum(v => (double)v.Luma);
            Check(p1 > 0 && Math.Abs(pi / p1 / gains[gi] - 1) < 0.005 && Math.Abs(fi / full1 / gains[gi] - 1) < 0.01,
                $"{gains[gi]}x: ROI predicted and drawn full-frame GI scale linearly with the intensity", $"ROI {F(pi / p1)}x, frame {F(fi / full1)}x");
        }
        // c. monotonic per pixel; d. drawn = predicted, no mismatch.
        int nonMono = 0;
        for (int gi = 1; gi < gains.Length; gi++) for (int i = 0; i < n; i++) if (add[gi][i].Luma < add[gi - 1][i].Luma - 1e-3f * (1f + Native(cam, i).Luma)) nonMono++;
        Check(nonMono == 0, "per pixel: GI contribution monotonic over 0x, 1x, 2x, 4x, 8x", $"{nonMono} violations");
        for (int gi = 1; gi < gains.Length; gi++)
        {
            var m = g.Runs[gi].Compare;
            double ratio = Cmp(m, R + C.GiCmpMeasured) / Math.Max(1e-9, Cmp(m, R + C.GiCmpPredicted));
            double drawnFull = 0;
            for (int y = 0; y < SH; y += C.GiCmpFullStride) for (int x = 0; x < SW; x += C.GiCmpFullStride) drawnFull += Math.Min(4.0, Math.Max(0.0, add[gi][y * SW + x].Luma));
            double predFull = Cmp(m, Fu + C.GiCmpPredicted);
            Check(m[R + C.GiCmpMismatch] == 0 && Math.Abs(ratio - 1) < 0.01 && Math.Abs(predFull / Math.Max(drawnFull, 1e-9) - 1) < 0.01,
                $"{gains[gi]}x: compare kernel - ROI target changed by exactly the predicted GI, FULL predicted = drawn at the stride-8 samples",
                $"ROI ratio {F(ratio)}, mismatch {m[R + C.GiCmpMismatch]}; FULL predicted {F(predFull)} vs drawn {F(drawnFull)}");
        }
        {
            var m = g.Runs[1].Compare; var names = new[] { "pixels", "sky", "no face", "outside", "not receiver", "no trace", "zero", "lit" };
            Line("  FULL classification at 1x (stride 8): " + string.Join(", ", names.Select((nm, j) => $"{nm} {m[Fu + j]}")));
        }
        // 0.3.10 light-model consistency (ROI words 60-63): the GI light model's direct term albedo x E_d / pi x
        // exposure (Direct-view reconstruction on the GPU) next to the native pixel; CPU mirror of the same sum.
        {
            var m = g.Runs[1].Compare;
            uint mpx = m[C.GiCmpModelPixels];
            double nat = m[C.GiCmpNativeLuma] / (double)C.GiCmpLumaScale, mod = m[C.GiCmpModelDirect] / (double)C.GiCmpLumaScale;
            var tEd0 = new Transport(s); Array.Copy(g.Ed, tEd0.Ei, tEd0.Ei.Length);
            double cpuMod = 0; int cpuPx = 0;
            for (uint y = sc.Roi[1]; y < sc.Roi[1] + sc.Roi[3]; y++) for (uint x = sc.Roi[0]; x < sc.Roi[0] + sc.Roi[2]; x++)
            {
                int i = (int)(y * SW + x); if (!cam.Hit[i]) continue;
                double v = (cam.Albedo[i] * tEd0.PixelIrradiance(cam.Pos[i], cam.Air[i], cam.K[i], out _)).Luma / Pi * 0.05;
                if (v > 1e-6) { cpuMod += Math.Floor(Math.Min(v, 64.0) * C.GiCmpLumaScale + 0.5) / C.GiCmpLumaScale; cpuPx++; }
            }
            Line($"  light model (ROI, Normal 1x): pixels {mpx} (CPU {cpuPx}), native luma {F(nat)}, model direct {F(mod)} (CPU {F(cpuMod)}), model / native {F(mod / Math.Max(nat, 1e-12))}, model above native by > 5 %: {m[C.GiCmpModelOver]} px");
            Check(mpx > 0 && Math.Abs((double)mpx - cpuPx) <= cpuPx / 100.0 + 2 && Math.Abs(mod / Math.Max(cpuMod, 1e-12) - 1) < 0.02,
                "compare words 60-63: GPU model direct = CPU albedo x E_d / pi x exposure over the ROI within 2 %", $"{F(mod)} vs {F(cpuMod)}, {mpx} vs {cpuPx} px");
            Check(Math.Abs(mod / Math.Max(nat, 1e-12) - 1) < 0.25,
                "synthetic native image (point-evaluated direct light) vs the GI light model's face-filtered direct term: within 25 % (the live log reports this ratio)", F(mod / Math.Max(nat, 1e-12)));
        }
        // e0. the GPU trace reconstruction (PhxGiFaceIrradiance) per texel = the CPU mirror at the same position.
        {
            int tw = g.TraceW, th = g.TraceH, cmpN = 0, bad = 0; float worstRel = 0;
            for (int y = 0; y < th; y++) for (int x = 0; x < tw; x++)
            {
                int px = Math.Min(2 * x, SW - 1), py = Math.Min(2 * y, SH - 1), i = py * SW + px;
                if (!cam.Hit[i]) continue;
                var tr = g.Runs[1].Trace; int o = (y * tw + x) * 4;
                var gpu = new V3(tr[o], tr[o + 1], tr[o + 2]) * (Pi / C.GiStoreScale);
                var cpu = t.PixelIrradiance(cam.Pos[i], cam.Air[i], cam.K[i], out _);
                cmpN++; float r = Rel(gpu.Luma, cpu.Luma); worstRel = MathF.Max(worstRel, r);
                if (r > 0.01f) bad++;
            }
            Check(cmpN > 1000 && bad <= cmpN / 100, "GPU trace texels = CPU mirror of the B-spline reconstruction within 1 % (99 % of texels; FP16 and edge classification)",
                $"{cmpN - bad} of {cmpN}, worst rel {F(worstRel)}");
        }
        // e. pixels that are not receiving block faces are never touched.
        int touched = 0; for (int gi = 1; gi < gains.Length; gi++) for (int i = 0; i < n; i++) if (!cam.Hit[i] && (add[gi][i].X != 0f || add[gi][i].Y != 0f || add[gi][i].Z != 0f)) touched++;
        Check(touched == 0, "sky / non-receiver pixels unchanged at every intensity");
        // f-i. view modes.
        var ind = g.Runs[5].Image; var del = g.Runs[6].Image; var dir = g.Runs[7].Image; var alb = g.Runs[8].Image;
        int badDelta = 0, badAlbedo = 0, badRatio = 0, blackOutside = 0, rejected = 0; var rejList = new List<string>();
        for (int i = 0; i < n; i++)
        {
            var dl = Px(del, i); var a1 = add[1][i];
            if (!cam.Hit[i]) { if (dl.Luma != 0f || Px(ind, i).Luma != 0f || Px(alb, i).Luma != 0f) blackOutside++; continue; }
            if (MathF.Abs(dl.Luma - a1.Luma) > 2e-3f * (Native(cam, i).Luma + dl.Luma) + 1e-6f) badDelta++;
            var al = Px(alb, i); var ex = cam.Albedo[i];
            if (al.X == 0f && al.Y == 0f && al.Z == 0f) { rejected++; if (rejList.Count < 12) rejList.Add($"({i % SW},{i / SW}) k{cam.K[i]} air {cam.Air[i].X},{cam.Air[i].Y},{cam.Air[i].Z}"); }
            else if (MathF.Abs(al.X - ex.X) > 1e-3f || MathF.Abs(al.Y - ex.Y) > 1e-3f || MathF.Abs(al.Z - ex.Z) > 1e-3f) badAlbedo++;
            var ii = Px(ind, i);
            if (ii.Luma > 1e-4f && MathF.Abs((ii * ex).Luma - dl.Luma) > 2e-3f * dl.Luma + 1e-5f) badRatio++;
        }
        Check(badDelta == 0, "Delta view (pass 5) = exactly what Normal adds at the same intensity", $"{badDelta} pixels differ");
        Check(badRatio == 0, "Delta = albedo x Indirect view (Indirect shows the incident GI without the receiver albedo)", $"{badRatio} pixels differ");
        Check(badAlbedo == 0, "Albedo view = GBuffer0 albedo of every accepted receiving pixel", $"{badAlbedo} pixels differ");
        Check(rejected <= accepted / 2000, "receiving block-face pixels the composite rejects (0.3.8: 0.74 % here, dotted lines on walls seen edge-on): at most 0.05 %",
            $"{rejected} of {accepted}{(rejList.Count > 0 ? ": " + string.Join("; ", rejList) : "")}");
        Check(blackOutside == 0, "diagnostic views write black (not the native colour) outside receiving faces", $"{blackOutside} pixels");
        // Direct view: the same trace and upsample with E_d bound as the source. Its mean over the receiving
        // pixels relative to Indirect must equal the CPU ratio of the pixel-filtered E_d and E_i fields.
        var tEd = new Transport(s) { Rays = Rays, Alpha = Alpha };
        Array.Copy(g.Ed, tEd.Ei, tEd.Ei.Length);
        double dirSum = 0, indSum = 0, cpuEd = 0, cpuEi = 0;
        for (int i = 0; i < n; i++)
        {
            dirSum += Px(dir, i).Luma; indSum += Px(ind, i).Luma;
            if (!cam.Hit[i]) continue;
            cpuEd += tEd.PixelIrradiance(cam.Pos[i], cam.Air[i], cam.K[i], out _).Luma;
            cpuEi += t.PixelIrradiance(cam.Pos[i], cam.Air[i], cam.K[i], out _).Luma;
        }
        double gpuRatio = dirSum / Math.Max(indSum, 1e-9), cpuRatio = cpuEd / Math.Max(cpuEi, 1e-9);
        Check(Math.Abs(gpuRatio / cpuRatio - 1) < 0.05, "Direct view = the GI light model E_d through the same trace (screen mean Direct / Indirect = CPU E_d / E_i within 5 %)",
            $"GPU {F(gpuRatio)}, CPU {F(cpuRatio)} (closed rho 0.8 room: sum E_i = 4 sum E_d)");
        // j. no contamination: Normal after all diagnostic views is bit-identical to the first Normal at 1x.
        int diff = 0; var first = g.Runs[1].Image; var last = g.Runs[9].Image;
        for (int i = 0; i < first.Length; i++) if (first[i] != last[i]) diff++;
        Check(diff == 0, "Normal 1x after the Indirect, Delta, Direct and Albedo views is bit-identical to Normal 1x before them", $"{diff} values differ");
        ScreenPng("intensity_1x", cam, g.Runs[1].Image, 1f);
        ScreenPng("intensity_8x", cam, g.Runs[4].Image, 1f);
    }

    // ---- 9. P5: doorway sun replacement through the production trace and composite -----------------------
    static void DoorwaySun()
    {
        Line("--- 9. doorway: the natively suppressed sun share restored by the production trace sun factor + composite");
        var s = new Scene("doorway_sun");
        ushort ground = s.AddType(new V3(0.45f, 0.40f, 0.30f), 3), wall = s.AddType(new V3(0.75f, 0.74f, 0.72f), 3);
        s.Fill(0, 0, 0, 127, 40, 127, ground);
        s.Fill(0, 41, 0, 127, 127, 127, 1);
        s.Room(40, 40, 40, 60, 50, 60, wall);
        s.Fill(48, 41, 40, 52, 46, 40, 1);
        s.Sky = new[] { 0f, 1f / 16f, 2f, 1f };
        const float lux = 5.0f; // live 0.3.8: the game's sun reaches the GI at 2.7 .. 5.9 lux (x lightDimmer)
        s.Lights.Add(Sun(0f, -0.6f, 0.8f, lux));
        var t = new Transport(s) { Rays = Rays, Alpha = Alpha };
        var cam = Camera(t, s, new V3(50.5f, 45f, 58.5f), new V3(50.5f, 41f, 44f), 1.5f);
        var sc = cam.S;
        sc.SunDir = new[] { 0f, 0.6f, -0.8f, 1f };      // towards the sun; w = 1: per-texel sun factor wanted
        sc.SunMissing = new[] { lux, lux, lux, 0f };     // player in a room: the native sun is 0, missing = 1
        // The native image of a player in a room has no sun at all.
        for (int i = 0; i < sc.Colour.Length; i++) sc.Colour[i] = 0f;
        sc.Runs.Add((0u, 1f)); sc.Runs.Add((0u, 0f)); sc.Runs.Add((0u, 8f));
        var g = RunScreen(s, t, sc); if (g == null) return;
        var run = g.Runs[0];
        int tw = g.TraceW, th = g.TraceH, patch = 0, patchSun = 0, backSun = 0, back = 0;
        double patchFactor = 0;
        for (int y = 0; y < th; y++) for (int x = 0; x < tw; x++)
        {
            int px = Math.Min(2 * x, SW - 1), py = Math.Min(2 * y, SH - 1), i = py * SW + px;
            if (!cam.Hit[i] || cam.K[i] != 3) continue;      // floor pixels
            var a = cam.Air[i]; float sf = run.Sun[y * tw + x];
            bool inPatch = t.FaceEd(a, 3).X > 0f;               // the GPU transport's own sunlit floor faces
            if (inPatch) { patch++; if (sf > 0f) { patchSun++; patchFactor += sf; } }
            else if (a.Z > 50) { back++; if (sf > 0f) backSun++; }
        }
        Line($"  floor texels in the sunlit patch {patch}, with a sun factor {patchSun} (mean {F(patchSun == 0 ? 0 : patchFactor / patchSun)}); back of the room {back}, with a sun factor {backSun}");
        Check(patch > 50 && patchSun > 0.9 * patch && Math.Abs(patchFactor / Math.Max(1, patchSun) - 0.6) < 0.05,
            "sunlit floor inside the doorway: trace sun factor = cos 0.6 x sky visibility 1");
        Check(back > 50 && backSun == 0, "back of the room: trace sun factor exactly 0");
        var m = run.Compare;
        Check(m[C.GiCmpSunPixels] > 0 && m[C.GiCmpSunLuma] > 0, "compare: sunPx and sunAdd > 0 in the centre region", $"sunPx {m[C.GiCmpSunPixels]}, sunAdd {F(Cmp(m, C.GiCmpSunLuma))}");
        Line($"  light model (ROI): pixels {m[C.GiCmpModelPixels]}, native {F(m[C.GiCmpNativeLuma] / (double)C.GiCmpLumaScale)}, model direct without the suppressed sun {F(m[C.GiCmpModelDirect] / (double)C.GiCmpLumaScale)}, above native {m[C.GiCmpModelOver]} px; " +
            $"restored sun drawn {F(Cmp(m, C.GiCmpSunLuma))} (residual = face-filtered sun E_d beyond the per-texel sun factor at the patch edge, {F(100 * m[C.GiCmpModelDirect] / (double)C.GiCmpLumaScale / Math.Max(Cmp(m, C.GiCmpSunLuma), 1e-12))} % of the restored sun)");
        double add1 = g.Runs[0].Image.Sum(v => (double)v), add0 = g.Runs[1].Image.Sum(v => (double)v), add8 = g.Runs[2].Image.Sum(v => (double)v);
        Check(add0 == 0 && add1 > 0 && add8 > add1, "0x adds nothing; 1x and 8x add the restored sun and its bounce", $"sums 0x {F(add0)}, 1x {F(add1)}, 8x {F(add8)}");
        ScreenPng("doorway_sun", cam, g.Runs[0].Image, 1f);
    }

    // ---- 10. P2: the flying robot's lights next to a wall (0.3.8 vs 0.3.9 kernels) ----------------------
    static void RobotLight()
    {
        Line("--- 10. flying robot 0.2 m from a cave wall: red point light (47.7 cd, range 0.5 m, live Arther_Light_Red), navigation spot (179 171 179, range 15), neutral torch");
        if (dxbcOld == null) { Line("  0.3.8 kernels not given: comparison skipped"); return; }
        var s = new Scene("robot_light");
        var rho = new V3(0.30f, 0.28f, 0.26f);
        ushort rock = s.AddType(rho, 3);
        s.Room(40, 40, 44, 60, 47, 56, rock);            // air x 41..59, y 41..46, z 45..55; wall plane z = 45
        var red = GiLightMath.Pack(GiLightMath.Point, 52.5f, 44.5f, 45.2f, 47.7f, 0f, 0f, 0.5f, 0, 0, 1, 0, 0, true);
        var nav = GiLightMath.Pack(GiLightMath.Spot, 52.5f, 44.5f, 45.45f, 179f, 171f, 179f, 15f, 1f, -0.25f, 0.35f, 60f, 40f, true);
        s.Lights.Add(red); s.Lights.Add(nav);
        s.Lights.Add(Point(45.5f, 45.6f, 52.5f, 150f, 12f));
        var tNew = new Transport(s) { Rays = Rays, Alpha = Alpha };
        var tOld = new Transport(s) { Rays = Rays, Alpha = Alpha };
        Cam MakeCam(Transport t) { var c = Camera(t, s, new V3(46.5f, 45.2f, 53.5f), new V3(52.5f, 44.2f, 45f), 0.02f); c.S.Runs.Add((1u, 8f)); c.S.Runs.Add((0u, 1f)); return c; }
        var camNew = MakeCam(tNew); var camOld = MakeCam(tOld);
        var gNew = RunScreen(s, tNew, camNew.S); var gOld = RunScreen(s, tOld, camOld.S, dxbcOld);
        if (gNew == null || gOld == null) return;
        var wallFace = new I3(52, 44, 45);
        // a. injection of the red light on the wall face next to it.
        float exact = 0f;
        {
            var dk = Transport.Dir(5); int m = 400; double sum = 0;
            for (int j = 0; j < m; j++) for (int i = 0; i < m; i++)
            {
                var q = Transport.FacePoint(wallFace, 5, (i + 0.5f) / m, (j + 0.5f) / m);
                var v = new V3(red[0], red[1], red[2]) - q; double d2 = V3.Dot(v, v);
                if (d2 >= 0.25) continue;
                double cos = v.Z / Math.Sqrt(d2), w = Math.Max(0, 1 - (d2 * red[13]) * (d2 * red[13]));
                sum += cos * w * w / d2;
            }
            exact = (float)(47.7 * sum / (m * m));
        }
        float edNew = tNew.FaceEd(wallFace, 5).X, edOld = tOld.FaceEd(wallFace, 5).X;
        float navNear = tNew.LightFace(wallFace, 5, nav, out _, out _).X, torch = tNew.LightFace(wallFace, 5, s.Lights[2], out _, out _).X;
        float redNew = edNew - navNear - torch;
        Line($"  wall face next to the red light: E_d red 0.3.8 {F(edOld)} lux, 0.3.9 {F(edNew)} lux (of which red light {F(redNew)}), exact face mean of the red light {F(exact)} lux");
        Check(Rel(redNew, exact) < 0.03f, "0.3.9: red light on the wall face = exact face mean within 3 %", F(redNew) + " vs " + F(exact));
        Check(edOld > 4f * edNew, "0.3.8 injected the red light several times too strongly", F(edOld / edNew) + "x");
        // b. red excess of the bounce (what made the red patches): sum over faces of max(0, R - G) of E_i.
        double exNew = 0, exOld = 0; float pkNew = 0, pkOld = 0; int far = 0, farDiff = 0;
        foreach (var (a, k) in tNew.Faces)
        {
            var eN = tNew.FaceEi(a, k); var eO = tOld.FaceEi(a, k);
            float xN = MathF.Max(0f, eN.X - eN.Y), xO = MathF.Max(0f, eO.X - eO.Y);
            exNew += xN; exOld += xO; pkNew = MathF.Max(pkNew, xN); pkOld = MathF.Max(pkOld, xO);
            var c = Transport.FacePoint(a, k, 0.5f, 0.5f);
            bool isFar = s.Lights.All(l => { var v = new V3(l[0], l[1], l[2]) - c; return V3.Dot(v, v) >= Transport.NearEnd * Transport.NearEnd; });
            if (isFar) { far++; if (tNew.Ed[tNew.FaceIndex(a, k)] != tOld.Ed[tOld.FaceIndex(a, k)]) farDiff++; }
        }
        Line($"  red excess of E_i (sum over faces of max(0, R - G)): 0.3.8 {F(exOld)}, 0.3.9 {F(exNew)} lux ({F(exOld / Math.Max(exNew, 1e-9))}x less); peak face 0.3.8 {F(pkOld)}, 0.3.9 {F(pkNew)} lux");
        Check(exOld > 3.0 * exNew && pkOld > 3f * pkNew, "red bounce patch around the robot reduced to its physical size (total and peak red excess > 3x lower)");
        Check(far > 500 && farDiff == 0, $"faces 3 m or more from every light: E_d bit-identical to 0.3.8 ({far} faces)", $"{farDiff} differ");
        // c. the Indirect 8x view of the owner's screenshots, old | new.
        float ScreenExcess(GpuResult g) { double e = 0; var img = g.Runs[0].Image; for (int i = 0; i < SW * SH; i++) e += Math.Max(0f, img[i * 4] - img[i * 4 + 1]); return (float)e; }
        float sOld = ScreenExcess(gOld), sNew = ScreenExcess(gNew);
        Line($"  Indirect 8x view, red excess summed over the screen: 0.3.8 {F(sOld)}, 0.3.9 {F(sNew)} ({F(sOld / Math.Max(sNew, 1e-9f))}x less)");
        Check(sOld > 3f * sNew, "Indirect 8x view: the red patch on screen is more than 3x weaker");
        // d. flicker: two converged snapshots 37 frames apart (0.6 s), Indirect 8x view, relative RMS difference.
        float Flicker(string kernels, Cam c)
        {
            var g2 = RunScreen(s, new Transport(s) { Rays = Rays, Alpha = Alpha }, c.S, kernels, Frames + 37);
            var ref1 = kernels == null ? gNew : gOld;
            double num = 0, den = 0;
            for (int i = 0; i < SW * SH; i++)
            {
                if (!c.Hit[i]) continue;
                float a = Px(ref1.Runs[0].Image, i).Luma, b = Px(g2.Runs[0].Image, i).Luma;
                num += (a - b) * (a - b); den += 0.5 * (a + b);
            }
            int n = c.Hit.Count(h => h);
            return (float)(Math.Sqrt(num / n) / (den / n));
        }
        float fOld = Flicker(dxbcOld, camOld), fNew = Flicker(null, camNew);
        Line($"  Indirect 8x flicker (relative RMS change of the screen over 37 converged frames): 0.3.8 {F(100 * fOld)} %, 0.3.9 {F(100 * fNew)} %");
        // e. trace cost at 4K (3840 x 2160, trace 1920 x 1080), 0.3.8 and 0.3.9 kernels interleaved.
        {
            var big = Camera(tNew, s, new V3(46.5f, 45.2f, 53.5f), new V3(52.5f, 44.2f, 45f), 0.02f, 3840, 2160);
            big.S.Runs.Add((0u, 1f));
            for (int rep = 0; rep < 2; rep++)
            {
                RunScreen(s, new Transport(s), big.S, dxbcOld, 4);
                RunScreen(s, new Transport(s), big.S, null, 4);
            }
        }
        int iw = 2 * SW + Gap; var png = new byte[iw * SH * 3];
        float scale = 0f; { var lum = gOld.Runs[0].Image.Where((v, i) => i % 4 == 0).OrderBy(v => v).ToArray(); float p = lum[(int)(0.99 * (lum.Length - 1))]; scale = p > 0 ? 0.9f / p : 1f; }
        for (int y = 0; y < SH; y++) for (int x = 0; x < SW; x++)
        {
            int i = y * SW + x;
            var a = Px(gOld.Runs[0].Image, i) * scale; var b = Px(gNew.Runs[0].Image, i) * scale;
            int o = (y * iw + x) * 3, o2 = (y * iw + SW + Gap + x) * 3;
            png[o] = Srgb(a.X); png[o + 1] = Srgb(a.Y); png[o + 2] = Srgb(a.Z);
            png[o2] = Srgb(b.X); png[o2 + 1] = Srgb(b.Y); png[o2 + 2] = Srgb(b.Z);
        }
        Png(Path.Combine(outDir, "robot_light_indirect8x_038_vs_039.png"), iw, SH, png);
        ScreenPng("robot_light_normal_039", camNew, gNew.Runs[1].Image, 8f);
    }

    // ---- 0.3.10 helpers: the flying-robot cave room at a voxel scale (cells per metre) ------------------
    // World metres m map to cells origin + (m - origin) x sc (identity at 1 m), so the room covers the same world volume at every
    // scale: solid shell [40, 61) x [40, 48) x [44, 57) m, air [41, 60) x [41, 47) x [45, 56) m. Light
    // positions and ranges scale with sc, intensities with sc^2 (E = I / d^2 with d in cells), so every
    // light gives the same lux at the same world point.
    static readonly V3 RobotOrigin = new V3(40f, 40f, 44f);
    static V3 RobotRed => new V3(52.5f, 44.5f, 45.2f);
    static Scene RobotScene(string name, int sc)
    {
        var s = new Scene(name);
        ushort rock = s.AddType(new V3(0.29f, 0.29f, 0.29f), 3); // grey: R - B isolates the red light
        int P(float m, float o) => (int)MathF.Round(o + (m - o) * sc);
        float ox = RobotOrigin.X, oy = RobotOrigin.Y, oz = RobotOrigin.Z;
        s.Fill(P(40, ox), P(40, oy), P(44, oz), P(61, ox) - 1, P(48, oy) - 1, P(57, oz) - 1, rock);
        s.Fill(P(41, ox), P(41, oy), P(45, oz), P(60, ox) - 1, P(47, oy) - 1, P(56, oz) - 1, 1);
        V3 C(float x, float y, float z) => new V3(ox + (x - ox) * sc, oy + (y - oy) * sc, oz + (z - oz) * sc);
        float i2 = sc * sc;
        var r = C(52.5f, 44.5f, 45.2f); var n = C(52.5f, 44.5f, 45.45f); var tq = C(45.5f, 45.6f, 52.5f);
        s.Lights.Add(GiLightMath.Pack(GiLightMath.Point, r.X, r.Y, r.Z, 47.7f * i2, 0f, 0f, 0.5f * sc, 0, 0, 1, 0, 0, true));
        s.Lights.Add(GiLightMath.Pack(GiLightMath.Spot, n.X, n.Y, n.Z, 179f * i2, 171f * i2, 179f * i2, 15f * sc, 1f, -0.25f, 0.35f, 60f, 40f, true));
        s.Lights.Add(Point(tq.X, tq.Y, tq.Z, 150f * i2, 12f * sc));
        return s;
    }
    // Displayed red excess max(0, R - B) of a face field on a world plane of the room, sampled every 0.05 m
    // through the screen reconstruction (Transport.PixelIrradiance = PhxGiFaceIrradiance, the cubic B-spline
    // over 4 x 4 coplanar faces): flux (lux x m^2), radius around the red light holding half of it, peak.
    // R - B isolates the red light: the navigation spot (179 171 179) and the torch have R = B, the rock is grey.
    // plane 0: the wall z = 45 m next to the light (face k = 5); plane 1: the floor y = 41 m (face k = 3).
    static (double flux, double r50, double peak) PlaneRed(int plane, int sc, Func<V3, I3, int, V3> field)
    {
        const double h = 0.05; var pts = new List<(double d, double w)>(); double flux = 0, peak = 0;
        float ox = RobotOrigin.X, oy = RobotOrigin.Y, oz = RobotOrigin.Z;
        int nu = (int)Math.Round(19 / h), nv = (int)Math.Round((plane == 0 ? 6 : 11) / h);
        for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++)
        {
            double wx = 41 + (i + 0.5) * h, a = (plane == 0 ? 41 : 45) + (j + 0.5) * h;
            var w = plane == 0 ? new V3((float)wx, (float)a, 45f) : new V3((float)wx, 41f, (float)a);
            var c = new V3(ox + (w.X - ox) * sc, oy + (w.Y - oy) * sc, oz + (w.Z - oz) * sc);
            var air = new I3((int)MathF.Floor(c.X), (int)MathF.Floor(c.Y), (int)MathF.Floor(c.Z));
            var e = field(c, air, plane == 0 ? 5 : 3);
            double x = Math.Max(0f, e.X - e.Z); if (x <= 0) continue;
            var dv = w - RobotRed; double d = Math.Sqrt(V3.Dot(dv, dv));
            pts.Add((d, x * h * h)); flux += x * h * h; peak = Math.Max(peak, x);
        }
        pts.Sort((u, v) => u.d.CompareTo(v.d));
        double acc = 0, r50 = 0; foreach (var (d, wt) in pts) { acc += wt; if (acc >= 0.5 * flux) { r50 = d; break; } }
        return (flux, r50, peak);
    }
    static Func<V3, I3, int, V3> Field(Transport t, uint[] f) => (c, air, k) => t.PixelIrradiance(c, air, k, f, out _);
    // Ground truth of the red light on the wall: point light 47.7 cd, HDRP window 1 - (d^2 / r^2)^2 squared, r = 0.5 m.
    static V3 TrueRed(V3 c, I3 air, int k, int sc)
    {
        var o = RobotOrigin; var w = new V3((c.X - o.X) / sc + o.X, (c.Y - o.Y) / sc + o.Y, (c.Z - o.Z) / sc + o.Z);
        var v = RobotRed - w; float d2 = V3.Dot(v, v); if (d2 >= 0.25f) return default;
        float cos = k == 5 ? v.Z / MathF.Sqrt(d2) : v.Y / MathF.Sqrt(d2); if (cos <= 0f) return default;
        float win = MathF.Max(0f, 1f - (d2 / 0.25f) * (d2 / 0.25f));
        return new V3(47.7f * cos * win * win / d2, 0f, 0f);
    }
    static double RelRms(uint[] a, uint[] b, Transport t)
    {
        double num = 0, den = 0; int n = 0;
        foreach (var (air, k) in t.Faces)
        {
            int i = t.FaceIndex(air, k);
            float x = Rgb9e5.Unpack(a[i]).Luma, y = Rgb9e5.Unpack(b[i]).Luma;
            if (x <= 0f && y <= 0f) continue;
            num += (x - y) * (x - y); den += 0.5 * (x + y); n++;
        }
        return n == 0 || den <= 0 ? 0 : Math.Sqrt(num / n) / (den / n);
    }
    static double TraceMs(string info)
    {
        var m = System.Text.RegularExpressions.Regex.Match(info, @"trace ([0-9.]+) ms");
        return m.Success ? double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : double.NaN;
    }
    static double Median(IEnumerable<double> v) { var a = v.Where(x => !double.IsNaN(x)).OrderBy(x => x).ToArray(); return a.Length == 0 ? double.NaN : a[a.Length / 2]; }

    // ---- 11. 0.3.10 GI Quality: 8 / 12 / 24 / 48 / 64 / 128 gather rays -------------------------------
    // Face-level noise (relative RMS change of E_i between two converged snapshots 37 frames apart),
    // error against a converged reference (128 rays, alpha 0.01, 1500 frames) and the red patch size.
    // GPU cost of the levels is measured in the dense cave window by GiReference --sweep.
    static void RaySweep()
    {
        Line("--- 11. GI Quality ray levels in the flying-robot cave room (production kernels, alpha of 60 fps / tau 0.12 s)");
        var s = RobotScene("ray_sweep", 1);
        // Reference: mean of 8 converged 128-ray snapshots 37 frames apart at the production alpha (float mean
        // of the unpacked faces), so it carries the estimator of the production EMA without its noise.
        var t = new Transport(s);
        var gr = new GpuResult { Ei = new uint[t.Ei.Length] };
        {
            var acc = new V3[t.Ei.Length];
            for (int r = 0; r < 8; r++)
            {
                var gs = GpuHarness.Run(exe, dxbc, work, s, C.GiMaxRays, 32f, Alpha, Frames + 37 * r, out string iref);
                if (r == 0) Line("  reference 128 rays (8 snapshots 37 frames apart, float mean): " + iref);
                if (gs == null) { Check(false, "GPU reference run", iref); return; }
                for (int i = 0; i < acc.Length; i++) acc[i] += Rgb9e5.Unpack(gs.Ei[i]) * 0.125f;
            }
            for (int i = 0; i < acc.Length; i++) gr.Ei[i] = Rgb9e5.Pack(acc[i]);
        }
        // EMA rate: alpha = 1 - exp(-dt / tau) shrinks with the frame rate. The converged field must not depend on
        // it; measured at 60, 144 and 240 fps, at the production floor alpha 0.02 (Gi.cs clamps alpha to >= 0.02) and
        // at alpha 0.01 (below the floor, never used in the game), with 8 and 128 rays. fps -1 = 0.02, 0 = 0.01.
        var drift = new List<(float fps, int rays, double flux)>();
        foreach (float fps in new[] { 60f, 144f, 240f, -1f, 0f })
            foreach (int rays in new[] { 8, 128 })
            {
                float al = fps > 0 ? 1f - MathF.Exp(-(1f / fps) / C.GiGatherTau) : fps < 0 ? 0.02f : 0.01f;
                int fr = Math.Max(Frames, (int)(15f / al));
                var gq = GpuHarness.Run(exe, dxbc, work, s, rays, 32f, al, fr, out string iq);
                if (gq == null) continue;
                var pq = PlaneRed(1, 1, Field(t, gq.Ei)); drift.Add((fps, rays, pq.flux));
                Line($"  alpha {F(al)} ({(fps > 0 ? F(fps) + " fps" : fps < 0 ? "production floor" : "below the floor")}, {fr} frames), {rays} rays: floor red flux {F(pq.flux)}, half-flux radius {F(pq.r50)} m, rel RMS vs reference {F(100 * RelRms(gq.Ei, gr.Ei, t))} %");
            }
        {
            double rf = PlaneRed(1, 1, Field(t, gr.Ei)).flux;
            var prod = drift.Where(d => d.fps > 0 && d.rays == 128).ToList();
            double Flux(float fps) => drift.Where(d => d.fps == fps && d.rays == 128).Select(d => d.flux).DefaultIfEmpty(double.NaN).First();
            Check(prod.Count == 3 && prod.All(d => Math.Abs(d.flux / rf - 1) < 0.10), "128 rays at 60 / 144 / 240 fps converge to the same red bounce (within 10 %)",
                string.Join(", ", prod.Select(d => $"{F(d.fps)} fps {F(d.flux)}")) + $" vs {F(rf)}");
            // Known limitation (reported, not asserted): with very slow EMA steps the RGB9E5 history rounds the small
            // per-frame update of a faint colour difference away and the field stalls.
            Line($"  LIMITATION history quantisation: 128 rays, floor red flux at alpha 0.02 (production floor, above ~400 fps) {F(Flux(-1f))} ({F(100 * (Flux(-1f) / rf - 1))} %), at alpha 0.01 (below the floor) {F(Flux(0f))} ({F(100 * (Flux(0f) / rf - 1))} %)");
        }
        var refPatch = PlaneRed(1, 1, Field(t, gr.Ei));
        Line($"  reference red bounce on the floor (displayed): flux {F(refPatch.flux)} lux m2, half-flux radius {F(refPatch.r50)} m, peak {F(refPatch.peak)} lux");
        Line("  rays | noise (rel RMS, 37 frames) | error vs reference (rel RMS) | red bounce flux on the floor | half-flux radius m | gather ms (this small room)");
        var noise = new List<double>(); var err = new List<double>(); var r50 = new List<double>();
        foreach (int rays in C.GiRayLevels)
        {
            var a = GpuHarness.Run(exe, dxbc, work, s, rays, 32f, Alpha, Frames, out string ia);
            var b = GpuHarness.Run(exe, dxbc, work, s, rays, 32f, Alpha, Frames + 37, out string ib);
            if (a == null || b == null) { Check(false, $"GPU run {rays} rays", ia + " " + ib); return; }
            double nz = RelRms(a.Ei, b.Ei, t), er = RelRms(a.Ei, gr.Ei, t); var pa = PlaneRed(1, 1, Field(t, a.Ei));
            noise.Add(nz); err.Add(er); r50.Add(pa.r50);
            Line($"  {rays,4} | {F(100 * nz),6} % | {F(100 * er),6} % | {F(pa.flux)} | {F(pa.r50)} | {F(a.GatherMs)}");
        }
        Check(noise.Zip(noise.Skip(1), (x, y) => y < x * 1.05).All(z => z) && noise[^1] < 0.5 * noise[0],
            "temporal noise falls with every ray level and 128 rays at least halves the 8-ray noise", $"8 rays {F(100 * noise[0])} %, 128 rays {F(100 * noise[^1])} %");
        Check(err[^1] < err[0], "error against the converged reference falls from 8 to 128 rays", $"{F(100 * err[0])} % -> {F(100 * err[^1])} %");
        double spread = r50.Max() - r50.Min();
        Check(spread < 0.1 * refPatch.r50 + 0.05, "red patch size does not depend on the ray count (it is set by the voxel faces, not by sampling noise)",
            $"half-flux radius {F(r50.Min())} .. {F(r50.Max())} m, reference {F(refPatch.r50)} m");
    }

    // ---- 12. 0.3.10 voxel size: the same room at 1 m, 0.5 m and 0.25 m cells (controlled experiment) ------
    // Production stays at 1 m (128^3 cells = 128 m window); this only measures what a finer voxel changes.
    static void VoxelScale()
    {
        Line("--- 12. controlled voxel-size experiment: the robot room at 1 m, 0.5 m and 0.25 m cells, same world volume, same lux");
        var tr = PlaneRed(0, 1, (c, a, k) => TrueRed(c, a, k, 1));
        Line($"  ground truth, red light on the wall (analytic): flux {F(tr.flux)} lux m2, half-flux radius {F(tr.r50)} m, peak {F(tr.peak)} lux");
        Line("  cell m | faces | displayed red direct on the wall: flux, half-flux radius m, peak lux | displayed red bounce on the floor: flux, radius m, peak lux | gather ms");
        var rows = new List<(int sc, double dflux, double dr50, double dpeak, double bflux, double br50, double bpeak)>();
        foreach (int sc in new[] { 1, 2, 4 })
        {
            var s = RobotScene("voxel_" + sc, sc);
            var g = GpuHarness.Run(exe, dxbc, work, s, 16, 32f * sc, 0.02f, 600, out string info);
            if (g == null) { Check(false, $"GPU run at {1.0 / sc} m", info); return; }
            var t = new Transport(s);
            var d = PlaneRed(0, sc, Field(t, g.Ed)); var b = PlaneRed(1, sc, Field(t, g.Ei));
            rows.Add((sc, d.flux, d.r50, d.peak, b.flux, b.r50, b.peak));
            Line($"  {F(1.0 / sc),5} | {t.Faces.Count} | {F(d.flux)}, {F(d.r50)}, {F(d.peak)} | {F(b.flux)}, {F(b.r50)}, {F(b.peak)} | {F(g.GatherMs)}");
        }
        Check(rows.All(r => Math.Abs(r.dflux / tr.flux - 1) < 0.15), "red direct flux on the wall equals the analytic flux within 15 % at every voxel size (face-mean injection + B-spline conserve it)",
            string.Join(", ", rows.Select(r => F(r.dflux))) + " vs " + F(tr.flux));
        Check(rows[0].dr50 > rows[1].dr50 && rows[1].dr50 > rows[2].dr50 && rows[0].dr50 > 1.5 * tr.r50,
            "displayed red direct patch shrinks with the voxel size: at 1 m it is set by the face size and the 4 x 4 reconstruction, not by the light",
            $"half-flux radius {F(rows[0].dr50)} / {F(rows[1].dr50)} / {F(rows[2].dr50)} m vs true {F(tr.r50)} m; peak {F(rows[0].dpeak)} / {F(rows[2].dpeak)} vs true {F(tr.peak)} lux");
        Line($"  bounce on the floor 1 m vs 0.25 m: flux {F(rows[0].bflux)} vs {F(rows[2].bflux)}, radius {F(rows[0].br50)} vs {F(rows[2].br50)} m, peak {F(rows[0].bpeak)} vs {F(rows[2].bpeak)} lux");
        Line($"  memory: a 0.5 m window over the same 128 m would need 256^3 cells, E_d + E_i {F(2.0 * 256 * 256 * 256 * 6 * 4 / 1048576.0)} MiB (1 m: {F(2.0 * 128 * 128 * 128 * 6 * 4 / 1048576.0)} MiB)");
    }

    // ---- 13. 0.3.10 GI resolution 50 / 75 / 100 %: cost at 4K, accuracy per pixel, 50 % = 0.3.9 -----------
    static void ResolutionSweep()
    {
        Line("--- 13. GI resolution 50 / 75 / 100 % (trace + sun trace extent), production trace + composite + compare");
        const int QW = 960, QH = 600;
        var s = RobotScene("res_sweep", 1);
        // Pillars and a low wall between the camera and the far wall: depth silhouettes for the upsampler.
        ushort rock = (ushort)(s.PaletteByType.Count - 1);
        s.Fill(49, 41, 50, 49, 46, 50, rock); s.Fill(50, 41, 48, 50, 43, 48, rock); s.Fill(47, 41, 47, 48, 42, 47, rock); s.Fill(53, 41, 49, 53, 45, 49, rock);
        var codes = C.GiResolutionCode;
        var errs = new double[codes.Length]; var edgeErrs = new double[codes.Length]; var big = new double[codes.Length];
        float exposure = 0.02f;
        GpuResult half = null; Cam halfCam = null;
        for (int mode = 0; mode < codes.Length; mode++)
        {
            var t = new Transport(s) { Rays = Rays, Alpha = Alpha };
            var cam = Camera(t, s, new V3(46.5f, 45.2f, 53.5f), new V3(52.5f, 44.2f, 45f), exposure, QW, QH);
            cam.S.TraceCode = (uint)codes[mode];
            cam.S.Runs.Add((2u, 1f)); cam.S.Runs.Add((0u, 1f));
            var g = RunScreen(s, t, cam.S); if (g == null) return;
            if (mode == 0) { half = g; halfCam = cam; }
            int expW = C.GiTraceExtent(QW, mode), expH = C.GiTraceExtent(QH, mode);
            Check(g.TraceW == expW && g.TraceH == expH, $"{C.GiResolutionPercent[mode]} %: trace extent {expW} x {expH} for {QW} x {QH}", $"{g.TraceW} x {g.TraceH}");
            // Ideal per pixel: the B-spline reconstruction evaluated at that pixel (what an every-pixel trace gives).
            double sumAbs = 0, sumRef = 0, eAbs = 0, eRef = 0; int over = 0, accepted = 0;
            var img = g.Runs[0].Image;
            for (int y = 0; y < QH; y++) for (int x = 0; x < QW; x++)
            {
                int i = y * QW + x; if (!cam.Hit[i]) continue;
                var ideal = (cam.Albedo[i] * t.PixelIrradiance(cam.Pos[i], cam.Air[i], cam.K[i], out _)) * (exposure / Pi);
                float gl = Px(img, i).Luma, il = ideal.Luma, dl = MathF.Abs(gl - il);
                sumAbs += dl; sumRef += il; accepted++;
                if (dl > 0.05f * il + 1e-6f) over++;
                bool edge = false;
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int xx = x + dx, yy = y + dy; if (xx < 0 || yy < 0 || xx >= QW || yy >= QH) continue;
                    int j = yy * QW + xx;
                    if (!cam.Hit[j] || cam.K[j] != cam.K[i] || !cam.Air[j].Equals(cam.Air[i])) edge = true;
                }
                if (edge) { eAbs += dl; eRef += il; }
            }
            Check(accepted > QW * QH / 4 && sumRef > 0 && sumAbs < sumRef, $"{C.GiResolutionPercent[mode]} %: the camera sees the lit room (no vacuous comparison)", $"{accepted} receiving pixels, ideal luma sum {F(sumRef)}");
            errs[mode] = sumAbs / Math.Max(sumRef, 1e-12); edgeErrs[mode] = eAbs / Math.Max(eRef, 1e-12); big[mode] = (double)over / Math.Max(accepted, 1);
            var m = g.Runs[1].Compare;
            Line($"  {C.GiResolutionPercent[mode],3} %: trace {g.TraceW} x {g.TraceH}, Delta vs per-pixel ideal: mean abs {F(100 * errs[mode])} %, at face edges {F(100 * edgeErrs[mode])} %, pixels off by > 5 % {F(100 * big[mode])} %; Normal compare mismatch {m[C.GiCmpRoi + C.GiCmpMismatch]}");
            Check(m[C.GiCmpRoi + C.GiCmpMismatch] == 0, $"{C.GiResolutionPercent[mode]} %: Normal composite changed the target by exactly the predicted GI (compare at the same ratio)");
        }
        Check(errs[2] < 0.01, "100 %: Delta = per-pixel reconstruction within 1 % (FP16)", F(100 * errs[2]) + " %");
        Check(errs.All(e => e < 0.01) && edgeErrs.All(e => e < 0.02), "every GI resolution reproduces the per-pixel reconstruction within 1 % (face edges and silhouettes 2 %): a higher trace resolution is not needed for accuracy",
            $"{F(100 * errs[0])} / {F(100 * errs[1])} / {F(100 * errs[2])} %, edges {F(100 * edgeErrs[0])} / {F(100 * edgeErrs[1])} / {F(100 * edgeErrs[2])} %");
        // 50 % with the 0.3.9 kernels and composite: bit-identical images.
        if (dxbc039 != null && half != null)
        {
            var t = new Transport(s) { Rays = Rays, Alpha = Alpha };
            var cam = Camera(t, s, new V3(46.5f, 45.2f, 53.5f), new V3(52.5f, 44.2f, 45f), exposure, QW, QH);
            // Direct (E_d, deterministic) and Albedo views: the same trace + upsample + composite path as Normal.
            cam.S.Runs.Add((3u, 1f)); cam.S.Runs.Add((4u, 1f));
            var g9 = GpuHarness.Run(exe, dxbc039, work, s, Rays, 32f, Alpha, Frames, out string i9, cam.S);
            half = GpuHarness.Run(exe, dxbc, work, s, Rays, 32f, Alpha, Frames, out _, cam.S);
            var again = GpuHarness.Run(exe, dxbc, work, s, Rays, 32f, Alpha, Frames, out _, cam.S);
            if (half != null && again != null)
            {
                int nd = 0; for (int i = 0; i < half.Ei.Length; i++) if (half.Ei[i] != again.Ei[i]) nd++;
                Line($"  determinism of the production gather: two identical 0.3.10 runs differ in {nd} of {t.Faces.Count} E_i faces (concurrent history reads of hit faces; E_d and the trace path are exact)");
            }
            Line("  0.3.9 kernels: " + i9);
            int dImg = 0, dTr = 0, lit = 0;
            if (g9 != null)
            {
                for (int r = 0; r < 2; r++) for (int i = 0; i < half.Runs[r].Image.Length; i++) { if (half.Runs[r].Image[i] != g9.Runs[r].Image[i]) dImg++; if (half.Runs[r].Image[i] != 0f) lit++; }
                for (int i = 0; i < half.Runs[0].Trace.Length; i++) if (half.Runs[0].Trace[i] != g9.Runs[0].Trace[i]) dTr++;
            }
            int dEd = 0, dEi = 0; float trMax = 0;
            if (g9 != null)
            {
                for (int i = 0; i < half.Ed.Length; i++) { if (half.Ed[i] != g9.Ed[i]) dEd++; if (half.Ei[i] != g9.Ei[i]) dEi++; }
                for (int i = 0; i < half.Runs[0].Trace.Length; i++) trMax = MathF.Max(trMax, MathF.Abs(half.Runs[0].Trace[i] - g9.Runs[0].Trace[i]) / MathF.Max(MathF.Abs(g9.Runs[0].Trace[i]), 1e-6f));
            }
            Line($"  0.3.10 50 % vs 0.3.9 (Direct + Albedo views): E_d faces differ {dEd}, E_i faces differ {dEi}, trace values differ {dTr} (max rel {F(trMax)}), image values differ {dImg}");
            Check(g9 != null && dEd == 0 && dImg == 0 && dTr == 0 && lit > QW * QH, "50 %: E_d, trace and the Direct / Albedo images bit-identical to the 0.3.9 kernels and composite", $"{dImg} image values, {dTr} trace values differ ({lit} non-zero image values compared)");
        }
        else Line("  0.3.9 kernels not given: bit-identity check skipped");
        // Cost at 4K: trace dispatch only (median of 9 per run), modes interleaved, three rounds.
        {
            var t = new Transport(s);
            var cam = Camera(t, s, new V3(46.5f, 45.2f, 53.5f), new V3(52.5f, 44.2f, 45f), exposure, 3840, 2160);
            cam.S.Runs.Add((0u, 1f));
            var ms = new List<double>[codes.Length]; for (int m = 0; m < codes.Length; m++) ms[m] = new List<double>();
            for (int round = 0; round < 3; round++)
                for (int mode = 0; mode < codes.Length; mode++)
                {
                    cam.S.TraceCode = (uint)codes[mode];
                    var g = GpuHarness.Run(exe, dxbc, work, s, Rays, 32f, Alpha, 4, out string info, cam.S);
                    ms[mode].Add(g == null ? double.NaN : TraceMs(info));
                }
            for (int mode = 0; mode < codes.Length; mode++)
                Line($"  4K {C.GiResolutionPercent[mode],3} %: trace {C.GiTraceExtent(3840, mode)} x {C.GiTraceExtent(2160, mode)}, PhxGiTrace {F(Median(ms[mode]))} ms (median of 3 runs x 9 dispatches: {string.Join(", ", ms[mode].Select(v => F(v)))}), owned {F(C.GiOwnedBytes(3840, 2160, 65535, mode) / 1048576.0)} MiB");
            Check(ms.All(l => l.All(v => !double.IsNaN(v))), "4K trace timings measured for 50 / 75 / 100 %");
        }
    }
    // ---- 14. GI Softness and GI Stability (PhxGiSmooth display pass; 0.3.12, 0.3.13) ------------------
    // Softness filters only the face irradiance the trace interpolates (connectivity-cut 5 x 5 coplanar
    // local linear fit, 0.3.13); Stability (0.3.13) is a temporal mean of that displayed field (display
    // alpha, dithered RGB9E5, change spheres), so light transport (E_i) is the 0.3.11 one for every setting.
    static void SoftnessStability()
    {
        Line("--- 14. GI Softness and GI Stability (production kernels, alpha of 60 fps)");
        float sig50 = C.GiSoftSigma(C.GiSoftnessDefault), sig100 = C.GiSoftSigma(100);
        float st50 = C.GiStableAlpha(1 / 60.0, C.GiStabilityDefault), st100 = C.GiStableAlpha(1 / 60.0, 100);
        Line($"  Softness 50 % sigma {F(sig50)} cells, 100 % {F(sig100)} cells; Stability 50 % display alpha {F(st50)}, 100 % {F(st100)} (gather alpha {F(Alpha)}, unchanged);"
            + $" change spheres: light range + trace distance + 1 cell for {F(C.GiStableBoostSeconds)} s at the base alpha");
        var s = RobotScene("filters", 1);
        var t = new Transport(s);
        var isFace = new bool[t.Ei.Length]; foreach (var (a, k) in t.Faces) isFace[t.FaceIndex(a, k)] = true;

        // (a) GPU PhxGiSmooth = CPU mirror; energy, red flux, patchiness and temporal noise of the displayed field.
        foreach (int rays in new[] { 8, 128 })
            foreach (float sig in new[] { sig50, sig100 })
            {
                var f = new Filters { Sigma = sig };
                var g = GpuHarness.Run(exe, dxbc, work, s, rays, 32f, Alpha, Frames, out string info, null, f);
                var g2 = GpuHarness.Run(exe, dxbc, work, s, rays, 32f, Alpha, Frames + 37, out _, null, f);
                Line($"  gpu {rays} rays, sigma {F(sig)}: {info}");
                if (g == null || g.Es == null || g2 == null || g2.Es == null) { Check(false, "GPU softness run", info); return; }
                var cpu = t.Smooth(g.Ei, sig);
                int bad = 0, stray = 0; double maxRel = 0;
                for (int i = 0; i < g.Es.Length; i++)
                {
                    if (!isFace[i]) { if (g.Es[i] != 0u) stray++; continue; }
                    var x = Rgb9e5.Unpack(g.Es[i]); var y = Rgb9e5.Unpack(cpu[i]);
                    for (int c = 0; c < 3; c++)
                    {
                        double m = Math.Max(x[c], y[c]); if (m <= 0) continue;
                        double r = Math.Abs(x[c] - y[c]) / Math.Max(Math.Max(x.X, Math.Max(x.Y, x.Z)), 1e-30);
                        maxRel = Math.Max(maxRel, r); if (r > 1.0 / 256 + 1e-6) bad++;
                    }
                }
                Check(bad == 0 && stray == 0, $"{rays} rays, sigma {F(sig)}: GPU PhxGiSmooth = CPU mirror on all {t.Faces.Count} receiving faces (1 RGB9E5 step), 0 elsewhere",
                    $"max diff {F(maxRel)} of the face peak, {bad} channels over, {stray} stray words");
                double ei = 0, es = 0; foreach (var (a, k) in t.Faces) { ei += Rgb9e5.Unpack(g.Ei[t.FaceIndex(a, k)]).Luma; es += Rgb9e5.Unpack(g.Es[t.FaceIndex(a, k)]).Luma; }
                var pi = PlaneRed(1, 1, Field(t, g.Ei)); var ps = PlaneRed(1, 1, Field(t, g.Es));
                double ri = Roughness(t, g.Ei), rs = Roughness(t, g.Es);
                double ni = RelRms(g.Ei, g2.Ei, t), ns = RelRms(g.Es, g2.Es, t);
                Line($"    total E {F(ei)} -> {F(es)} ({F(100 * (es / ei - 1))} %); floor red flux {F(pi.flux)} -> {F(ps.flux)}, half-flux radius {F(pi.r50)} -> {F(ps.r50)} m, peak {F(pi.peak)} -> {F(ps.peak)} lux;"
                    + $" face-to-face roughness {F(100 * ri)} -> {F(100 * rs)} %; temporal noise (37 frames) {F(100 * ni)} -> {F(100 * ns)} %");
                Check(Math.Abs(es / ei - 1) < 0.05 && Math.Abs(ps.flux / pi.flux - 1) < 0.10, $"{rays} rays, sigma {F(sig)}: Softness keeps the light energy (total within 5 %, red bounce flux within 10 %)");
                Check(rs < ri && ns < 0.75 * ni, $"{rays} rays, sigma {F(sig)}: Softness reduces face-to-face patchiness and cuts the displayed temporal noise by at least 25 %",
                    $"roughness {F(100 * ri)} -> {F(100 * rs)} %, noise {F(100 * ni)} -> {F(100 * ns)} %");
            }

        // (b) No light through a dividing wall: coplanar floors of two rooms, one lit, filters at 100 %.
        {
            var w = new Scene("soft_wall");
            ushort wall = w.AddType(new V3(0.7f, 0.7f, 0.7f), 3);
            w.Room(50, 40, 50, 70, 52, 62, wall);
            w.Fill(60, 41, 51, 60, 51, 61, wall); // one block thick: lit room x 51..59, dark room x 61..69
            w.Lights.Add(Point(58.5f, 44.5f, 56.5f, 400f, 40f));
            var tw = new Transport(w);
            var g = GpuHarness.Run(exe, dxbc, work, w, 128, 32f, Alpha, Frames, out string info, null, new Filters { Sigma = sig100, StableAlpha = st100 });
            Line($"  gpu soft_wall: {info}");
            if (g == null || g.Es == null) { Check(false, "GPU dividing-wall run", info); return; }
            var dark = tw.Faces.Where(x => x.air.X > 60).ToList();
            var nearWall = tw.Faces.Where(x => x.air.X == 59 && x.k == 3).ToList();
            int leak = dark.Count(x => g.Ei[tw.FaceIndex(x.air, x.k)] != 0u || g.Es[tw.FaceIndex(x.air, x.k)] != 0u || g.Ed[tw.FaceIndex(x.air, x.k)] != 0u);
            Check(dark.Count > 0 && leak == 0 && nearWall.All(x => g.Es[tw.FaceIndex(x.air, x.k)] != 0u),
                $"Softness + Stability 100 %: all {dark.Count} faces behind a one-block wall stay exactly 0 (E_d, E_i, softened E_s), the lit floor at the wall stays lit", $"{leak} leaking faces");
        }

        // (c) + (d) + (e): checker floor through the production trace + composite.
        {
            var cs = new Scene("soft_checker");
            ushort grey = cs.AddType(new V3(0.5f, 0.5f, 0.5f), 3), dk = cs.AddType(new V3(0.12f, 0.1f, 0.08f), 3), lt = cs.AddType(new V3(0.8f, 0.75f, 0.7f), 3);
            cs.Room(50, 39, 50, 66, 52, 66, grey);
            for (int z = 51; z <= 65; z++) for (int x = 51; x <= 65; x++) cs.Fill(x, 40, z, x, 40, z, ((x + z) & 1) == 0 ? dk : lt);
            cs.Lights.Add(Point(58.5f, 50.5f, 58.5f, 300f, 40f));
            var tc = new Transport(cs);
            var cam = Camera(tc, cs, new V3(52.5f, 47.5f, 52.5f), new V3(61f, 41f, 61f), 0.05f);
            // Surface smoothness of the normal buffer: left half 0.749 (alpha 64), right half 0 (alpha 255).
            for (int y = 0; y < SH; y++) for (int x = 0; x < SW / 2; x++) { int i = y * SW + x; cam.S.Normal[i] = (cam.S.Normal[i] & 0x00FFFFFFu) | (64u << 24); }
            foreach (uint m in new uint[] { 2, 5, 3, 4 }) cam.S.Runs.Add((m, 1f));
            var g0 = GpuHarness.Run(exe, dxbc, work, cs, 128, 32f, Alpha, Frames, out string i0, cam.S);
            var gz = GpuHarness.Run(exe, dxbc, work, cs, 128, 32f, Alpha, Frames, out _, cam.S, new Filters());
            var gf = GpuHarness.Run(exe, dxbc, work, cs, 128, 32f, Alpha, Frames, out string iff, cam.S, new Filters { Sigma = sig100, StableAlpha = st100 });
            GpuResult g11 = dxbc0311 != null ? GpuHarness.Run(exe, dxbc0311, work, cs, 128, 32f, Alpha, Frames, out _, cam.S) : null;
            Line($"  gpu soft_checker: {i0}");
            Line($"  gpu soft_checker, Softness + Stability 100 %: {iff}");
            if (g0 == null || gz == null || gf == null) { Check(false, "GPU checker screen runs"); return; }
            // (c) texture detail: across every checker edge the Delta image keeps the albedo ratio of the two pixels.
            double Edge(GpuResult g)
            {
                var img = g.Runs[0].Image; double acc = 0; int n = 0;
                for (int y = 0; y < SH; y++) for (int x = 0; x + 1 < SW; x++)
                {
                    int i = y * SW + x, j = i + 1;
                    if (!cam.Hit[i] || !cam.Hit[j] || cam.K[i] != 3 || cam.K[j] != 3 || cam.Air[i] == cam.Air[j] || cam.Pos[i].Y > 41.01f) continue;
                    float di = Px(img, i).Y, dj = Px(img, j).Y, ai = cam.Albedo[i].Y, aj = cam.Albedo[j].Y;
                    if (di <= 0f || dj <= 0f) continue;
                    acc += Math.Abs(Math.Log((di / dj) / (ai / aj))); n++;
                }
                return n == 0 ? double.NaN : acc / n;
            }
            double e0 = Edge(g0), ef = Edge(gf);
            Check(e0 < 0.03 && ef < 0.03, "texture detail: across every checker edge on the floor the Delta image keeps the albedo ratio (Softness filters light, not textures)",
                $"mean |log ratio error| {F(e0)} without, {F(ef)} with Softness + Stability 100 %");
            // (d) view 5: 1 - perceptual roughness of the normal buffer on every non-sky pixel, 0 on sky.
            int bad5 = 0, n5 = 0;
            for (int i = 0; i < SW * SH; i++)
            {
                var v = Px(g0.Runs[1].Image, i);
                float want = cam.S.Depth[i] > 0f ? H16(1f - (cam.S.Normal[i] >> 24) / 255f) : 0f;
                if (cam.S.Depth[i] > 0f) n5++;
                if (MathF.Abs(v.X - want) > 1e-3f || v.X != v.Y || v.Y != v.Z) bad5++;
            }
            Check(bad5 == 0 && n5 > SW * SH / 2, "Surface smoothness view (5): 1 - normal-buffer roughness on every non-sky pixel (0.749 / 0), sky 0", $"{bad5} of {SW * SH} pixels differ");
            // (e) bit-identity: Softness / Stability 0 % (PGI5 zeros) and on at 100 % leave E_d and the Direct / Albedo views unchanged.
            int Diff(float[] a, float[] b) { int d = 0; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) d++; return d; }
            int dEd = 0, dEdf = 0; for (int i = 0; i < g0.Ed.Length; i++) { if (g0.Ed[i] != gz.Ed[i]) dEd++; if (g0.Ed[i] != gf.Ed[i]) dEdf++; }
            int dz = Diff(g0.Runs[2].Image, gz.Runs[2].Image) + Diff(g0.Runs[3].Image, gz.Runs[3].Image);
            int df = Diff(g0.Runs[2].Image, gf.Runs[2].Image) + Diff(g0.Runs[3].Image, gf.Runs[3].Image);
            Check(dEd == 0 && dEdf == 0 && dz == 0 && df == 0, "E_d and the Direct / Albedo view images are bit-identical with the filters off and at 100 %", $"{dEd} / {dEdf} E_d faces, {dz} / {df} image values differ");
            if (g11 != null)
            {
                int d11 = Diff(g0.Runs[2].Image, g11.Runs[2].Image) + Diff(g0.Runs[3].Image, g11.Runs[3].Image), e11 = 0;
                for (int i = 0; i < g0.Ed.Length; i++) if (g0.Ed[i] != g11.Ed[i]) e11++;
                Check(d11 == 0 && e11 == 0, "0.3.12 kernels with the filters off: E_d and the Direct / Albedo images bit-identical to the 0.3.11 kernels and composite", $"{e11} E_d faces, {d11} image values differ");
            }
            else Line("  0.3.11 kernels not given: bit-identity check against 0.3.11 skipped");
            ScreenPng("soft_checker_delta_off", cam, g0.Runs[0].Image, 20f);
            ScreenPng("soft_checker_delta_filters100", cam, gf.Runs[0].Image, 20f);
        }

        // (f) Stability: displayed temporal noise per ray level and setting; energy and the alpha-floor bias.
        var noise = new Dictionary<(int rays, int pct), double>();
        var flux = new Dictionary<(int rays, int pct), double>();
        Line("  rays | Stability % | display alpha | E_i temporal noise (rel RMS, 37 frames) | with Softness 50 % (displayed) | displayed floor red flux | total displayed");
        double total0 = 0;
        foreach (int rays in new[] { 8, 64, 128 })
            foreach (int pct in new[] { 0, 50, 100 })
            {
                float sa = C.GiStableAlpha(1 / 60.0, pct);
                var f = new Filters { StableAlpha = sa, Sigma = sig50 };
                int fr = Frames + 300;
                var a = GpuHarness.Run(exe, dxbc, work, s, rays, 32f, Alpha, fr, out string ia, null, f);
                var b = GpuHarness.Run(exe, dxbc, work, s, rays, 32f, Alpha, fr + 37, out _, null, f);
                if (a == null || b == null) { Check(false, $"GPU stability run {rays} rays {pct} %", ia); return; }
                double nz = RelRms(a.Ei, b.Ei, t), nd = RelRms(a.Es, b.Es, t);
                // 0.3.13: energy of the displayed field (E_s): the Stability mean must not change it.
                double fl = PlaneRed(1, 1, Field(t, a.Es)).flux, tot = 0;
                foreach (var (air, k) in t.Faces) tot += 0.5 * (Rgb9e5.Unpack(a.Es[t.FaceIndex(air, k)]).Luma + Rgb9e5.Unpack(b.Es[t.FaceIndex(air, k)]).Luma);
                if (pct == 0) total0 = tot;
                fl = 0.5 * (fl + PlaneRed(1, 1, Field(t, b.Es)).flux); // mean of the two snapshots
                noise[(rays, pct)] = nd; flux[(rays, pct)] = fl;
                Line($"  {rays,4} | {pct,3} | {F(sa)} | {F(100 * nz)} % | {F(100 * nd)} % | {F(fl)} | {F(tot)} ({F(100 * (tot / total0 - 1))} %)");
            }
        foreach (int rays in new[] { 8, 64, 128 })
        {
            Check(noise[(rays, 50)] < 0.8 * noise[(rays, 0)] && noise[(rays, 100)] <= noise[(rays, 50)] * 1.02,
                $"{rays} rays: Stability 50 % cuts the displayed flicker by at least 20 %, 100 % at least as much",
                $"{F(100 * noise[(rays, 0)])} -> {F(100 * noise[(rays, 50)])} -> {F(100 * noise[(rays, 100)])} %");
            // Reference: 128 rays, Stability 0 %. The red excess max(0, R - B) clips noise at zero, so the noisiest
            // field (8 rays, 0 %) reads high; that is the metric, not the accumulation.
            Check(Math.Abs(flux[(rays, 50)] / flux[(128, 0)] - 1) < 0.05 && Math.Abs(flux[(rays, 100)] / flux[(128, 0)] - 1) < 0.05,
                $"{rays} rays: Stability 50 % / 100 % keep the displayed red bounce flux within 5 % of the 128-ray 0 % reference (unbiased display mean, dithered)",
                $"0 % {F(flux[(rays, 0)])}, 50 % {F(flux[(rays, 50)])}, 100 % {F(flux[(rays, 100)])} vs {F(flux[(128, 0)])}");
        }

        // (g) response to light changes: the torch switched off / on, dimmed to 50 %, recoloured green, moved 4 m.
        var floor = t.Faces.Where(x => x.k == 3 && x.air.Y == 41).ToList();
        var probes = floor.Select(x => t.FaceIndex(x.air, x.k)).ToArray();
        var torch = s.Lights[2];
        float[] Mod(Action<float[]> m) { var l = (float[])torch.Clone(); m(l); return l; }
        var events = new List<(string name, List<float[]> a, List<float[]> b)>
        {
            ("switched off", new List<float[]> { s.Lights[0], s.Lights[1], torch }, new List<float[]> { s.Lights[0], s.Lights[1] }),
            ("switched on", new List<float[]> { s.Lights[0], s.Lights[1] }, new List<float[]> { s.Lights[0], s.Lights[1], torch }),
            ("dimmed to 50 %", new List<float[]> { s.Lights[0], s.Lights[1], torch }, new List<float[]> { s.Lights[0], s.Lights[1], Mod(l => { l[4] *= 0.5f; l[5] *= 0.5f; l[6] *= 0.5f; }) }),
            ("recoloured green", new List<float[]> { s.Lights[0], s.Lights[1], torch }, new List<float[]> { s.Lights[0], s.Lights[1], Mod(l => { l[4] = 0f; l[6] = 0f; }) }),
            ("moved 4 m", new List<float[]> { s.Lights[0], s.Lights[1], torch }, new List<float[]> { s.Lights[0], s.Lights[1], Mod(l => { l[0] += 4f; }) }),
        };
        const int Switch = 300, After = 360;
        Line($"  light change at frame {Switch}: frames until the {floor.Count} floor faces reach 50 % / 90 % of the change (sum of E_i per channel, 3-frame mean; 60 fps: 6 frames = 0.1 s)");
        Line("  event | rays | Stability 0 % | 50 % | 100 %");
        var lag = new Dictionary<(string, int, int), (int l50, int l90)>();
        foreach (var (name, la, lb) in events)
            foreach (int rays in new[] { 8, 64, 128 })
            {
                var row = new List<string>();
                foreach (int pct in new[] { 0, 50, 100 })
                {
                    var sc = new Scene("lag") ; Array.Copy(s.Types, sc.Types, s.Types.Length); sc.PaletteByType.Clear(); sc.PaletteByType.AddRange(s.PaletteByType);
                    sc.Lights.AddRange(la);
                    // Change spheres exactly as Gi.cs computes them (GiChangeTracker; ids: 0 red, 1 navigation spot, 2 torch).
                    var tr = new GiChangeTracker(); var sp = new float[32];
                    List<(int, float[])> Ids(List<float[]> l) => l.Select((x, i) => (i, x)).ToList();
                    tr.Update(0, Ids(la), 0, 0, 0, 32f); tr.Update(10, Ids(la), 0, 0, 0, 32f); tr.Update(11, Ids(lb), 0, 0, 0, 32f);
                    tr.Fill(sp, 0, 0, 0);
                    var f = new Filters { StableAlpha = C.GiStableAlpha(1 / 60.0, pct), SwitchFrame = Switch, LightsB = lb, Probes = probes,
                        BoostFrames = (int)Math.Ceiling(C.GiStableBoostSeconds * 60), Spheres = sp };
                    var g = GpuHarness.Run(exe, dxbc, work, sc, rays, 32f, Alpha, Switch + After, out string info, null, f);
                    if (g == null || g.Probes == null) { Check(false, $"GPU light-change run {name}", info); return; }
                    var l = Lag(g.Probes, probes.Length, Switch, Switch + After, out double snr);
                    lag[(name, rays, pct)] = l;
                    row.Add($"{l.l50} / {l.l90} (step {F(snr)} x noise)");
                }
                Line($"  {name} | {rays} | {string.Join(" | ", row)}");
            }
        foreach (int rays in new[] { 64, 128 })
            foreach (var (name, _, _) in events)
            {
                var b0 = lag[(name, rays, 0)]; var b5 = lag[(name, rays, 50)];
                Check(b0.l90 >= 0 && b5.l50 >= 0 && b5.l90 >= 0 && b5.l50 <= b0.l50 + 2 && b5.l90 <= (int)Math.Ceiling(1.5 * b0.l90) + 3, $"{rays} rays, {name}: Stability 50 % responds without extra delay (50 % point within 2 frames, 90 % within 1.5 x + 3 frames of 0 %)",
                    $"0 %: {b0.l50} / {b0.l90}, 50 %: {b5.l50} / {b5.l90} frames");
            }
    }

    // ---- 15. 0.3.13 natural light falloff: 0.3.11 kernels vs 0.3.13 Softness / Stability -------------
    // Owner report (v0.3.12 live): underground light looks uniform. Same scenes, same rays and frames,
    // displayed indirect field (E_s with Softness or Stability, else E_i) binned by distance from the sunlit opening
    // and from a torch. A filter that flattens the scene shows as a smaller near / far ratio.
    static readonly Dictionary<string, double[]> FalloffProfiles = new Dictionary<string, double[]>();
    static int FalloffFrames => int.TryParse(Environment.GetEnvironmentVariable("PHX_FALLOFF_FRAMES"), out int ff) ? ff : 900;
    // 0.3.13: every variant, the 0.3.11 reference included, is the mean of 8 snapshots 37 frames apart. One
    // 128-ray snapshot of the deep shaft varies by about +-30 % (ray noise); GI Stability shows a time mean,
    // so a single snapshot reference would score the reference's own noise, not a change of the falloff.
    const int FalloffSnapshots = 8, ScreenSnapshots = 4;
    // Tolerances: defaults and single filters 10 % per face bin (5 % on screen); Softness 100 % (the maximum
    // filter width) 15 % (10 % on screen): a smoothing kernel's curvature bias lifts the convex falloff next
    // to a light or a sunlit edge by about +12 % at sigma max; it does not reverse or flatten it.
    static double FalloffTol(Filters f, bool screen) => f != null && f.Sigma > C.GiSoftSigma(C.GiSoftnessDefault) ? (screen ? 0.10 : 0.15) : (screen ? 0.05 : 0.10);
    static void Falloff()
    {
        Line($"--- 15. natural light falloff: sun shaft into a tunnel, torch tunnel (128 rays, mean of {FalloffSnapshots} snapshots at {FalloffFrames} + 37 k frames)");
        if (dxbc0311 == null) { Line("  0.3.11 kernels not given: falloff comparison skipped"); return; }
        var rock = new V3(0.17f, 0.17f, 0.15f); // live GBuffer0 albedo of the owner's shaft (0.177 0.175 0.153)
        // (A) vertical 4 x 4 shaft, 40 deep, opening to the sky; a 4 x 4 tunnel runs 36 cells from its foot.
        var sa = new Scene("falloff_shaft");
        ushort r = sa.AddType(rock, 3);
        sa.Fill(0, 0, 0, 127, 90, 127, r);
        sa.Fill(0, 91, 0, 127, 127, 127, 1);
        sa.Fill(60, 50, 60, 63, 90, 63, 1);   // shaft
        sa.Fill(64, 50, 60, 99, 53, 63, 1);   // tunnel towards +x
        sa.Sky = new[] { 0f, 1f / 16f, 2f, 1f };
        sa.Lights.Add(Sun(-0.3f, -0.954f, 0f, 1.0e5f)); // lights the top ~12 m of the shaft's -x wall
        var ta = new Transport(sa);
        // bins: shaft walls by depth below the opening (4 m bins), tunnel floor+walls+ceiling by distance (4 m bins)
        var binsA = new List<(string name, List<int> idx)>();
        for (int d = 0; d < 40; d += 4)
            binsA.Add(($"shaft {d}-{d + 3} m", ta.Faces.Where(f => f.air.X >= 60 && f.air.X <= 63 && f.air.Z >= 60 && f.air.Z <= 63 && f.k < 2 || f.k >= 4 && f.air.X >= 60 && f.air.X <= 63 && f.air.Z >= 60 && f.air.Z <= 63)
                .Where(f => 90 - f.air.Y >= d && 90 - f.air.Y < d + 4 && f.air.Y >= 54).Select(f => ta.FaceIndex(f.air, f.k)).ToList()));
        for (int x = 64; x < 100; x += 4)
            binsA.Add(($"tunnel {x - 64}-{x - 61} m", ta.Faces.Where(f => f.air.X >= x && f.air.X < x + 4 && f.air.Y >= 50 && f.air.Y <= 53 && f.air.Z >= 60 && f.air.Z <= 63).Select(f => ta.FaceIndex(f.air, f.k)).ToList()));
        // (B) sealed 3 x 3 tunnel 60 long, a torch (point, 200 cd-equivalent, range 40) at one end.
        var sb = new Scene("falloff_torch");
        ushort rb = sb.AddType(rock, 3);
        sb.Room(29, 49, 59, 91, 53, 63, rb);
        sb.Lights.Add(Point(31.5f, 51.5f, 61.5f, 200f, 40f));
        var tb = new Transport(sb);
        var binsB = new List<(string name, List<int> idx)>();
        for (int x = 30; x < 90; x += 4)
            binsB.Add(($"torch {x - 30}-{x - 27} m", tb.Faces.Where(f => f.air.X >= x && f.air.X < x + 4).Select(f => tb.FaceIndex(f.air, f.k)).ToList()));

        float sig50 = C.GiSoftSigma(C.GiSoftnessDefault), sig100 = C.GiSoftSigma(100);
        float st50 = C.GiStableAlpha(1 / 60.0, C.GiStabilityDefault), st100 = C.GiStableAlpha(1 / 60.0, 100);
        var variants = new (string name, string dir, Filters f)[]
        {
            ("0.3.11", dxbc0311, null),
            ("0.3.13 off", dxbc, new Filters()),
            ("0.3.13 Softness 50", dxbc, new Filters { Sigma = sig50 }),
            ("0.3.13 Stability 50", dxbc, new Filters { StableAlpha = st50 }),
            ("0.3.13 both 50", dxbc, new Filters { Sigma = sig50, StableAlpha = st50 }),
            ("0.3.13 Stability 100", dxbc, new Filters { StableAlpha = st100 }),
            ("0.3.13 both 100", dxbc, new Filters { Sigma = sig100, StableAlpha = st100 }),
        };
        foreach (var (scene, t, bins) in new[] { (sa, ta, binsA), (sb, tb, binsB) })
        {
            Line($"  {scene.Name}: mean displayed indirect E (lux) per bin; E_d for reference");
            var rows = new Dictionary<string, double[]>();
            double[] ed = null;
            foreach (var (name, dir, f) in variants)
            {
                var sum = new double[bins.Count];
                for (int snap = 0; snap < FalloffSnapshots; snap++)
                {
                    var g = GpuHarness.Run(exe, dir, work, scene, 128, 32f, Alpha, FalloffFrames + 37 * snap, out string info, null, f);
                    if (g == null) { Check(false, $"GPU falloff run {scene.Name} {name}", info); return; }
                    var shown = f != null && (f.Sigma > 0f || f.StableAlpha > 0f) && g.Es != null ? g.Es : g.Ei;
                    for (int b = 0; b < bins.Count; b++) sum[b] += (bins[b].idx.Count == 0 ? 0 : bins[b].idx.Average(i => (double)Rgb9e5.Unpack(shown[i]).Luma)) / FalloffSnapshots;
                    ed ??= bins.Select(b => b.idx.Count == 0 ? 0 : b.idx.Average(i => (double)Rgb9e5.Unpack(g.Ed[i]).Luma)).ToArray();
                }
                rows[name] = sum;
                FalloffProfiles[scene.Name + "|" + name] = rows[name];
            }
            Line("  bin | faces | E_d | " + string.Join(" | ", variants.Select(v => v.name)));
            for (int b = 0; b < bins.Count; b++)
                Line($"  {bins[b].name} | {bins[b].idx.Count} | {F(ed[b])} | " + string.Join(" | ", variants.Select(v => F(rows[v.name][b]))));
            var baseRow = rows["0.3.11"];
            int near = 0, far = bins.Count - 1;
            while (far > 0 && baseRow[far] <= 0) far--;
            foreach (var (name, _, vf) in variants.Skip(1))
            {
                var row = rows[name];
                double worst = 0; int at = -1, tol15 = (int)Math.Round(100 * FalloffTol(vf, false));
                double peak15 = baseRow.Max();
                for (int b = 0; b <= far; b++)
                {
                    if (baseRow[b] < 1e-3 * peak15) continue; // the tail below 1e-3 of the peak is invisible and RGB9E5 / ray-noise bound
                    double d = Math.Abs(row[b] / baseRow[b] - 1);
                    if (d > worst) { worst = d; at = b; }
                }
                Check(worst < tol15 / 100.0, $"{scene.Name}, {name}: every distance bin above 1e-3 of the peak within {tol15} % of 0.3.11 (falloff with distance kept; time means)",
                    $"worst {F(100 * worst)} % at {(at >= 0 ? bins[at].name : "-")}");
            }
            // falloff itself: the displayed indirect light decreases monotonically (within 5 %) away from the source over the measured range
            var def = rows["0.3.13 both 50"];
            int rises = 0; for (int b = 1; b <= far; b++) if (def[b] > def[b - 1] * 1.05) rises++;
            Line($"  {scene.Name}: near/far displayed indirect ratio 0.3.11 {F(baseRow[near] / baseRow[far])}, 0.3.13 defaults {F(def[near] / Math.Max(def[far], 1e-30))}; bins rising by > 5 %: {rises}");
        }
    }

    // ---- 16. 0.3.13 screen-space falloff and contrast (the owner's view: up a shaft, along a tunnel) ----
    static void FalloffScreen()
    {
        Line("--- 16. screen-space falloff and contrast: Normal image (native direct + GI) and the indirect-only view, 0.3.11 vs 0.3.13");
        if (dxbc0311 == null) { Line("  0.3.11 kernels not given: skipped"); return; }
        var rock = new V3(0.17f, 0.17f, 0.15f);
        var sa = new Scene("screen_shaft");
        ushort r = sa.AddType(rock, 3);
        sa.Fill(0, 0, 0, 127, 90, 127, r); sa.Fill(0, 91, 0, 127, 127, 127, 1);
        sa.Fill(60, 50, 60, 63, 90, 63, 1); sa.Fill(64, 50, 60, 99, 53, 63, 1);
        sa.Sky = new[] { 0f, 1f / 16f, 2f, 1f };
        sa.Lights.Add(Sun(-0.3f, -0.954f, 0f, 1.0e5f));
        var sb = new Scene("screen_torch");
        ushort rb = sb.AddType(rock, 3);
        sb.Room(29, 49, 59, 91, 53, 63, rb);
        sb.Lights.Add(Point(31.5f, 51.5f, 61.5f, 200f, 40f));
        float sig50 = C.GiSoftSigma(C.GiSoftnessDefault), sig100 = C.GiSoftSigma(100);
        float st50 = C.GiStableAlpha(1 / 60.0, C.GiStabilityDefault), st100 = C.GiStableAlpha(1 / 60.0, 100);
        var variants = new (string name, string dir, Filters f)[]
        {
            ("0.3.11", dxbc0311, null), ("0.3.13 off", dxbc, new Filters()),
            ("0.3.13 Softness 50", dxbc, new Filters { Sigma = sig50 }), ("0.3.13 Stability 50", dxbc, new Filters { StableAlpha = st50 }),
            ("0.3.13 both 50", dxbc, new Filters { Sigma = sig50, StableAlpha = st50 }), ("0.3.13 both 100", dxbc, new Filters { Sigma = sig100, StableAlpha = st100 }),
        };
        var cases = new (Scene s, V3 eye, V3 target, float exposure, Func<V3, double> dist, string unit)[]
        {
            (sa, new V3(61.2f, 51.5f, 61.4f), new V3(62.6f, 90f, 62.3f), 0.002f, p => 90.0 - p.Y, "m below the opening"),
            (sb, new V3(33.5f, 51.6f, 61.6f), new V3(90f, 50.8f, 61.4f), 0.05f, p => p.X - 31.5, "m from the torch"),
        };
        foreach (var (s, eye, target, exposure, dist, unit) in cases)
        {
            var t = new Transport(s);
            var cam = Camera(t, s, eye, target, exposure);
            foreach (float gain in new[] { 1f, 5.6f }) cam.S.Runs.Add((2u, gain));
            cam.S.Runs.Add((1u, 1f));
            int hits = cam.Hit.Count(h => h);
            Line($"  {s.Name}: camera {eye} -> {target}, {hits} receiving pixels; bins of 4 {unit}");
            var res = new Dictionary<string, (double[] fin1, double[] fin56, double[] ind, double contrast1, double contrast56, double local)>();
            int nb = 16;
            foreach (var (name, dir, f) in variants)
            {
              // 0.3.13: mean of ScreenSnapshots runs 37 frames apart (see FalloffSnapshots: ray noise of one snapshot).
              double[] mf1 = new double[nb], mf56 = new double[nb], mind = new double[nb]; double mc1 = 0, mc56 = 0, mloc = 0;
              for (int snap = 0; snap < ScreenSnapshots; snap++)
              {
                var g = GpuHarness.Run(exe, dir, work, s, 128, 32f, Alpha, 900 + 37 * snap, out string info, cam.S, f);
                if (g == null || g.Runs.Count < 3) { Check(false, $"GPU screen falloff {s.Name} {name}", info); return; }
                double[] Bin(Func<int, double> v)
                {
                    var sum = new double[nb]; var n = new int[nb];
                    for (int i = 0; i < cam.Hit.Length; i++) { if (!cam.Hit[i]) continue; int b = (int)(dist(cam.Pos[i]) / 4); if (b < 0 || b >= nb) continue; sum[b] += v(i); n[b]++; }
                    return sum.Select((x, b) => n[b] > 20 ? x / n[b] : double.NaN).ToArray();
                }
                double Fin(int i, int run) => Native(cam, i).Luma + Px(g.Runs[run].Image, i).Luma;
                // global contrast: standard deviation of log10 of the final luminance over receiving pixels
                double Contrast(int run)
                {
                    var l = Enumerable.Range(0, cam.Hit.Length).Where(i => cam.Hit[i]).Select(i => Fin(i, run)).Where(x => x > 1e-6).Select(Math.Log10).ToArray();
                    double m = l.Average(); return Math.Sqrt(l.Average(x => (x - m) * (x - m)));
                }
                // local lighting contrast: mean |log ratio| of the indirect-only view between horizontal neighbours on one face plane
                double acc = 0; int cnt = 0; var ind = g.Runs[2].Image;
                for (int y = 0; y < SH; y++) for (int x = 0; x + 1 < SW; x++)
                {
                    int i = y * SW + x, j = i + 1;
                    if (!cam.Hit[i] || !cam.Hit[j] || cam.K[i] != cam.K[j]) continue;
                    float a = Px(ind, i).Luma, b = Px(ind, j).Luma; if (a <= 0 || b <= 0) continue;
                    acc += Math.Abs(Math.Log(a / b)); cnt++;
                }
                var f1 = Bin(i => Fin(i, 0)); var f56 = Bin(i => Fin(i, 1)); var fi = Bin(i => Px(ind, i).Luma);
                for (int b = 0; b < nb; b++) { mf1[b] += f1[b] / ScreenSnapshots; mf56[b] += f56[b] / ScreenSnapshots; mind[b] += fi[b] / ScreenSnapshots; }
                mc1 += Contrast(0) / ScreenSnapshots; mc56 += Contrast(1) / ScreenSnapshots; mloc += (cnt == 0 ? 0 : acc / cnt) / ScreenSnapshots;
              }
              res[name] = (mf1, mf56, mind, mc1, mc56, mloc);
            }
            Line("  bin | " + string.Join(" | ", variants.Select(v => v.name + " final x1 / x5.6 / indirect")));
            for (int b = 0; b < nb; b++)
            {
                if (variants.All(v => double.IsNaN(res[v.name].fin1[b]))) continue;
                Line($"  {4 * b}-{4 * b + 3} | " + string.Join(" | ", variants.Select(v => $"{F(res[v.name].fin1[b])} / {F(res[v.name].fin56[b])} / {F(res[v.name].ind[b])}")));
            }
            Line("  global contrast (std log10 final, x1 / x5.6) | local indirect contrast (mean |log ratio| per pixel step): " +
                string.Join(" | ", variants.Select(v => $"{v.name} {F(res[v.name].contrast1)} / {F(res[v.name].contrast56)} | {F(res[v.name].local)}")));
            var b0 = res["0.3.11"];
            foreach (var (name, _, vf) in variants.Skip(1))
            {
                var x = res[name]; double worst = 0; int at = -1; double peak = b0.fin1.Where(v => !double.IsNaN(v)).Max();
                int tol16 = (int)Math.Round(100 * FalloffTol(vf, true));
                for (int b = 0; b < nb; b++)
                {
                    if (double.IsNaN(b0.fin1[b]) || double.IsNaN(x.fin1[b]) || b0.fin1[b] < 1e-3 * peak) continue;
                    double d = Math.Abs(x.fin1[b] / b0.fin1[b] - 1); if (d > worst) { worst = d; at = b; }
                }
                Check(worst < tol16 / 100.0, $"{s.Name}, {name}: Normal image falloff within {tol16} % of 0.3.11 in every bin above 1e-3 of the peak (gain 1, mean of {ScreenSnapshots} snapshots)",
                    $"worst {F(100 * worst)} % at bin {at}; contrast {F(x.contrast1)} / {F(x.contrast56)} vs {F(b0.contrast1)} / {F(b0.contrast56)}");
            }
        }
    }

    // ---- 17. 0.3.13 lateral structure: light across a narrow shaft wall (corner -> far edge) ------------
    // The walls next to the sunlit wall receive the most bounce at the shared corner and less towards the
    // far edge. A filter that flattens the scene lowers this corner / far-edge ratio. Mean of 4 runs (noise).
    static void LateralProfile()
    {
        Line("--- 17. light across a 4-wide shaft wall next to the sunlit wall (columns 0 = corner .. 3 = far edge), 128 rays, mean of 4 runs");
        if (dxbc0311 == null) { Line("  0.3.11 kernels not given: skipped"); return; }
        var rock = new V3(0.17f, 0.17f, 0.15f);
        var sa = new Scene("lateral_shaft");
        ushort r = sa.AddType(rock, 3);
        sa.Fill(0, 0, 0, 127, 90, 127, r); sa.Fill(0, 91, 0, 127, 127, 127, 1);
        sa.Fill(60, 50, 60, 63, 90, 63, 1);
        sa.Sky = new[] { 0f, 1f / 16f, 2f, 1f };
        sa.Lights.Add(Sun(-0.3f, -0.954f, 0f, 1.0e5f));
        var t = new Transport(sa);
        float sig50 = C.GiSoftSigma(C.GiSoftnessDefault), sig100 = C.GiSoftSigma(100);
        float st50 = C.GiStableAlpha(1 / 60.0, C.GiStabilityDefault), st100 = C.GiStableAlpha(1 / 60.0, 100);
        var variants = new (string name, string dir, Filters f)[]
        {
            ("0.3.11", dxbc0311, null), ("0.3.13 off", dxbc, new Filters()), ("0.3.13 Softness 50", dxbc, new Filters { Sigma = sig50 }),
            ("0.3.13 Softness 100", dxbc, new Filters { Sigma = sig100 }), ("0.3.13 Stability 50", dxbc, new Filters { StableAlpha = st50 }),
            ("0.3.13 Stability 100", dxbc, new Filters { StableAlpha = st100 }), ("0.3.13 both 50", dxbc, new Filters { Sigma = sig50, StableAlpha = st50 }),
        };
        if (dxbc0312 != null) variants = variants.Append(("0.3.12 Softness 50 (regression)", dxbc0312, new Filters { Sigma = sig50 })).ToArray();
        var bands = new (string name, int d0, int d1)[] { ("sunlit 2-11 m", 2, 11), ("shadow 12-19 m", 12, 19), ("deep 20-27 m", 20, 27) };
        // walls z = 60 (k = 5, solid at z = 59) and z = 63 (k = 4, solid at z = 64); column = x - 60 (x = 60 touches the sunlit wall, solid x = 59)
        double[,] Profile(uint[] field)
        {
            var p = new double[bands.Length, 4];
            for (int b = 0; b < bands.Length; b++)
                for (int c = 0; c < 4; c++)
                {
                    double s = 0; int n = 0;
                    for (int y = 90 - bands[b].d1; y <= 90 - bands[b].d0; y++)
                        foreach (var (z, k) in new[] { (60, 5), (63, 4) }) { s += Rgb9e5.Unpack(field[t.FaceIndex(new I3(60 + c, y, z), k)]).Luma; n++; }
                    p[b, c] = s / n;
                }
            return p;
        }
        var prof = new Dictionary<string, double[,]>();
        foreach (var (name, dir, f) in variants)
        {
            var acc = new double[bands.Length, 4];
            for (int run = 0; run < 4; run++)
            {
                var g = GpuHarness.Run(exe, dir, work, sa, 128, 32f, Alpha, 900 + 37 * run, out string info, null, f);
                if (g == null) { Check(false, $"GPU lateral run {name}", info); return; }
                var p = Profile(f != null && (f.Sigma > 0f || f.StableAlpha > 0f) && g.Es != null ? g.Es : g.Ei);
                for (int b = 0; b < bands.Length; b++) for (int c = 0; c < 4; c++) acc[b, c] += p[b, c] / 4;
            }
            prof[name] = acc;
        }
        Line("  band | variant | column 0 (corner) | 1 | 2 | 3 (far edge) | corner / far ratio");
        foreach (var (name, _, _) in variants)
            for (int b = 0; b < bands.Length; b++)
            {
                var p = prof[name];
                Line($"  {bands[b].name} | {name} | {F(p[b, 0])} | {F(p[b, 1])} | {F(p[b, 2])} | {F(p[b, 3])} | {F(p[b, 0] / p[b, 3])}");
            }
        foreach (var (name, _, _) in variants.Skip(1))
            for (int b = 0; b < bands.Length; b++)
            {
                double r11 = prof["0.3.11"][b, 0] / prof["0.3.11"][b, 3], rv = prof[name][b, 0] / prof[name][b, 3];
                double lr = Math.Log(rv) / Math.Log(r11);
                Line($"  {bands[b].name} | {name}: corner/far {F(rv)} vs 0.3.11 {F(r11)} ({F(100 * lr)} % of the log contrast)");
                FalloffLateral[(name, b)] = lr;
            }
        foreach (var (name, _, _) in variants.Skip(1))
        {
            double lo = Enumerable.Range(0, bands.Length).Min(b => FalloffLateral[(name, b)]), hi = Enumerable.Range(0, bands.Length).Max(b => FalloffLateral[(name, b)]);
            if (name.StartsWith("0.3.12")) { Line($"  {name}: {F(100 * lo)} .. {F(100 * hi)} % of the 0.3.11 log contrast (the owner-reported flattening, kept for reference)"); continue; }
            bool strong = name.Contains("100");
            Check(lo >= (strong ? 0.90 : 0.95) && hi <= (strong ? 1.20 : 1.05), $"{name}: light across the shaft wall keeps the 0.3.11 corner / far-edge contrast ({(strong ? "90 .. 120" : "95 .. 105")} % of its log ratio in the sunlit, shadow and deep bands)",
                $"{F(100 * lo)} .. {F(100 * hi)} %");
        }
    }
    static readonly Dictionary<(string, int), double> FalloffLateral = new Dictionary<(string, int), double>();

    // Face-to-face roughness of a field: RMS luma difference between 4-connected coplanar receiving faces over the mean luma.
    static double Roughness(Transport t, uint[] f)
    {
        double sq = 0, sum = 0; long n = 0;
        foreach (var (a, k) in t.Faces)
        {
            var ta = k < 2 ? new I3(0, 1, 0) : new I3(1, 0, 0);
            float e = Rgb9e5.Unpack(f[t.FaceIndex(a, k)]).Luma;
            foreach (var d in new[] { ta, k < 4 ? new I3(0, 0, 1) : new I3(0, 1, 0) })
            {
                var b = a + d;
                if (!Transport.InWindow(b) || !Transport.InWindow(b + Transport.Dir(k)) || !t.Air(b) || !t.Albedo(b, k).ok) continue;
                float eb = Rgb9e5.Unpack(f[t.FaceIndex(b, k)]).Luma;
                sq += (e - eb) * (e - eb); sum += 0.5 * (e + eb); n++;
            }
        }
        return n == 0 || sum <= 0 ? 0 : Math.Sqrt(sq / n) / (sum / n);
    }

    // Frames after the change until the probe sum (per channel, 3-frame mean) has covered 50 % / 90 % of the step
    // from the pre-change level (mean of the 20 frames before) to the final level (mean of the last 40 frames).
    static (int l50, int l90) Lag(uint[] probes, int count, int sw, int frames, out double snr)
    {
        var sum = new V3[frames];
        for (int f = 0; f < frames; f++) { V3 a = default; for (int i = 0; i < count; i++) a += Rgb9e5.Unpack(probes[f * count + i]); sum[f] = a; }
        V3 Mean(int a, int b) { V3 m = default; for (int f = a; f < b; f++) m += sum[f]; return m * (1f / (b - a)); }
        V3 o = Mean(sw - 20, sw), e = Mean(frames - 40, frames);
        float Dist(V3 x) => MathF.Abs(x.X - e.X) + MathF.Abs(x.Y - e.Y) + MathF.Abs(x.Z - e.Z);
        float step = Dist(o);
        // Noise: RMS distance of the 3-frame means from the pre-change level over the 60 frames before the change.
        double nsq = 0; int nn = 0;
        for (int f = sw - 60; f + 3 <= sw; f++) { var m = Mean(f, f + 3) - o; float dd = MathF.Abs(m.X) + MathF.Abs(m.Y) + MathF.Abs(m.Z); nsq += dd * dd; nn++; }
        snr = step / Math.Max(Math.Sqrt(nsq / Math.Max(nn, 1)), 1e-12);
        int l50 = -1, l90 = -1;
        for (int f = sw; f + 2 < frames; f++)
        {
            float d = Dist(Mean(f, f + 3)) / MathF.Max(step, 1e-12f);
            if (l50 < 0 && d <= 0.5f) l50 = f - sw;
            if (l90 < 0 && d <= 0.1f) { l90 = f - sw; break; }
        }
        return (l50, l90);
    }

    // ---- rendering -------------------------------------------------------------------------------------
    const int W = 320, H = 200, Gap = 4;

    static (float direct, float incident, float reflected, float final) Render(Transport t, Scene s, string name, V3 eye, V3 target, float fixedExposure = 0f)
    {
        var f = (target - eye).Normalized();
        var r = V3.Cross(f, new V3(0, 1, 0)).Normalized();
        var u = V3.Cross(r, f);
        float tanH = MathF.Tan(37.5f * Pi / 180f), aspect = (float)W / H;
        var direct = new V3[W * H]; var inc = new V3[W * H]; var refl = new V3[W * H]; var fin = new V3[W * H];
        var hit = new bool[W * H];
        System.Threading.Tasks.Parallel.For(0, H, y =>
        {
            for (int x = 0; x < W; x++)
            {
                float nx = (2f * (x + 0.5f) / W - 1f) * tanH * aspect, ny = (1f - 2f * (y + 0.5f) / H) * tanH;
                var dir = (f + r * nx + u * ny).Normalized();
                if (!Cast(t, eye, dir, out var air, out int k, out var p)) continue;
                var (rho, ok) = t.Albedo(air, k);
                if (!ok) continue;
                int i = y * W + x;
                hit[i] = true;
                var q = SurfacePoint(air, k, p);
                V3 e = default;
                foreach (var l in s.Lights) e += t.LightAt(air, k, q, l, out _, out _);
                var ei = t.PixelIrradiance(p, air, k, out _);
                direct[i] = rho * e * (1f / Pi);
                inc[i] = ei * (1f / Pi);
                refl[i] = rho * ei * (1f / Pi);
                fin[i] = direct[i] + refl[i];
            }
        });
        float Mean(V3[] a) { double m = 0; int n = 0; for (int i = 0; i < a.Length; i++) if (hit[i]) { m += a[i].Luma; n++; } return n == 0 ? 0f : (float)(m / n); }
        var stats = (Mean(direct), Mean(inc), Mean(refl), Mean(fin));
        // One exposure for all four panels: the 97th percentile of FINAL maps to 0.8.
        float exposure = fixedExposure;
        if (exposure <= 0f)
        {
            var lum = fin.Where((v, i) => hit[i]).Select(v => v.Luma).OrderBy(v => v).ToArray();
            float p97 = lum.Length == 0 ? 1f : lum[(int)(0.97f * (lum.Length - 1))];
            exposure = p97 > 0f ? 0.8f / p97 : 1f;
        }
        int iw = 2 * W + Gap, ih = 2 * H + Gap;
        var img = new byte[iw * ih * 3];
        for (int i = 0; i < img.Length; i++) img[i] = 48;
        void Blit(V3[] src, int ox, int oy)
        {
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                int i = y * W + x, o = ((oy + y) * iw + ox + x) * 3;
                var c = hit[i] ? src[i] * exposure : new V3(0.02f, 0.03f, 0.05f);
                img[o] = Srgb(c.X); img[o + 1] = Srgb(c.Y); img[o + 2] = Srgb(c.Z);
            }
        }
        Blit(direct, 0, 0); Blit(inc, W + Gap, 0); Blit(refl, 0, H + Gap); Blit(fin, W + Gap, H + Gap);
        string png = Path.Combine(outDir, name + ".png");
        Png(png, iw, ih, img);
        float giShare = stats.Item4 > 0 ? stats.Item3 / stats.Item4 : 0f;
        Line($"  image {name}.png: mean luminance direct {F(stats.Item1)}, incident {F(stats.Item2)}, reflected {F(stats.Item3)}, final {F(stats.Item4)} nit; GI share of final {F(100 * giShare)} %; exposure {F(exposure)}");
        return stats;
    }

    static V3 SurfacePoint(I3 air, int k, V3 p)
    {
        float Fr(float v) => Math.Clamp(v - MathF.Floor(v), 0.001f, 0.999f);
        float a = k < 2 ? Fr(p.Y) : Fr(p.X), b = k < 4 ? Fr(p.Z) : Fr(p.Y);
        return Transport.FacePoint(air, k, a, b);
    }

    // Camera ray DDA through the window; hit = first non-air cell, face k points from air to solid.
    static bool Cast(Transport t, V3 o, V3 d, out I3 air, out int k, out V3 p)
    {
        var cell = new I3((int)MathF.Floor(o.X), (int)MathF.Floor(o.Y), (int)MathF.Floor(o.Z));
        air = cell; k = 0; p = o;
        int[] st = { Math.Sign(d.X), Math.Sign(d.Y), Math.Sign(d.Z) };
        float[] dd = { Inv(d.X), Inv(d.Y), Inv(d.Z) };
        float[] oo = { o.X, o.Y, o.Z };
        int[] c = { cell.X, cell.Y, cell.Z };
        var tm = new float[3];
        for (int a = 0; a < 3; a++) tm[a] = st[a] > 0 ? (c[a] + 1 - oo[a]) * dd[a] : st[a] < 0 ? (oo[a] - c[a]) * dd[a] : 1e30f;
        for (int i = 0; i < 512; i++)
        {
            int a = tm[0] <= tm[1] && tm[0] <= tm[2] ? 0 : tm[1] <= tm[2] ? 1 : 2;
            float tt = tm[a]; tm[a] += dd[a];
            var prev = new I3(c[0], c[1], c[2]);
            c[a] += st[a];
            var next = new I3(c[0], c[1], c[2]);
            if (!Transport.InWindow(next)) return false;
            if (!t.Air(next)) { air = prev; k = a * 2 + (st[a] < 0 ? 1 : 0); p = o + d * tt; return true; }
        }
        return false;
    }
    static float Inv(float v) => MathF.Abs(v) > 1e-7f ? 1f / MathF.Abs(v) : 1e30f;

    static byte Srgb(float v)
    {
        v = Math.Clamp(v, 0f, 1f);
        float s = v <= 0.0031308f ? 12.92f * v : 1.055f * MathF.Pow(v, 1f / 2.4f) - 0.055f;
        return (byte)Math.Clamp((int)MathF.Round(s * 255f), 0, 255);
    }

    // Minimal PNG (RGB8, filter 0, zlib).
    static void Png(string path, int w, int h, byte[] rgb)
    {
        var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Optimal, true))
            for (int y = 0; y < h; y++) { z.WriteByte(0); z.Write(rgb, y * w * 3, w * 3); }
        using var fs = File.Create(path);
        fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var ihdr = new byte[13];
        Be(ihdr, 0, (uint)w); Be(ihdr, 4, (uint)h); ihdr[8] = 8; ihdr[9] = 2;
        Chunk(fs, "IHDR", ihdr); Chunk(fs, "IDAT", raw.ToArray()); Chunk(fs, "IEND", Array.Empty<byte>());
    }
    static void Be(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }
    static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4]; Be(len, 0, (uint)data.Length); s.Write(len);
        var td = new byte[4 + data.Length];
        for (int i = 0; i < 4; i++) td[i] = (byte)type[i];
        Buffer.BlockCopy(data, 0, td, 4, data.Length);
        s.Write(td);
        var crc = new byte[4]; Be(crc, 0, Crc(td)); s.Write(crc);
    }
    static uint[] crcTable;
    static uint Crc(byte[] d)
    {
        if (crcTable == null)
        {
            crcTable = new uint[256];
            for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; crcTable[n] = c; }
        }
        uint r = 0xFFFFFFFFu;
        foreach (byte b in d) r = crcTable[(r ^ b) & 0xFF] ^ (r >> 8);
        return r ^ 0xFFFFFFFFu;
    }
}
