using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using PhoenixUltraGI;
using PhoenixUltraGI.Reference;
using C = InferSSD.PhoenixUltraGI.Shaders.PhoenixShaderContract;

// Phoenix Ultra GI 0.3.8 numerical reference tests (CPU mirror of PhoenixGI.hlsl, optional GPU run of
// the same compiled kernels through GpuHarness.exe). Usage:
//   GiReference [--gpu <GpuHarness.exe> <dxbcDir> <workDir>]
// Exit code 0 only if every check passes.
static class Program
{
    static int pass, fail;
    static readonly List<string> log = new List<string>();
    const float Pi = 3.14159265f;

    static void Line(string s) { Console.WriteLine(s); log.Add(s); }
    static void Check(bool ok, string name, string detail = "")
    {
        if (ok) pass++; else fail++;
        Line((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? "  " + detail : ""));
    }
    static string F(float v) => v.ToString("G6", System.Globalization.CultureInfo.InvariantCulture);
    static float Rel(float a, float b) => MathF.Abs(a - b) / MathF.Max(MathF.Abs(b), 1e-12f);

    static float[] PointLight(float x, float y, float z, float r, float g, float b, float range, bool applyRange = true) =>
        GiLightMath.Pack(GiLightMath.Point, x, y, z, r, g, b, range, 0, 0, 1, 0, 0, applyRange);
    static float[] SpotLight(float x, float y, float z, float r, float g, float b, float range, float fx, float fy, float fz, float angle, float inner) =>
        GiLightMath.Pack(GiLightMath.Spot, x, y, z, r, g, b, range, fx, fy, fz, angle, inner, true);
    static float[] Sun(float fx, float fy, float fz, float lux) =>
        GiLightMath.Pack(GiLightMath.Directional, 0, 0, 0, lux, lux, lux, 0, fx, fy, fz, 0, 0, true);

    // Runs frames with the production gather settings (8 rays, 32 cells, alpha of 60 fps and tau 0.12 s)
    // and returns the mean E_i per face over the last 'average' frames.
    static Dictionary<(I3, int), V3> Converge(Transport t, int frames, int average, int rays = 8, float alpha = -1)
    {
        t.Rays = rays;
        t.Alpha = alpha > 0 ? alpha : 1f - MathF.Exp(-(1f / 60f) / C.GiGatherTau);
        var mean = new Dictionary<(I3, int), V3>();
        for (int f = 0; f < frames; f++)
        {
            t.Step();
            if (f >= frames - average)
                foreach (var face in t.Faces)
                {
                    mean.TryGetValue(face, out var m);
                    mean[face] = m + t.FaceEi(face.air, face.k) * (1f / average);
                }
        }
        return mean;
    }

    static int Main(string[] args)
    {
        var sw = Stopwatch.StartNew();
        if (args.Length == 5 && args[0] == "--perf") return PerfAB(args[1], args[2], args[3], args[4]);
        if (args.Length == 4 && args[0] == "--sweep") return RaySweep(args[1], args[2], args[3]);
        if (args.Length == 4 && args[0] == "--filters") return FilterCost(args[1], args[2], args[3]);
        Line("Phoenix Ultra GI 0.3.10 reference tests " + DateTime.UtcNow.ToString("o"));
        UnitTests();
        Reconstruction();
        Selection();
        var scenes = new List<(Scene scene, Transport cpu, Action<GpuResult, string> gpuCheck)>();
        scenes.Add(WhiteLight());
        scenes.Add(ColouredLight());
        scenes.Add(Corner());
        scenes.Add(Wall());
        scenes.Add(Enclosed());
        scenes.Add(OffScreen());
        scenes.Add(Furnace());
        scenes.Add(SunOverhang());
        scenes.Add(BrightSun());
        scenes.Add(SunSaturation());
        scenes.Add(SkyRule());
        scenes.Add(Doorway());
        scenes.Add(Rectangle());
        scenes.Add(NearField());
        if (args.Length == 4 && args[0] == "--gpu") GpuRuns(scenes, args[1], args[2], args[3]);
        else Line("GPU comparison not requested");
        Line($"TOTAL pass={pass} fail={fail} seconds={sw.Elapsed.TotalSeconds:F1}");
        return fail == 0 ? 0 : 1;
    }

    // ---- units ----------------------------------------------------------------------------------
    static void UnitTests()
    {
        Line("--- units: RGB9E5, atlas orientation, HDRP light conventions");
        var rnd = new Random(7);
        float worst = 0;
        for (int i = 0; i < 20000; i++)
        {
            // 0.3.8: stored 1e-4 .. 6e4 (normal exponent range) = 0.0128 .. 7.7e6 lux after GiStoreScale.
            float s = MathF.Pow(10f, (float)rnd.NextDouble() * 8.8f - 4f) * Rgb9e5.Load;
            var c = new V3((float)rnd.NextDouble() * s, (float)rnd.NextDouble() * s, (float)rnd.NextDouble() * s);
            var d = Rgb9e5.Unpack(Rgb9e5.Pack(c));
            float m = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
            // D3D10 shared exponent: step = 2^(e - 24) with the exponent clamped at 2^-16, so the
            // rounding error is at most max(m, 2^-16) / 512 per channel.
            // 0.3.8: the floor 2^-16 applies to the stored value x GiStoreScale.
            for (int ch = 0; ch < 3; ch++) worst = MathF.Max(worst, MathF.Abs(d[ch] - c[ch]) / MathF.Max(m, 1.5258789e-5f * Rgb9e5.Load));
        }
        Check(worst <= 1f / 512f + 1e-6f, "RGB9E5 round trip error <= max(m, 2^-16 / GiStoreScale) / 512 per channel", "worst " + F(worst));
        Check(Rgb9e5.Pack(new V3(0, 0, 0)) == 0 && Rgb9e5.Pack(new V3(float.NaN, 1, 1)) == 0, "RGB9E5 zero and NaN pack to 0");
        Check(Rgb9e5.Pack(new V3(7.0e-6f, 0, 0)) == 0 && Rgb9e5.Unpack(Rgb9e5.Pack(new V3(8.0e-6f, 0, 0))).X > 0,
            "flush to zero below 2^-24 / GiStoreScale = 7.6e-6 lux (absolute error at most 7.6e-6 lux)");
        Check(Rgb9e5.Unpack(Rgb9e5.Pack(new V3(1e9f, 0, 0))).X <= 65408f * Rgb9e5.Load, "face storage clamps at 65408 / GiStoreScale", F(65408f * Rgb9e5.Load) + " lux");
        float sun6 = 1.28e6f;
        Check(Rel(Rgb9e5.Unpack(Rgb9e5.Pack(new V3(sun6, sun6 * 0.9f, sun6 * 0.8f))).X, sun6) < 1f / 512f,
            "0.3.8: a 1.28e6 lux sun is stored unsaturated (0.3.7 clamped at 65408)");
        // Open item (docs/GI_0_3_8_ALBEDO_LIGHTING.md): SunControl's decompiled default fields give
        // Light.intensity = 128000 x IntensityScalar 1000 = 1.28e8 at midday. The scene value of the scalar
        // and the light's dimmer were never observed live; at 1.28e8 the face storage saturates.
        float sunDefault = 128000f * 1000f;
        Check(Rgb9e5.Unpack(Rgb9e5.Pack(new V3(sunDefault, sunDefault, sunDefault))).X == 65408f * Rgb9e5.Load,
            "open item: the decompiled default midday sun (1.28e8 lux) exceeds the range and is stored as 8.37e6 lux", "counted live by the Direct kernel's saturated lane");
        Check(Rgb9e5.Unpack(Rgb9e5.Pack(new V3(0.0028f, 0.0027f, 0.0014f))).Y > 0f && Rel(Rgb9e5.Unpack(Rgb9e5.Pack(new V3(0.0028f, 0.0027f, 0.0014f))).X, 0.0028f) < 0.01f,
            "0.3.8: the dim live 0.3.7 indirect level (E_i ~ 0.0028 lux) keeps 1 % precision");

        Line("--- units 0.3.8: native sun formula and the game's depth rule (Assembly-CSharp, decompiled)");
        Check(GiLightMath.SunUnsuppressed(1f, 32000, 128000, -32000, 1000) == 1.28e8f && GiLightMath.SunUnsuppressed(0f, 32000, 128000, -32000, 1000) == 3.2e7f &&
            GiLightMath.SunUnsuppressed(0.5f, 32000, 128000, -32000, 1000) == 8.0e7f, "unsuppressed sun = Lerp(Twilight, Midday, SunAngle) x IntensityScalar by day");
        Check(GiLightMath.SunUnsuppressed(-0.5f, 32000, 128000, -32000, 1000) == 0f && GiLightMath.SunUnsuppressed(-1f, 32000, 128000, -32000, 1000) == 0f &&
            Rel(GiLightMath.SunUnsuppressed(-0.25f, 32000, 128000, -32000, 1000), 1.6e7f) < 1e-6f, "night: Lerp(Twilight, Midnight, -SunAngle), clamped at 0");
        Check(GiLightMath.SunMissing(0f, 1e6f) == 1f && GiLightMath.SunMissing(1e6f, 1e6f) == 0f && GiLightMath.SunMissing(2.5e5f, 1e6f) == 0.75f &&
            GiLightMath.SunMissing(0f, 0.5f) == 0f, "suppressed share: 1 in a room (native 0), 0 outdoors, 0 at night");
        long c0 = C.GiWorldYOffset;
        Check(C.GiSkyFactor(c0 + 16, 16) == 1f && C.GiSkyFactor(c0, 16) == 0f && C.GiSkyFactor(c0 + 8, 16) == 0.5f && C.GiSkyFactor(c0 - 500, 16) == 0f && C.GiSkyFactor(c0 + 900, 16) == 1f,
            "sky factor: the game's depth factor clamp((DepthAt(y) - 16) / 16 + 2, 0, 1) at the exit height");
        bool same = true;
        for (long y = c0 - 40; y <= c0 + 40; y++)
        {
            long globalDepth = y - c0 - 16; float native = Math.Clamp((globalDepth - 16) / 16f + 2f, 0f, 1f); // UpdateDepth before room/enclosed
            same &= MathF.Abs(native - C.GiSkyFactor(y, 16)) < 1e-6f;
        }
        Check(same, "sky factor equals SurvivalAtmospherics.UpdateDepth for every height (range 16)");
        var rect = GiLightMath.Pack(GiLightMath.Rect, 1, 2, 3, 10, 10, 10, 8, 0, -1, 0, 0, 0, true);
        Check(GiLightMath.Usable(rect) && rect[3] == GiLightMath.Rect && rect[9] == -1f && rect[11] == 0f && rect[12] == 1f, "rectangle packs as type 3 with its forward axis");

        // Atlas: synthetic 2044 x 4088 image whose tile rows carry their row number; image rows are
        // top-down, a GPU texture is bottom-up. Tile i must sample row i / 14 from the TOP.
        int W = 2044, H = 4088;
        bool ok = true;
        foreach (int tile in new[] { 0, 1, 13, 14, 199, 391 })
        {
            var uv = C.GiAtlasUv(W, H, tile);
            int textureRow = (int)((uv[1] + uv[3] * 0.5f) * H);   // bottom-up texel row of the tile centre
            int imageRow = H - 1 - textureRow;                     // top-down
            int expectRow = tile / 14;
            int found = (imageRow - 9) / 146;
            ok &= found == expectRow && imageRow % 146 >= 9 && imageRow % 146 < 137;
        }
        Check(ok, "atlas tile uv rows counted from the top of the image (0.3.4-0.3.6 mirrored them)");
        var u0 = C.GiAtlasUv(W, H, 0);
        Check(MathF.Abs(u0[1] - (H - 9 - 128) / (float)H) < 1e-6f && MathF.Abs(u0[3] - 128f / H) < 1e-6f, "tile 0 uv rect v in [3951, 4079] / 4088", F(u0[1]));

        float scale = GiLightMath.SpotAngleScale(60f, 50f, out float offset);
        float cosOuter = MathF.Cos(30f * Pi / 180f), cosInner = MathF.Cos(15f * Pi / 180f);
        Check(Rel(scale, 1f / (cosInner - cosOuter)) < 1e-5f && Rel(offset, -cosOuter / (cosInner - cosOuter)) < 1e-5f, "HDRP spot angle scale and offset");
        var p = PointLight(1, 2, 3, 4, 5, 6, 10, true);
        Check(p[13] == 1f / 100f && p[14] == 1f, "HDRP range attenuation scale 1/r^2, bias 1");
        var q = PointLight(1, 2, 3, 4, 5, 6, 10, false);
        Check(q[13] == 4096f / 100f && q[14] == 16777216f, "HDRP no range attenuation: scale 4096/r^2, bias 2^24");
        var sun = Sun(0, -1, 0, 50);
        Check(sun[1] == 1f && sun[3] == GiLightMath.Directional, "directional stores the vector towards the light");
        Check(GiLightMath.DistanceFade(5, 10000) == 1f && GiLightMath.DistanceFade(10000, 10000) == 0f, "HDRP distance fade");
        Check(!GiLightMath.Usable(PointLight(0, 0, 0, 0, 0, 0, 10)) && !GiLightMath.Usable(PointLight(0, 0, 0, 1, 1, 1, 0)), "zero colour or range rejected");
        // 0.3.10: owned memory per GI resolution at 4K (budget 256 MiB; 0.3.9 had 192 MiB for the half-resolution trace).
        for (int mode = 0; mode < C.GiResolutionPercent.Length; mode++)
        {
            long bytes = C.GiOwnedBytes(3840, 2160, 65535, mode);
            Check(bytes < C.GiMemoryBudgetBytes, $"owned GPU memory at 4K, GI resolution {C.GiResolutionPercent[mode]} %, below the 256 MiB budget",
                $"{bytes / 1048576.0:F1} MiB, trace {C.GiTraceExtent(3840, mode)} x {C.GiTraceExtent(2160, mode)}");
        }
        Check(C.GiOwnedBytes(3840, 2160, 65535) == C.GiOwnedBytes(3840, 2160, 65535, C.GiResolutionHalf) && C.GiOwnedBytes(3840, 2160, 65535, C.GiResolutionHalf) < (192L << 20),
            "50 % keeps the 0.3.9 memory (below the old 192 MiB budget)", (C.GiOwnedBytes(3840, 2160, 65535) / 1048576.0).ToString("F1") + " MiB");
        // 0.3.10 ratio codes: trace texel q represents camera pixel floor(q x num / den); the extent covers every pixel.
        bool ratioOk = C.GiResolutionCode[C.GiResolutionHalf] == C.GiTraceDivisor;
        foreach (int ext in new[] { 1, 7, 270, 1079, 1080, 1440, 2160, 3840, 3841 })
            for (int mode = 0; mode < C.GiResolutionCode.Length; mode++)
            {
                int code = C.GiResolutionCode[mode], num = C.GiRatioNum(code), den = C.GiRatioDen(code), t = C.GiTraceExtent(ext, mode);
                ratioOk &= t == (ext * den + num - 1) / num && (long)(t - 1) * num / den < ext && (long)t * num / den >= ext;
                ratioOk &= (int)(float)code == code;                // travels exactly as a float (_PhxGiExtent.z)
                if (mode == C.GiResolutionHalf) ratioOk &= t == (ext + 1) / 2 && t == C.GiTraceExtent(ext);
                // Upsample inverse: the trace texel of camera pixel p is floor(p x den / num) and maps back at or before p.
                for (int px = 0; px < ext; px++) { int qt = Math.Min(px * den / num, t - 1); ratioOk &= qt * num / den <= px; }
            }
        Check(ratioOk && C.GiResolutionPercent[0] == 50 && C.GiResolutionPercent[1] == 75 && C.GiResolutionPercent[2] == 100 && C.GiResolutionMode(75) == 1 && C.GiResolutionMode(60) < 0,
            "GI resolution 50 / 75 / 100 %: exact ratio codes, extents cover the camera, 50 % = the 0.3.9 divisor 2");
        bool levelsOk = C.GiRayLevels.Length == 6 && C.GiRayLevels[^1] == C.GiMaxRays && C.GiRayLevels[C.GiRayLevel(C.GiRaysDefault)] == 8;
        foreach (var (stored, level) in new[] { (1, 8), (4, 8), (8, 8), (10, 8), (11, 12), (12, 12), (16, 12), (20, 24), (32, 24), (40, 48), (56, 48), (60, 64), (96, 64), (100, 128), (128, 128), (500, 128) })
            levelsOk &= C.GiRayLevels[C.GiRayLevel(stored)] == level;
        Check(levelsOk, "GI Quality ray levels 8 / 12 / 24 / 48 / 64 / 128, stored values map to the nearest level (0.3.9 value 4 -> 8)");
        string hlslPath = Path.Combine("PhoenixUltraGI", "Compute", "PhoenixGI.hlsl");
        if (File.Exists(hlslPath))
        {
            string hlsl = File.ReadAllText(hlslPath);
            Check(hlsl.Contains($"#define PHX_GI_MAX_RAYS {C.GiMaxRays}u") && hlsl.Contains("clamp(_PhxGiCount.z, 1u, PHX_GI_MAX_RAYS)"), "gather clamp PHX_GI_MAX_RAYS = PhoenixShaderContract.GiMaxRays (128, was 16)");
        }
        else Check(false, "PhoenixGI.hlsl found from the working directory", hlslPath);
        Check(C.CapabilityKernels.Length == C.KernelThreadGroups.Length && C.Kernel("PhxGiDirect") >= 0 && C.Kernel("PhxGiGather") >= 0 && C.Kernel("PhxGiInject") < 0, "contract kernel list");
        // 0.3.12 GI Softness / GI Stability / Surface smoothness view.
        Check(C.Kernel("PhxGiSmooth") >= 0 && C.KernelThreadGroups[C.Kernel("PhxGiSmooth")].SequenceEqual(new[] { 4, 4, 4 }), "0.3.12 kernel PhxGiSmooth in the contract, thread group 4 x 4 x 4");
        Check(C.GiViewLast == 5 && C.GiViewSmoothness == 5 && C.GiViewNames.Length == 6 && C.GiViewShort.Length == 6 && C.GiViewShort[5] == "Smooth",
            "0.3.12 view 5 Surface smoothness, six named views");
        Check(C.GiSoftSigma(0) == 0f && C.GiSoftSigma(15) == 0f && C.GiSoftSigma(100) == C.GiSoftSigmaMax && Math.Abs(C.GiSoftSigma(50) - 0.625f) < 1e-6f && C.GiSoftSigma(250) == C.GiSoftSigmaMax,
            "GI Softness: sigma 0 (filter off) below the minimum, linear to 1.25 cells at 100 %", $"50 % -> {F(C.GiSoftSigma(50))} cells");
        // 0.3.13 GI Softness: local linear fit (PhxGiLocalLinear mirror). A linear light gradient is returned exactly at
        // the patch centre, at a one-sided wall edge and in a corner (0.3.12's Gaussian mean pulled such faces towards
        // the neighbours: flattened corners and narrow shafts); a symmetric patch gives the Gaussian mean; the result
        // stays inside the patch range (no overshoot, never below 0).
        {
            V3 Fit(Func<int, int, float> e, Func<int, int, bool> inside, float sigma)
            {
                float fo = 0.5f / (sigma * sigma), s0 = 0, su = 0, sv = 0, suu = 0, suv = 0, svv = 0;
                V3 y0 = default, yu = default, yv = default, lo = new V3(1e30f, 1e30f, 1e30f), hi = default;
                for (int db = -2; db <= 2; db++) for (int da = -2; da <= 2; da++)
                {
                    if (!inside(da, db)) continue;
                    float w = MathF.Exp(-(da * da + db * db) * fo), v = e(da, db); var x = new V3(v, v, v);
                    s0 += w; su += w * da; sv += w * db; suu += w * da * da; suv += w * da * db; svv += w * db * db;
                    y0 += x * w; yu += x * (w * da); yv += x * (w * db);
                    lo = new V3(MathF.Min(lo.X, v), MathF.Min(lo.Y, v), MathF.Min(lo.Z, v)); hi = new V3(MathF.Max(hi.X, v), MathF.Max(hi.Y, v), MathF.Max(hi.Z, v));
                }
                return Transport.LocalLinear(s0, su, sv, suu, suv, svv, y0, yu, yv, lo, hi);
            }
            float Lin(int a, int c) => 100f + 30f * a - 12f * c;
            bool all(int a, int c) => true; bool edge(int a, int c) => a >= 0; bool corner(int a, int c) => a >= 0 && c >= 0; bool row(int a, int c) => c == 0;
            float llWorst = 0f;
            foreach (var shape in new Func<int, int, bool>[] { all, edge, corner, row })
                foreach (float sg in new[] { 0.625f, 1.25f }) llWorst = MathF.Max(llWorst, MathF.Abs(Fit(Lin, shape, sg).X - 100f));
            Check(llWorst < 0.05f, "GI Softness local linear fit: a linear gradient is kept exactly at the centre, a wall edge, a corner and a one-row patch", $"max error {F(llWorst)} of 100 (ridge 1e-4)");
            float gm = 0f, gw = 0f; float Bump(int a, int c) => a == 0 && c == 0 ? 10f : 1f;
            for (int c = -2; c <= 2; c++) for (int a = -2; a <= 2; a++) { float w = MathF.Exp(-(a * a + c * c) * 0.5f / (0.625f * 0.625f)); gm += w * Bump(a, c); gw += w; }
            float sym = Fit(Bump, all, 0.625f).X;
            Check(MathF.Abs(sym - gm / gw) < 1e-4f * gm / gw, "GI Softness on a symmetric patch = the 0.3.12 Gaussian mean (noise reduction in open areas unchanged)", $"{F(sym)} vs {F(gm / gw)}");
            float spike = Fit((a, c) => a == 1 && c == 0 ? 50f : 1f, edge, 1.25f).X;
            Check(spike >= 1f && spike <= 50f, "GI Softness fit clamped to the patch range at a one-sided edge (no overshoot, no negative light)", F(spike));
        }
        bool stableOk = true; float prev = 1f;
        foreach (double fps in new[] { 30.0, 60.0, 144.0, 240.0 })
        {
            double gap = 1.0 / fps;
            stableOk &= C.GiStableAlpha(gap, 0) == 0f;
            prev = 1f; // 0.3.13: the display alpha is independent of the gather alpha
            for (int pct = 10; pct <= 100; pct += 10)
            {
                float a = C.GiStableAlpha(gap, pct);
                stableOk &= a == 0f || (a < 1f && a >= C.GiStableAlphaFloor && a <= prev);
                if (a > 0f) prev = a;
            }
        }
        // 0.3.13: the display mean follows the unchanged gather, so the total lag (gather tau + display tau)
        // equals the 0.3.12 stable time constant GiGatherTau x (1 + 7 x percent / 100).
        {
            double g60 = 1 / 60.0;
            foreach (int pct in new[] { 50, 100 })
            {
                double tauD = -g60 / Math.Log(1 - C.GiStableAlpha(g60, pct)), want = C.GiGatherTau * C.GiStableTauScale * pct / 100.0;
                stableOk &= Math.Abs(tauD / want - 1) < 1e-3;
            }
        }
        Check(stableOk && C.GiStableAlpha(1 / 60.0, 50) > 0f, "GI Stability (0.3.13 display alpha): off at 0 %, below 1, falls monotonically with the setting, floor 0.01; display tau = 7 x GiGatherTau x percent / 100",
            $"60 fps: base {F(C.GiBaseAlpha(1 / 60.0))}, 50 % {F(C.GiStableAlpha(1 / 60.0, 50))}, 100 % {F(C.GiStableAlpha(1 / 60.0, 100))}");
        // 0.3.12 change spheres (GiChangeTracker, the rule Gi.cs applies every frame; window origin moves).
        {
            var tr = new GiChangeTracker(); var sp = new float[32];
            var torch = PointLight(10.5f, 4.5f, 12.5f, 150, 150, 150, 12); var lamp = PointLight(90.5f, 4.5f, 90.5f, 200, 180, 160, 8);
            var sunL = Sun(0.3f, -1, 0.2f, 50);
            List<(int, float[])> Set(params (int, float[])[] l) => new List<(int, float[])>(l);
            float[] Mod(float[] l, Action<float[]> m) { var c = (float[])l.Clone(); m(c); return c; }
            tr.Update(0, Set((1, torch), (2, lamp), (3, sunL)), 0, 0, 0, 32);
            bool start = tr.Fill(sp, 0, 0, 0) == 1 && sp[3] == C.GiChangeGlobal;   // first frame: everything is new
            tr.Update(1, Set((1, torch), (2, lamp), (3, sunL)), 0, 0, 0, 32);
            bool quiet = tr.Fill(sp, 0, 0, 0) == 0 && sp.All(v => v == 0f);
            // The window origin moves by 16 cells and the packed positions with it: no change.
            tr.Update(1.1, Set((1, Mod(torch, l => l[0] -= 16)), (2, Mod(lamp, l => l[0] -= 16)), (3, sunL)), 16, 0, 0, 32);
            bool shift = tr.Fill(sp, 16, 0, 0) == 0;
            tr.Update(2, Set((1, torch), (2, lamp), (3, sunL)), 0, 0, 0, 32);
            // Dimmed torch: one sphere of range + reach + 1 at the torch, window coordinates of the current origin.
            tr.Update(3, Set((1, Mod(torch, l => { l[4] *= 0.5f; l[5] *= 0.5f; l[6] *= 0.5f; })), (2, lamp), (3, sunL)), 0, 0, 0, 32);
            int nd = tr.Fill(sp, 0, 0, 0);
            bool dim = nd == 1 && sp[0] == 10.5f && sp[1] == 4.5f && sp[2] == 12.5f && sp[3] == 12 + 32 + 1;
            tr.Fill(sp, 4, 0, 0); bool local = sp[0] == 6.5f;
            tr.Update(3.7, Set((1, Mod(torch, l => { l[4] *= 0.5f; l[5] *= 0.5f; l[6] *= 0.5f; })), (2, lamp), (3, sunL)), 0, 0, 0, 32);
            bool expired = tr.Fill(sp, 0, 0, 0) == 0;
            // Moved 4 m: old and new place; small jitter (< 0.1 m) or a 1 % colour drift: nothing.
            tr.Update(4, Set((1, Mod(torch, l => l[0] += 4)), (2, lamp), (3, sunL)), 0, 0, 0, 32);
            bool moved = tr.Fill(sp, 0, 0, 0) == 2;
            tr.Update(5, Set((1, Mod(torch, l => { l[0] += 4.05f; l[4] *= 1.01f; })), (2, lamp), (3, sunL)), 0, 0, 0, 32);
            bool jitter = tr.Fill(sp, 0, 0, 0) == 0;
            // Switched off: a sphere where it was. The sun drifting 2 degrees: nothing (the stable rate follows it);
            // turning 6 degrees at once: the whole window.
            tr.Update(6, Set((2, lamp), (3, sunL)), 0, 0, 0, 32);
            bool off = tr.Fill(sp, 0, 0, 0) == 1 && sp[0] == 14.5f && sp[3] == 45f;
            float a = 2f * MathF.PI / 180f;
            tr.Update(6.5, Set((2, lamp), (3, Mod(sunL, l => { float x = l[8], y = l[9]; l[8] = x * MathF.Cos(a) - y * MathF.Sin(a); l[9] = x * MathF.Sin(a) + y * MathF.Cos(a); }))), 0, 0, 0, 32);
            bool drift = tr.Fill(sp, 0, 0, 0) == 1 && sp[3] == 45f; // only the switched-off torch, still open
            a = 6f * MathF.PI / 180f;
            tr.Update(7, Set((2, lamp), (3, Mod(sunL, l => { float x = l[8], y = l[9]; l[8] = x * MathF.Cos(a) - y * MathF.Sin(a); l[9] = x * MathF.Sin(a) + y * MathF.Cos(a); }))), 0, 0, 0, 32);
            bool global = tr.Fill(sp, 0, 0, 0) == 1 && sp[3] == C.GiChangeGlobal;
            // A light carried along 30 m (moves every frame): the spheres merge, at most 8, covering the whole path.
            var walk = new GiChangeTracker();
            walk.Update(0, Set((1, torch)), 0, 0, 0, 32);
            int maxN = 0; bool covers = true;
            for (int f = 1; f <= 60; f++)
            {
                walk.Update(1 + f / 60.0, Set((1, Mod(torch, l => l[0] += 0.5f * f))), 0, 0, 0, 32);
                int n = walk.Fill(sp, 0, 0, 0); maxN = Math.Max(maxN, n);
                bool Inside(float x) { for (int s = 0; s < n; s++) { float dx = x - sp[s * 4], dy = 4.5f - sp[s * 4 + 1], dz = 12.5f - sp[s * 4 + 2]; if (dx * dx + dy * dy + dz * dz <= sp[s * 4 + 3] * sp[s * 4 + 3] * 1.0001f) return true; } return false; }
                // The sphere of every move in the last 0.6 s is inside the merged set.
                for (int g = Math.Max(1, f - 35); g <= f; g++) covers &= Inside(10.5f + 0.5f * g) && Inside(10.5f + 0.5f * (g - 1));
            }
            Check(start && quiet && shift && dim && local && expired && moved && jitter && off && drift && global && maxN <= C.GiChangeSpheres && covers && walk.Fill(sp, 0, 0, 0) <= C.GiChangeSpheres,
                "GI Stability change spheres: none while nothing changes (window shifts included); dim / move / switch-off open range + reach spheres for 0.6 s; sun drift 2 deg ignored, 6 deg jump = whole window; a carried light merges to <= 8 spheres",
                $"start {start} quiet {quiet} shift {shift} dim {dim} local {local} expired {expired} moved {moved} jitter {jitter} off {off} drift {drift} sun {global} walk max {maxN} covers {covers}; {tr.Describe()}");
        }
        // Dithered RGB9E5: the expected decoded value equals the input (no rounding bias at small alpha).
        {
            var v = new V3(3.3f, 1.07f, 0.0123f); double[] acc = new double[3]; const int M = 4096;
            for (int i = 0; i < M; i++)
            {
                float u = (i + 0.5f) / M;
                var d = Rgb9e5.Unpack(Rgb9e5.PackDither(v, new V3(u, (u + 0.618034f) % 1f, (u + 0.236068f) % 1f)));
                for (int c = 0; c < 3; c++) acc[c] += d[c] / M;
            }
            Check(Math.Abs(acc[0] / v.X - 1) < 2e-3 && Math.Abs(acc[1] / v.Y - 1) < 2e-3 && Math.Abs(acc[2] / v.Z - 1) < 0.02,
                "dithered RGB9E5 pack is unbiased per channel", $"{F((float)acc[0])} {F((float)acc[1])} {F((float)acc[2])} vs {v}");
        }
        // 0.3.13: below the smallest quantum (stored 2^-24, 7.6e-6 lux) the dither is still unbiased; 0.3.12
        // flushed it to 0, so a slow mean starting at 0 stayed at 0 in faint far tails.
        {
            var v = new V3(3.0e-6f, 1.0e-6f, 0f); double[] acc = new double[3]; const int M = 4096;
            for (int i = 0; i < M; i++)
            {
                float u = (i + 0.5f) / M;
                var d = Rgb9e5.Unpack(Rgb9e5.PackDither(v, new V3(u, (u + 0.618034f) % 1f, (u + 0.236068f) % 1f)));
                for (int c = 0; c < 3; c++) acc[c] += d[c] / M;
            }
            Check(Math.Abs(acc[0] / v.X - 1) < 0.01 && Math.Abs(acc[1] / v.Y - 1) < 0.01 && acc[2] == 0,
                "dithered RGB9E5 pack is unbiased below the smallest quantum (no flush to 0); exact 0 stays 0", $"{acc[0]:E3} {acc[1]:E3} {acc[2]:E3} vs {v}");
            // The GI Stability display mean (alpha at 100 %) of a constant faint value, starting from 0.
            // 64 faces (own hash seeds) x 20000 frames: the stored value is 0 or one quantum, so the mean is a
            // slow two-state process; the first 1000 frames (about 50 display time constants) are skipped.
            float al = C.GiStableAlpha(1 / 60.0, 100); double mean = 0; long n = 0;
            for (uint face = 0; face < 64; face++)
            {
                var e = default(V3);
                for (int f = 0; f < 20000; f++)
                {
                    float u = Transport.Hash(7u + face, 5u, 11u, (uint)f * 13u + 3u);
                    e = Rgb9e5.Unpack(Rgb9e5.PackDither(e + (new V3(2.0e-6f, 2.0e-6f, 2.0e-6f) - e) * al, new V3(u, (u + 0.618034f) % 1f, (u + 0.236068f) % 1f)));
                    if (f >= 1000) { mean += e.X; n++; }
                }
            }
            mean /= n;
            Check(Math.Abs(mean / 2.0e-6 - 1) < 0.05, "GI Stability display mean of a faint value (2e-6 lux, below the quantum) converges to it from 0 (0.3.12: stuck at 0)", $"{mean:E3}");
        }
        Check(C.GiOwnedBytes(3840, 2160, 65535, C.GiResolutionCode.Length - 1) < C.GiMemoryBudgetBytes, "0.3.12 owned memory at 4K, 100 %, with the softened face cache E_s below 256 MiB",
            $"{C.GiOwnedBytes(3840, 2160, 65535, C.GiResolutionCode.Length - 1) / 1048576.0:F1} MiB");
        if (File.Exists(hlslPath))
        {
            string hlsl = File.ReadAllText(hlslPath);
            Check(hlsl.Contains($"#define PHX_GI_CHANGE_SPHERES {C.GiChangeSpheres}u") && hlsl.Contains($"float4 _PhxGiChange[{C.GiChangeSpheres}];"),
                "PHX_GI_CHANGE_SPHERES / _PhxGiChange[] = PhoenixShaderContract.GiChangeSpheres");
        }
    }

    // ---- 1. white light on a neutral surface -------------------------------------------------------
    static (Scene, Transport, Action<GpuResult, string>) WhiteLight()
    {
        Line("--- 1. white light reflected by a neutral surface");
        var s = new Scene("white");
        s.Room(40, 40, 40, 60, 60, 60, 2);
        s.Lights.Add(PointLight(50.5f, 44.5f, 50.5f, 100, 100, 100, 30));
        var t = new Transport(s);
        var mean = Converge(t, 150, 60);
        var floor = new I3(50, 41, 50);
        float d = 44.5f - 41.001f, d2 = d * d;
        float window = 1f - (d2 / 900f) * (d2 / 900f);
        float analytic = 100f / d2 * window * window;
        var ed = t.FaceEd(floor, 3);
        Check(Rel(ed.X, analytic) < 0.003f, "floor below the light: E_d = I / d^2 (HDRP windowed)", $"{F(ed.X)} vs {F(analytic)} lux");
        Check(ed.X == ed.Y && ed.Y == ed.Z, "E_d neutral (R = G = B)");
        var off = new I3(54, 41, 50);
        var p = Transport.FacePoint(off, 3, 0.5f, 0.5f);
        var v = new V3(50.5f, 44.5f, 50.5f) - p;
        float dd2 = V3.Dot(v, v), cos = v.Y / MathF.Sqrt(dd2), w2 = 1f - (dd2 / 900f) * (dd2 / 900f);
        float analytic2 = 100f * cos / dd2 * w2 * w2;
        Check(Rel(t.FaceEd(off, 3).X, analytic2) < 0.003f, "off-axis floor face: cosine and inverse square", $"{F(t.FaceEd(off, 3).X)} vs {F(analytic2)}");
        var ceiling = mean[(new I3(50, 59, 50), 2)];
        Check(ceiling.X > 0 && MathF.Abs(ceiling.X - ceiling.Y) / ceiling.X < 0.004f && MathF.Abs(ceiling.Z - ceiling.Y) / ceiling.X < 0.004f,
            "indirect light on the ceiling is neutral", ceiling.ToString());
        // Reflected radiance of the floor face (what the camera sees from HDRP): 0.5 / pi x E.
        Check(Rel(0.5f / Pi * ed.X, 0.5f / Pi * analytic) < 0.003f, "outgoing radiance L = albedo / pi x E", F(0.5f / Pi * ed.X));
        return (s, t, (g, tag) => CompareGpu(t, g, tag, new[] { (floor, 3), (off, 3), (new I3(50, 59, 50), 2) }));
    }

    // ---- 2. coloured light on a neutral surface, neutral light on a coloured surface ---------------
    static (Scene, Transport, Action<GpuResult, string>) ColouredLight()
    {
        Line("--- 2. coloured light reflected by a neutral surface");
        var s = new Scene("coloured");
        s.Room(40, 40, 40, 60, 60, 60, 2);
        s.Lights.Add(PointLight(50.5f, 44.5f, 50.5f, 100f, 25f, 5f, 30));
        var t = new Transport(s);
        var mean = Converge(t, 150, 60);
        var ed = t.FaceEd(new I3(50, 41, 50), 3);
        Check(Rel(ed.Y / ed.X, 0.25f) < 0.01f && MathF.Abs(ed.Z / ed.X - 0.05f) < 2f / 512f, "E_d keeps the light colour (1 : 0.25 : 0.05)", ed.ToString());
        var wall = mean[(new I3(41, 50, 50), 1)];
        Check(Rel(wall.Y / wall.X, 0.25f) < 0.03f && MathF.Abs(wall.Z / wall.X - 0.05f) < 0.01f, "grey walls reflect the light colour unchanged", wall.ToString());

        Line("--- 2b. white light, coloured floor: bounce carries the floor colour");
        var s2 = new Scene("tinted");
        s2.Room(40, 40, 40, 60, 60, 60, 2);
        ushort red = s2.AddType(new V3(0.6f, 0.3f, 0.1f), 3);
        s2.Fill(41, 40, 41, 59, 40, 59, red);
        s2.Lights.Add(SpotLight(50.5f, 58.5f, 50.5f, 400, 400, 400, 40, 0, -1, 0, 40f, 80f));
        var t2 = new Transport(s2);
        var m2 = Converge(t2, 150, 60);
        var ceil = m2[(new I3(50, 59, 50), 2)];
        Check(t2.FaceEd(new I3(50, 59, 50), 2).X == 0f, "ceiling outside the spot cone: no direct light");
        Check(ceil.X > ceil.Y && ceil.Y > ceil.Z && ceil.Y / ceil.X > 0.25f && ceil.Y / ceil.X < 0.55f && ceil.Z / ceil.X < 0.2f,
            "ceiling indirect light takes the floor colour (0.6 : 0.3 : 0.1)", ceil.ToString());
        return (s, t, (g, tag) => CompareGpu(t, g, tag, new[] { (new I3(50, 41, 50), 3), (new I3(41, 50, 50), 1) }));
    }

    // ---- 3. indirect illumination around a corner ------------------------------------------------
    static (Scene, Transport, Action<GpuResult, string>) Corner()
    {
        Line("--- 3. indirect illumination around a corner");
        var s = new Scene("corner");
        s.Fill(36, 36, 36, 64, 48, 64, 2);
        s.Fill(40, 41, 41, 60, 44, 44, 1);   // corridor A along x
        s.Fill(57, 41, 41, 60, 44, 62, 1);   // corridor B along z, joined at the end of A
        s.Lights.Add(PointLight(41.5f, 42.5f, 42.5f, 300, 300, 300, 40));
        var t = new Transport(s);
        var mean = Converge(t, 200, 80);
        var probes = new[] { 46, 50, 54, 58 }.Select(z => (new I3(60, 42, z), 0)).ToArray(); // +x side wall of B (solid x = 61)
        bool dark = probes.All(f => t.FaceEd(f.Item1, f.Item2).X == 0f);
        Check(dark, "corridor B side wall has no line of sight to the light: E_d = 0");
        var e = probes.Select(f => mean[f].X).ToArray();
        Check(e.All(v => v > 0f), "but receives indirect light around the corner", string.Join(", ", e.Select(F)));
        Check(e[0] > e[1] && e[1] > e[2] && e[2] > e[3], "and it falls off with distance from the corner");
        // Same expectation with many more rays (independent sampling): production estimate within 8 %.
        var t2 = new Transport(s);
        var hq = Converge(t2, 120, 60, 32, 0.2f);
        float worst = probes.Take(2).Max(f => Rel(mean[f].X, hq[f].X));
        Check(worst < 0.08f, "8-ray production gather matches a 32-ray reference within 8 %", "worst " + F(worst));
        return (s, t, (g, tag) => CompareGpu(t, g, tag, probes.Take(2).Append((new I3(50, 41, 42), 3)).ToArray()));
    }

    // ---- 4. solid wall occlusion (straight and diagonal walls) -----------------------------------
    static (Scene, Transport, Action<GpuResult, string>) Wall()
    {
        Line("--- 4. solid-wall occlusion");
        var s = new Scene("wall");
        s.Room(40, 40, 40, 60, 56, 56, 2);
        s.Fill(50, 41, 41, 50, 55, 55, 2);   // one-block wall splitting the room
        s.Lights.Add(PointLight(45.5f, 48.5f, 48.5f, 1000, 1000, 1000, 60));
        s.Lights.Add(Sun(0.3f, -1f, 0.2f, 50f)); // the sun must not find a way in either
        // Diagonal (edge-touching) wall in a second room: cells (x, z) with x - z = 0.
        s.Room(70, 40, 70, 90, 50, 90, 2);
        for (int i = 71; i <= 89; i++) s.Fill(i, 41, i, i, 49, i, 2);
        s.Lights.Add(PointLight(84.5f, 45.5f, 74.5f, 1000, 1000, 1000, 60));
        var t = new Transport(s);
        Converge(t, 80, 10);
        int litB = 0, facesB = 0, litDiag = 0, facesDiag = 0, litA = 0;
        foreach (var (a, k) in t.Faces)
        {
            bool any = t.FaceEd(a, k).X > 0 || t.FaceEd(a, k).Z > 0 || t.FaceEi(a, k).X > 0 || t.FaceEi(a, k).Y > 0;
            if (a.X > 50 && a.X < 60 && a.Z < 60) { facesB++; if (any) litB++; }
            if (a.X < 50 && a.Z < 60 && any) litA++;
            if (a.X >= 70 && a.X < 90 && a.Z >= 70 && a.Z < 90 && a.X < a.Z) { facesDiag++; if (any) litDiag++; }
        }
        Check(litA > 0, "lit side receives light", $"{litA} faces");
        Check(facesB > 0 && litB == 0, "far side of a one-block wall: every face exactly 0 (direct and indirect)", $"{facesB} faces");
        Check(facesDiag > 0 && litDiag == 0, "far side of an edge-touching diagonal wall: exactly 0", $"{facesDiag} faces");
        return (s, t, (g, tag) => CompareZero(t, g, tag, a => a.X > 50 && a.X < 60 && a.Z < 60 || a.X >= 70 && a.X < a.Z && a.Z < 90));
    }

    // ---- 5. fully enclosed darkness ----------------------------------------------------------------
    static (Scene, Transport, Action<GpuResult, string>) Enclosed()
    {
        Line("--- 5. fully enclosed darkness");
        var s = new Scene("enclosed");
        s.Fill(30, 30, 30, 90, 70, 90, 2);
        s.Fill(40, 41, 40, 80, 60, 80, 1);   // big lit hall
        s.Fill(55, 44, 55, 62, 50, 62, 2);   // a solid block inside the hall ...
        s.Fill(57, 46, 57, 60, 48, 60, 1);   // ... containing a sealed cavity
        s.Fill(30, 60, 30, 90, 60, 90, 2);   // hall roof (hall air y 41..59)
        s.Lights.Add(PointLight(50.5f, 50.5f, 50.5f, 5000, 5000, 5000, 60));
        s.Lights.Add(PointLight(70.5f, 55.5f, 70.5f, 5000, 5000, 5000, 60));
        s.Lights.Add(Sun(0.2f, -1f, 0.1f, 100f));
        var t = new Transport(s);
        Converge(t, 80, 10);
        int faces = 0, lit = 0, hall = 0;
        foreach (var (a, k) in t.Faces)
        {
            bool any = t.FaceEd(a, k).Luma > 0 || t.FaceEi(a, k).Luma > 0;
            if (a.X >= 57 && a.X <= 60 && a.Y >= 46 && a.Y <= 48 && a.Z >= 57 && a.Z <= 60) { faces++; if (any) lit++; }
            else if (a.Y <= 60 && any) hall++;
        }
        Check(hall > 0, "the surrounding hall is lit", $"{hall} faces");
        Check(faces > 0 && lit == 0, "sealed cavity inside the lit hall: every face exactly 0", $"{faces} faces");
        return (s, t, (g, tag) => CompareZero(t, g, tag, a => a.X >= 57 && a.X <= 60 && a.Y >= 46 && a.Y <= 48 && a.Z >= 57 && a.Z <= 60));
    }

    // ---- 6. off-screen illuminated geometry ------------------------------------------------------
    static (Scene, Transport, Action<GpuResult, string>) OffScreen()
    {
        Line("--- 6. off-screen illuminated geometry");
        var s = new Scene("offscreen");
        s.Room(40, 40, 30, 60, 56, 70, 2);
        // Spot behind the camera, pointing backwards at the back wall (z = 30): nothing on screen is lit directly.
        s.Lights.Add(SpotLight(50.5f, 48.5f, 36.5f, 3000, 3000, 3000, 50, 0, 0, -1, 70f, 60f));
        var t = new Transport(s);
        var mean = Converge(t, 200, 80);
        var camera = new V3(50.5f, 48.5f, 40.5f);
        bool OnScreen(I3 a, int k)
        {
            var p = Transport.FacePoint(a, k, 0.5f, 0.5f) - camera;
            if (p.Z <= 0) return false;                                   // camera looks along +z
            return MathF.Abs(p.X) <= p.Z && MathF.Abs(p.Y) <= p.Z * 0.5625f; // 90 degree horizontal, 16:9
        }
        var visible = t.Faces.Where(f => OnScreen(f.air, f.k)).ToList();
        float visibleDirect = visible.Max(f => t.FaceEd(f.air, f.k).Luma);
        float offDirect = t.Faces.Where(f => !OnScreen(f.air, f.k)).Max(f => t.FaceEd(f.air, f.k).Luma);
        var front = (new I3(50, 48, 69), 4);
        Check(visibleDirect < offDirect * 0.002f, "no directly lit face is on screen", $"max on screen {F(visibleDirect)} vs off screen {F(offDirect)}");
        // 0.3.6 model: radiance only from faces on screen (observed colour), one bounce.
        float old = 0;
        var tOld = new Transport(s);
        foreach (var (a, k) in tOld.Faces) tOld.Ed[tOld.FaceIndex(a, k)] = OnScreen(a, k) ? t.Ed[t.FaceIndex(a, k)] : 0u;
        tOld.Rays = 32; tOld.Alpha = 1f; tOld.History = false;
        old = tOld.GatherFace(front.Item1, front.Item2, new uint[t.Ei.Length], out _).Luma;
        float now = mean[front].Luma;
        Check(now > 0 && old < now * 0.01f, "visible front wall: 0.3.7 receives the off-screen bounce, the 0.3.6 screen model does not",
            $"0.3.7 {F(now)} vs screen-only {F(old)} lux");
        int visibleLit = visible.Count(f => mean[f].Luma > 0);
        Check(visibleLit == visible.Count, "every on-screen receiving face gets indirect light", $"{visibleLit}/{visible.Count}");
        return (s, t, (g, tag) => CompareGpu(t, g, tag, new[] { front, (new I3(50, 41, 50), 3) }));
    }

    // ---- 7. energy conservation in a closed room -------------------------------------------------
    static (Scene, Transport, Action<GpuResult, string>) Furnace()
    {
        Line("--- 7. energy: closed room, all light absorbed at steady state");
        var s = new Scene("furnace");
        s.Room(40, 40, 40, 56, 56, 56, 2);   // 15^3 interior
        s.Lights.Add(PointLight(48.5f, 48.5f, 48.5f, 100, 100, 100, 1000, false));
        var t = new Transport(s);
        t.Step();
        double sumEd = t.Faces.Sum(f => (double)t.FaceEd(f.air, f.k).X);
        double phi = 4 * Math.PI * 100;
        Check(Math.Abs(sumEd - phi) / phi < 0.01, "sum of E_d over all faces x 1 m^2 = emitted flux 4 pi I", $"{sumEd:F2} vs {phi:F2} lm");
        foreach (float rho in new[] { 0.5f, 0.8f })
        {
            var s2 = new Scene("furnace" + rho);
            ushort wall = s2.AddType(new V3(rho, rho, rho), 3);
            s2.Room(40, 40, 40, 56, 56, 56, wall);
            s2.Lights.AddRange(s.Lights);
            var t2 = new Transport(s2);
            var mean = Converge(t2, rho > 0.7f ? 160 : 80, 20, 16, 1f);
            double sumEi = mean.Values.Sum(v => (double)v.X);
            double expect = sumEd * rho / (1 - rho);
            Check(Math.Abs(sumEi - expect) / expect < 0.03, $"albedo {rho}: sum E_i = sum E_d x rho / (1 - rho) (all bounces, no energy lost or created)",
                $"{sumEi:F1} vs {expect:F1}");
            if (rho == 0.5f) furnaceHalf = t2;
        }
        return (s, furnaceHalf, (g, tag) => CompareSums(furnaceHalf, g, tag));
    }
    static Transport furnaceHalf;

    // ---- 8. sun, overhang and underground ----------------------------------------------------------
    static (Scene, Transport, Action<GpuResult, string>) SunOverhang()
    {
        Line("--- 8. sun: open ground, shadow under an overhang, sealed underground");
        var s = new Scene("sun");
        s.Fill(0, 0, 0, 127, 40, 127, 2);       // ground
        s.Fill(0, 41, 0, 127, 127, 127, 1);     // open air to the window top
        s.Fill(50, 46, 50, 70, 46, 70, 2);      // roof slab, open on all sides
        s.Fill(55, 41, 55, 65, 45, 55, 2);      // one wall under the roof
        s.Fill(80, 20, 80, 90, 25, 90, 1);      // sealed cave underground
        s.Lights.Add(Sun(0, -1, 0, 50));
        var t = new Transport(s);
        var mean = Converge(t, 120, 40);
        var open = new I3(30, 41, 30);
        Check(Rel(t.FaceEd(open, 3).X, 50f) < 0.003f, "open ground under a vertical sun: E_d = 50 lux", F(t.FaceEd(open, 3).X));
        var under = new I3(60, 41, 62);
        Check(t.FaceEd(under, 3).X == 0f, "ground under the roof: in shadow");
        Check(mean[(under, 3)].X > 0f, "but lit indirectly from the sunlit ground", F(mean[(under, 3)].X));
        int caveLit = t.Faces.Count(f => f.air.Y >= 20 && f.air.Y <= 25 && f.air.X >= 80 && f.air.X <= 90 && (t.FaceEd(f.air, f.k).Luma > 0 || t.FaceEi(f.air, f.k).Luma > 0));
        Check(caveLit == 0, "sealed cave below the sunlit ground: exactly 0");
        // Trace reconstruction (0.3.9 cubic B-spline over coplanar faces): continuous across a face boundary.
        var a1 = new I3(30, 41, 30);
        var left = t.PixelIrradiance(new V3(30.999f, 41f, 30.5f), a1, 3, out _);
        var right = t.PixelIrradiance(new V3(31.001f, 41f, 30.5f), new I3(31, 41, 30), 3, out _);
        Check(Rel(left.X, right.X) < 0.01f, "pixel irradiance is continuous across a face boundary", $"{F(left.X)} | {F(right.X)}");
        var centre = t.PixelIrradiance(new V3(30.5f, 41f, 30.5f), a1, 3, out float wsum);
        V3 expect = default;
        for (int db = -1; db <= 1; db++) for (int da = -1; da <= 1; da++)
            expect += t.FaceEi(new I3(30 + da, 41, 30 + db), 3) * (Transport.BSpline(0f, da + 1) * Transport.BSpline(0f, db + 1));
        Check(Rel(centre.X, expect.X) < 1e-5f && MathF.Abs(wsum - 1f) < 1e-6f, "pixel at a face centre: B-spline weights 1/6, 4/6, 1/6 per axis over the 3 x 3 faces", $"{F(centre.X)} vs {F(expect.X)}");
        return (s, t, (g, tag) => CompareGpu(t, g, tag, new[] { (open, 3), (under, 3) }));
    }

    // ---- 9. 0.3.8: a sun brighter than the 0.3.7 storage range -------------------------------------
    static (Scene, Transport, Action<GpuResult, string>) BrightSun()
    {
        Line("--- 9. a 1.28e6 lux sun (20 x the 0.3.7 storage range): no storage saturation");
        var s = new Scene("brightsun");
        s.Fill(0, 0, 0, 127, 40, 127, 2);
        s.Fill(0, 41, 0, 127, 127, 127, 1);
        s.Fill(50, 46, 50, 70, 46, 70, 2);
        const float lux = 1.28e6f;
        s.Lights.Add(Sun(0, -1, 0, lux));
        var t = new Transport(s);
        var mean = Converge(t, 120, 40);
        var open = new I3(30, 41, 30);
        Check(Rel(t.FaceEd(open, 3).X, lux) < 0.003f, "open ground: E_d = 1.28e6 lux (0.3.7 stored 65408)", F(t.FaceEd(open, 3).X));
        var under = new I3(60, 41, 60);
        float rho = 0.5f, ratio = mean[(under, 3)].X / lux;
        Check(t.FaceEd(under, 3).X == 0f && ratio > 0.01f && ratio < rho, "under the roof: shadowed, indirect a finite fraction of the sun", F(mean[(under, 3)].X));
        return (s, t, (g, tag) =>
        {
            CompareGpu(t, g, tag, new[] { (open, 3), (under, 3) });
            Check(g.Stats[C.GiStatSaturated] == 0 && g.Stats[C.GiStatSunFaces] > 0, $"GPU {tag}: sun-lit faces counted, none near the storage limit",
                $"sun faces {g.Stats[C.GiStatSunFaces]}, saturated {g.Stats[C.GiStatSaturated]}");
        });
    }

    // ---- 9b. 0.3.8: the live saturation diagnostic itself --------------------------------------------
    static (Scene, Transport, Action<GpuResult, string>) SunSaturation()
    {
        Line("--- 9b. a 1.28e8 lux sun (decompiled default fields): saturation is clamped and counted");
        var s = new Scene("sunsaturation");
        s.Fill(0, 0, 0, 127, 40, 127, 2);
        s.Fill(0, 41, 0, 127, 127, 127, 1);
        s.Lights.Add(Sun(0, -1, 0, 1.28e8f));
        var t = new Transport(s);
        Converge(t, 4, 1);
        var open = new I3(30, 41, 30);
        Check(t.FaceEd(open, 3).X == 65408f * Rgb9e5.Load, "open ground: E_d clamped at 8.37e6 lux (finite, no NaN or overflow)", F(t.FaceEd(open, 3).X));
        return (s, t, (g, tag) =>
        {
            CompareGpu(t, g, tag, new[] { (open, 3) });
            Check(g.Stats[C.GiStatSunFaces] == 128u * 128u && g.Stats[C.GiStatSaturated] == g.Stats[C.GiStatSunFaces],
                $"GPU {tag}: every sun-lit face is reported in the saturated lane", $"sun faces {g.Stats[C.GiStatSunFaces]}, saturated {g.Stats[C.GiStatSaturated]}");
        });
    }

    // ---- 10. 0.3.8: the game's depth rule at the exit height ----------------------------------------
    static (Scene, Transport, Action<GpuResult, string>) SkyRule()
    {
        Line("--- 10. sun sky rule: an open shaft at the surface, in the transition zone and deep underground");
        var s = new Scene("skyrule");
        s.Fill(0, 0, 0, 127, 127, 127, 2);
        s.Fill(60, 20, 60, 70, 127, 70, 1);     // vertical shaft from y 20 to the window top
        s.Lights.Add(Sun(0, -1, 0, 1000));
        // Window top (exit y = 128) at three depths: factor = saturate((128 + x) / 16 + 2).
        var results = new List<float>();
        foreach (float x in new[] { 0f, -128f - 24f, -400f })
        {
            s.Sky = new[] { x, 1f / 16f, 2f, 1f };
            var t = new Transport(s);
            t.Step();
            results.Add(t.FaceEd(new I3(65, 20, 65), 3).X);
        }
        Check(Rel(results[0], 1000f) < 0.003f, "shaft floor with the window top at the surface: full sun", F(results[0]));
        Check(Rel(results[1], 500f) < 0.003f, "window top in the transition zone (factor 0.5): half the sun", F(results[1]));
        Check(results[2] == 0f, "window top 300 blocks deep: no sun (the ray leaves the window into rock)", F(results[2]));
        s.Sky = new[] { -128f - 24f, 1f / 16f, 2f, 1f };
        var t2 = new Transport(s);
        Converge(t2, 60, 10);
        return (s, t2, (g, tag) => CompareGpu(t2, g, tag, new[] { (new I3(65, 20, 65), 3), (new I3(60, 30, 65), 1) }));
    }

    // ---- 11. 0.3.8: sunlight through an open doorway, independent of any player room -----------------
    static (Scene, Transport, Action<GpuResult, string>) Doorway()
    {
        Line("--- 11. doorway: sun enters through the opening, walls and roof block it, a sealed room stays dark");
        var s = new Scene("doorway");
        s.Fill(0, 0, 0, 127, 40, 127, 2);        // ground
        s.Fill(0, 41, 0, 127, 127, 127, 1);      // open air
        s.Room(40, 40, 40, 60, 50, 60, 2);       // closed building, interior air x 41..59, y 41..49, z 41..59
        s.Fill(48, 41, 40, 52, 46, 40, 1);       // doorway 5 wide, 6 high in the -z wall
        s.Room(80, 40, 80, 90, 48, 90, 2);       // sealed room next to it
        s.Sky = new[] { 0f, 1f / 16f, 2f, 1f };  // window top at the surface
        s.Lights.Add(Sun(0f, -0.6f, 0.8f, 1000)); // sun low in the -z sky, shining in +z through the doorway
        var t = new Transport(s);
        var mean = Converge(t, 150, 50);
        var patch = new I3(50, 41, 43);           // floor just inside the doorway
        var back = new I3(50, 41, 57);            // floor at the back of the room
        var roofIn = new I3(50, 49, 50);          // ceiling inside
        float e = t.FaceEd(patch, 3).X;
        Check(Rel(e, 1000f * 0.6f) < 0.003f, "floor inside the doorway: direct sun E_d = E cos(theta)", F(e));
        Check(t.FaceEd(back, 3).X == 0f && mean[(back, 3)].X > 0f, "back of the room: no direct sun, but indirect light from the sunlit patch", F(mean[(back, 3)].X));
        Check(t.FaceEd(roofIn, 2).X == 0f && mean[(roofIn, 2)].X > 0f, "ceiling inside: shadowed by the roof, lit indirectly", F(mean[(roofIn, 2)].X));
        int sealedLit = t.Faces.Count(f => f.air.X > 80 && f.air.X < 90 && f.air.Z > 80 && f.air.Z < 90 && f.air.Y > 40 && f.air.Y < 48 &&
            (t.FaceEd(f.air, f.k).Luma > 0 || t.FaceEi(f.air, f.k).Luma > 0));
        Check(sealedLit == 0, "sealed room in the same sunlight: exactly 0");
        return (s, t, (g, tag) => CompareGpu(t, g, tag, new[] { (patch, 3), (back, 3), (roofIn, 2) }));
    }

    // ---- 12. 0.3.8: rectangle area light ---------------------------------------------------------------
    static (Scene, Transport, Action<GpuResult, string>) Rectangle()
    {
        Line("--- 12. rectangle area light (one-sided Lambert emitter, I = L x width x height)");
        var s = new Scene("rect");
        s.Room(40, 40, 40, 60, 60, 60, 2);
        float L = 200f, w = 1f, h = 0.5f;
        s.Lights.Add(GiLightMath.Pack(GiLightMath.Rect, 50.5f, 50.5f, 50.5f, L * w * h, L * w * h, L * w * h, 30, 0, -1, 0, 0, 0, true));
        var t = new Transport(s);
        Converge(t, 60, 10);
        var floor = new I3(50, 41, 50);
        float d = 50.5f - 41.001f, d2 = d * d, win = 1f - (d2 / 900f) * (d2 / 900f);
        float analytic = L * w * h / d2 * win * win;
        Check(Rel(t.FaceEd(floor, 3).X, analytic) < 0.003f, "floor below the rectangle: E = L w h / d^2", $"{F(t.FaceEd(floor, 3).X)} vs {F(analytic)}");
        Check(t.FaceEd(new I3(50, 59, 50), 2).X == 0f, "ceiling behind the emitting side: no direct light");
        return (s, t, (g, tag) => CompareGpu(t, g, tag, new[] { (floor, 3) }));
    }

    // ---- GPU ----------------------------------------------------------------------------------------
    static void GpuRuns(List<(Scene scene, Transport cpu, Action<GpuResult, string> check)> scenes, string exe, string dxbc, string work)
    {
        Line("--- GPU: the compiled PhxGiClear / PhxGiDirect / PhxGiGather (FXC cs_5_0 /O3) on this machine's GPU via D3D11");
        Directory.CreateDirectory(work);
        foreach (var (scene, cpu, check) in scenes)
        {
            // Same frame count, rays and alpha as the CPU run (same hash sequence per frame).
            var g = GpuHarness.Run(exe, dxbc, work, scene, cpu.Rays, cpu.MaxT, cpu.Alpha, (int)cpu.Frame, out string info);
            Line($"gpu {scene.Name}: {info}");
            if (g == null) { Check(false, "GPU run " + scene.Name); continue; }
            check(g, scene.Name);
        }
        var perf = PerfScene();
        foreach (int rays in new[] { 4, 8, 12 })
        {
            var g = GpuHarness.Run(exe, dxbc, work, perf, rays, 32f, 0.13f, 60, out string info);
            Line($"gpu perf rays={rays}: {info}");
            Check(g != null && g.DirectMs + g.GatherMs < 4.0, $"synthetic dense cave window, {rays} rays: direct + gather GPU time < 4 ms",
                g == null ? "" : $"{g.DirectMs:F3} + {g.GatherMs:F3} ms, {g.Stats[C.GiStatFaces]} faces, {perf.Lights.Count} lights");
        }
    }

    // ---- 14. 0.3.9 near-field injection: E_d = mean irradiance over the face -----------------------
    // Brute force: mean over an M x M grid of I x cos / d^2 x window^2 x spot^2 (x visibility per sample).
    static V3 BruteFace(Transport t, I3 air, int k, float[] l, int m, bool shadows)
    {
        var dk = Transport.Dir(k); var n = new V3(-dk.X, -dk.Y, -dk.Z);
        var lp = new V3(l[0], l[1], l[2]); int type = (int)(l[3] + 0.5f);
        var target = new I3((int)MathF.Floor(l[0]), (int)MathF.Floor(l[1]), (int)MathF.Floor(l[2]));
        double sum = 0;
        for (int j = 0; j < m; j++) for (int i = 0; i < m; i++)
        {
            var q = Transport.FacePoint(air, k, (i + 0.5f) / m, (j + 0.5f) / m);
            var v = lp - q; double d2 = V3.Dot(v, v); float d = MathF.Sqrt((float)d2); var L = v * (1f / d);
            double cos = V3.Dot(n, L);
            if (cos <= 0 || d2 >= l[7] * l[7]) continue;
            double win = Math.Clamp(l[14] - (d2 * l[13]) * (d2 * l[13]), 0, 1), a = win * win / d2;
            if (type == 1) { double sp = Math.Clamp(V3.Dot(L * -1f, new V3(l[8], l[9], l[10])) * l[11] + l[12], 0, 1); a *= sp * sp; }
            if (shadows && t.March(q, L, air, d, target, 2 * Transport.N).Kind != 0) continue;
            sum += cos * a;
        }
        return new V3(l[4], l[5], l[6]) * (float)(sum / (m * m));
    }

    static (Scene, Transport, Action<GpuResult, string>) NearField()
    {
        Line("--- 14. 0.3.9 near-field injection: face E_d is the mean irradiance over the 1 m2 face");
        var s = new Scene("nearfield");
        s.Fill(30, 30, 30, 70, 50, 70, 2);
        s.Fill(40, 41, 40, 60, 48, 60, 1);         // cave room, rock albedo 0.5
        s.Fill(52, 41, 52, 52, 41, 52, 2);         // one block on the floor: partial shadows
        var t = new Transport(s);
        var floor = new I3(50, 41, 50);
        // a. single lights against the brute-force mean (no occluder in reach): heights and offsets.
        float worst = 0, worstOld = 0, oldAt02 = 0, worstBright = 0; int cases = 0;
        foreach (var h in new[] { 0.05f, 0.1f, 0.2f, 0.4f, 0.7f, 1.0f, 1.5f, 1.9f })
            foreach (var (ox, oz) in new[] { (0f, 0f), (0.3f, -0.1f), (0.45f, 0.45f), (0.8f, 0.2f), (-1.2f, 0.6f) })
                foreach (var range in new[] { 0.5f, 3f, 30f })
                {
                    var l = PointLight(50.5f + ox, 41.001f + h, 50.5f + oz, 100, 100, 100, range);
                    float exact = BruteFace(t, floor, 3, l, 400, false).X;
                    float near = t.LightNear(floor, 3, l, out _, out _).X;
                    float old = t.LightAt(floor, 3, Transport.FacePoint(floor, 3, 0.5f, 0.5f), l, out _, out _).X;
                    cases++;
                    // error budget: 2.5 % of the exact mean or 0.005 x I (0.5 lux for I = 100 cd)
                    worst = MathF.Max(worst, MathF.Abs(near - exact) / (0.025f * exact + 0.5f));
                    if (exact > 10f) worstBright = MathF.Max(worstBright, Rel(near, exact));
                    if (exact < 1e-3f) continue;
                    if (old > 0) worstOld = MathF.Max(worstOld, old / exact);
                    if (h == 0.2f && ox == 0f && oz == 0f && range == 0.5f) oldAt02 = old / exact;
                }
        Check(worst <= 1f, $"{cases} point lights 0.05 .. 1.9 m above a face, 5 offsets, range 0.5 / 3 / 30 m: near-field E_d = brute-force face mean within 2.5 % or 0.005 I",
            $"worst {F(worst)} of the budget; faces above 10 lux worst rel {F(worstBright)}");
        Line($"  0.3.8 centre value / exact face mean: up to {F(worstOld)}x; robot-like red light (range 0.5 m) 0.2 m above the face: {F(oldAt02)}x");
        Check(worstOld > 5f, "the 0.3.8 centre evaluation overstated near lights by more than 5x (the defect being fixed)");
        // b. spot lights near the floor.
        float worstSpot = 0;
        foreach (var h in new[] { 0.15f, 0.5f, 1.2f })
            foreach (var (fx, fz) in new[] { (0f, 0f), (0.6f, 0f), (0f, -0.9f) })
            {
                var l = SpotLight(50.5f, 41.001f + h, 50.5f, 400, 400, 400, 15, fx, -1, fz, 60f, 40f);
                float exact = BruteFace(t, floor, 3, l, 400, false).X, near = t.LightNear(floor, 3, l, out _, out _).X;
                if (exact > 1e-3f) worstSpot = MathF.Max(worstSpot, Rel(near, exact));
            }
        Check(worstSpot < 0.02f, "spot lights 0.15 .. 1.2 m above a face, 3 directions: near-field E_d = brute-force mean within 2 %", "worst rel " + F(worstSpot));
        // c. partial shadow: a light beside the block shades part of the neighbouring floor face.
        var shadeFace = new I3(53, 41, 52);
        var ls = PointLight(53.5f, 42.9f, 52.5f, 100, 100, 100, 10);   // above the face: nothing in between
        float withSh = BruteFace(t, shadeFace, 3, ls, 200, true).X, noSh = BruteFace(t, shadeFace, 3, ls, 200, false).X;
        var ln = PointLight(51.6f, 41.4f, 53.6f, 100, 100, 100, 10);   // low, beside the block: part of (53,41,52) hidden
        float b1 = BruteFace(t, shadeFace, 3, ln, 200, true).X, b0 = BruteFace(t, shadeFace, 3, ln, 200, false).X, q1 = t.LightNear(shadeFace, 3, ln, out _, out _).X;
        Line($"  partial shadow: brute force visible {F(b1)} of unshadowed {F(b0)} lux; quadrant estimate {F(q1)} lux (0.3.8: one centre ray, all or nothing)");
        Check(b1 < 0.95f * b0 && q1 > 0f && q1 < b0 && MathF.Abs(q1 - b1) < 0.10f * b0, "partially shadowed face: quadrant shadow rays give a fractional E_d within 10 % of the unshadowed value from the per-sample truth", F(MathF.Abs(q1 - b1) / b0));
        Check(Rel(t.LightNear(shadeFace, 3, ls, out _, out _).X, withSh) < 0.02f && withSh == noSh, "light above the block, nothing shading: quadrant result = brute force");
        // d. continuity through the blend band (2 .. 3 m): no step anywhere along a height sweep.
        float maxJump = 0, prev = -1;
        for (int i = 0; i <= 300; i++)
        {
            float h = 1.0f + i * 0.01f;
            var l = PointLight(50.9f, 41.001f + h, 50.3f, 100, 100, 100, 30);
            float e = t.LightFace(floor, 3, l, out _, out _).X;
            if (prev > 0) maxJump = MathF.Max(maxJump, MathF.Abs(MathF.Log(e / prev)));
            prev = e;
        }
        Check(maxJump < 0.025f, "height sweep 1 .. 4 m in 1 cm steps: E_d changes smoothly (max |d ln E| per cm < 2.5 %, inverse square ~2 %)", "max " + F(maxJump));
        // e. far faces unchanged: beyond 3 m the 0.3.8 centre value bit for bit.
        var lf = PointLight(50.5f, 41.001f + 3.5f, 50.5f, 100, 100, 100, 30);
        Check(t.LightFace(floor, 3, lf, out _, out _).X == t.LightAt(floor, 3, Transport.FacePoint(floor, 3, 0.5f, 0.5f), lf, out _, out _).X, "beyond 3 m: identical to the 0.3.8 centre value");
        // f. scene for the GPU: the robot's red light 0.2 m from a wall, a spot near the floor, a light by the block.
        s.Lights.Add(PointLight(40.2f, 44.5f, 50.5f, 47.7f, 0f, 0f, 0.5f));
        s.Lights.Add(SpotLight(45.5f, 41.4f, 45.5f, 179f, 171f, 179f, 15f, 0.3f, -1f, 0.2f, 60f, 40f));
        s.Lights.Add(ln);
        var mean = Converge(t, 120, 40);
        var wall = new I3(40, 44, 50); // the face whose 0.3.8 centre value was ~6x too hot ((39,44,50) solid, k1)
        float flux = BruteFace(t, wall, 1, s.Lights[0], 400, true).X, got = t.FaceEd(wall, 1).X;
        Check(Rel(got, flux) < 0.02f, "red 0.5 m light 0.2 m from the wall: wall face E_d = exact mean (energy of a 10 cm spot spread over 1 m2, not 6x)", $"{F(got)} vs {F(flux)} lux");
        return (s, t, (g, tag) => CompareGpu(t, g, tag, new[] { (wall, 1), (new I3(45, 41, 45), 3), (shadeFace, 3) }));
    }

    // ---- 16. 0.3.9 light selection hysteresis (GiLightMath.SelectionKey, as GiLights.Update uses it) ------
    static void Selection()
    {
        Line("--- 16. 0.3.9 stable light selection at the GiMaxLights boundary");
        Check(C.GiMaxLights == 64, "GiMaxLights = 64 (the game's Default PointLightPool budget)", C.GiMaxLights.ToString());
        // 70 candidates; lights 60..69 have keys oscillating +-20 % frame to frame around the same value.
        int Swaps(bool hysteresis)
        {
            var sel = new HashSet<int>(); int swaps = 0;
            var rnd = new Random(11);
            for (int frame = 0; frame < 200; frame++)
            {
                var c = new List<(float key, int id)>();
                for (int i = 0; i < 70; i++)
                {
                    float key = i < 60 ? 1000f - i : 10f * (1f + 0.2f * (2f * (float)rnd.NextDouble() - 1f));
                    c.Add((hysteresis ? GiLightMath.SelectionKey(key, sel.Contains(i)) : key, i));
                }
                c.Sort((a, b) => b.key.CompareTo(a.key));
                var next = new HashSet<int>(c.Take(C.GiMaxLights).Select(x => x.id));
                if (frame > 0) swaps += next.Count(id => !sel.Contains(id));
                sel = next;
            }
            return swaps;
        }
        int before = Swaps(false), after = Swaps(true);
        Check(before > 100 && after == 0, "lights of similar weight at the cap boundary: 0.3.8 swapped them constantly, 0.3.9 keeps the selection", $"swaps over 200 frames: {before} -> {after}");
        // A clearly stronger newcomer still replaces the weakest selected light.
        Check(GiLightMath.SelectionKey(10f, true) < 25f && GiLightMath.SelectionKey(25f, false) == 25f, "a newcomer more than 2x stronger replaces a kept light");
        Check(GiLightMath.SelectionKey(float.MaxValue, true) == float.MaxValue && GiLightMath.SelectionKey(float.NaN, true) == 0f, "the sun keeps rank 1; a NaN key ranks last");
    }

    // ---- 15. 0.3.9 reconstruction: no leak through a 1-block wall, linear fields reproduced -------------
    static void Reconstruction()
    {
        Line("--- 15. 0.3.9 screen reconstruction (cubic B-spline over 4-connected coplanar faces)");
        var s = new Scene("recon");
        s.Fill(0, 0, 0, 127, 40, 127, 2);
        s.Fill(0, 41, 0, 127, 127, 127, 1);
        s.Fill(50, 41, 20, 50, 45, 80, 2);       // 1-block wall on the floor, x = 50
        var t = new Transport(s);
        // lit floor east of the wall, dark floor west of it (synthetic E_i)
        foreach (var (a, k) in t.Faces) if (k == 3 && a.Y == 41) t.Ei[t.FaceIndex(a, k)] = Rgb9e5.Pack(a.X > 50 ? new V3(100, 100, 100) : default);
        float leak = 0;
        for (float x = 49.0f; x < 50f; x += 0.05f) leak = MathF.Max(leak, t.PixelIrradiance(new V3(x, 41f, 50.5f), new I3(49, 41, 50), 3, out _).X);
        Check(leak == 0f, "floor beside a 1-block wall: nothing from the coplanar lit floor 2 faces away on the other side", F(leak));
        // diagonal gap: an L corner must not pass light diagonally either
        s.Fill(60, 41, 60, 60, 45, 70, 2); s.Fill(60, 41, 60, 70, 45, 60, 2);
        var t2 = new Transport(s);
        foreach (var (a, k) in t2.Faces) if (k == 3 && a.Y == 41) t2.Ei[t2.FaceIndex(a, k)] = Rgb9e5.Pack(a.X > 60 && a.Z > 60 ? new V3(100, 100, 100) : default);
        float diag = t2.PixelIrradiance(new V3(59.95f, 41f, 59.95f), new I3(59, 41, 59), 3, out _).X; // patch reaches (61, 61) inside
        Check(diag == 0f, "outside an L-shaped wall corner: nothing from the lit inside floor diagonally across the corner", F(diag));
        // linear gradient reproduced exactly (away from edges)
        var t3 = new Transport(s);
        foreach (var (a, k) in t3.Faces) if (k == 3 && a.Y == 41) t3.Ei[t3.FaceIndex(a, k)] = Rgb9e5.Pack(new V3(10 + a.X * 0.5f, 10 + a.X * 0.5f, 10 + a.X * 0.5f));
        float worst = 0;
        for (float x = 20.0f; x < 30f; x += 0.1f)
        {
            var e = t3.PixelIrradiance(new V3(x, 41f, 30.3f), new I3((int)MathF.Floor(x), 41, 30), 3, out _).X;
            worst = MathF.Max(worst, Rel(e, 10 + (x - 0.5f) * 0.5f));
        }
        Check(worst < 0.004f, "linear irradiance gradient reproduced (B-spline reproduces linear fields; RGB9E5 rounding)", "worst rel " + F(worst));
    }

    static void CompareGpu(Transport cpu, GpuResult g, string tag, (I3 air, int k)[] probes)
    {
        int n = 0; float worstEd = 0;
        foreach (var (a, k) in cpu.Faces)
        {
            var c = cpu.FaceEd(a, k); var q = Rgb9e5.Unpack(g.Ed[cpu.FaceIndex(a, k)]);
            float m = MathF.Max(c.Luma, 1e-3f);
            worstEd = MathF.Max(worstEd, MathF.Abs(c.Luma - q.Luma) / m); n++;
        }
        Check(worstEd < 0.004f, $"GPU {tag}: E_d of all {n} faces equals the CPU mirror", "worst rel " + F(worstEd));
        double sc = cpu.Faces.Sum(f => (double)cpu.FaceEi(f.air, f.k).Luma), sg = cpu.Faces.Sum(f => (double)Rgb9e5.Unpack(g.Ei[cpu.FaceIndex(f.air, f.k)]).Luma);
        Check(sc == 0 && sg == 0 || Math.Abs(sc - sg) / Math.Max(sc, 1e-9) < 0.04, $"GPU {tag}: total E_i within 4 % of the CPU mirror", $"{sg:G5} vs {sc:G5}");
        foreach (var (a, k) in probes)
        {
            var c = cpu.FaceEi(a, k); var q = Rgb9e5.Unpack(g.Ei[cpu.FaceIndex(a, k)]);
            Check(c.Luma == 0 && q.Luma == 0 || Rel(q.Luma, c.Luma) < 0.15f, $"GPU {tag}: probe {a} k{k} E_i within 15 % (single frame)", $"{F(q.Luma)} vs {F(c.Luma)}");
        }
    }
    static void CompareZero(Transport cpu, GpuResult g, string tag, Func<I3, bool> region)
    {
        int faces = 0, nonzero = 0, lit = 0;
        foreach (var (a, k) in cpu.Faces)
        {
            int i = cpu.FaceIndex(a, k);
            if (region(a)) { faces++; if (g.Ed[i] != 0 || g.Ei[i] != 0) nonzero++; }
            else if (g.Ed[i] != 0 || g.Ei[i] != 0) lit++;
        }
        Check(lit > 0 && faces > 0 && nonzero == 0, $"GPU {tag}: dark region exactly 0 on the GPU too", $"{faces} dark faces, {lit} lit faces elsewhere");
    }
    static void CompareSums(Transport cpu, GpuResult g, string tag)
    {
        double ed = cpu.Faces.Sum(f => (double)Rgb9e5.Unpack(g.Ed[cpu.FaceIndex(f.air, f.k)]).X);
        double ei = cpu.Faces.Sum(f => (double)Rgb9e5.Unpack(g.Ei[cpu.FaceIndex(f.air, f.k)]).X);
        Check(Math.Abs(ei - ed) / ed < 0.04, $"GPU {tag}: albedo 0.5 closed room, sum E_i = sum E_d (energy)", $"{ei:F1} vs {ed:F1}");
    }

    // Dense synthetic cave window (about 65 % solid like the logged 0.3.6 window), 12 lights + sun.
    // 0.3.9 interleaved A/B: the dense cave window with 64 point lights (half of them 0.3 m from a block
    // face) + sun, 8 rays, 0.3.8 and 0.3.9 kernels alternating (another process may share the GPU).
    static int PerfAB(string exe, string dxbcNew, string dxbcOld, string work)
    {
        var s = PerfScene64(out int placed);
        Line($"perf A/B: dense cave window, {placed} point lights (half 0.3 m from a face, a quarter with range 0.5 m) + sun, 8 rays, 60 frames per run");
        var dN = new List<double>(); var gN = new List<double>(); var dO = new List<double>(); var gO = new List<double>();
        for (int rep = 0; rep < 5; rep++)
        {
            var o = GpuHarness.Run(exe, dxbcOld, work, s, 8, 32f, 0.13f, 60, out string io); Line("  0.3.8: " + io);
            var n = GpuHarness.Run(exe, dxbcNew, work, s, 8, 32f, 0.13f, 60, out string inew); Line("  0.3.9: " + inew);
            if (o != null) { dO.Add(o.DirectMs); gO.Add(o.GatherMs); }
            if (n != null) { dN.Add(n.DirectMs); gN.Add(n.GatherMs); }
        }
        double Med(List<double> v) { if (v.Count == 0) return double.NaN; var a = v.OrderBy(x => x).ToArray(); return a[a.Length / 2]; }
        Line($"perf A/B medians: direct 0.3.8 {Med(dO):F3} ms (max 32 lights), 0.3.9 {Med(dN):F3} ms (64 lights, near field); gather 0.3.8 {Med(gO):F3} ms, 0.3.9 {Med(gN):F3} ms");
        return dN.Count == 5 && dO.Count == 5 ? 0 : 1;
    }

    // 0.3.10 GI Quality cost: the dense cave window with 64 point lights + sun, every ray level, five rounds
    // with the levels interleaved (median per level; another process may share the GPU).
    static int RaySweep(string exe, string dxbc, string work)
    {
        var s = PerfScene64(out int placed);
        Line($"ray sweep: dense cave window, {placed} point lights + sun, 60 frames per run, levels interleaved, 5 rounds");
        var g = C.GiRayLevels.ToDictionary(r => r, r => new List<double>()); var d = C.GiRayLevels.ToDictionary(r => r, r => new List<double>());
        uint faces = 0;
        for (int rep = 0; rep < 5; rep++)
            foreach (int rays in C.GiRayLevels)
            {
                var n = GpuHarness.Run(exe, dxbc, work, s, rays, 32f, 0.13f, 60, out string info); Line($"  {rays} rays: " + info);
                if (n != null) { g[rays].Add(n.GatherMs); d[rays].Add(n.DirectMs); faces = n.Stats[C.GiStatFaces]; }
            }
        double Med(List<double> v) { if (v.Count == 0) return double.NaN; var a = v.OrderBy(x => x).ToArray(); return a[a.Length / 2]; }
        Line($"ray sweep medians ({faces} receiving faces): " + string.Join("; ", C.GiRayLevels.Select(r => $"{r} rays gather {Med(g[r]):F3} ms (direct {Med(d[r]):F3})")));
        return C.GiRayLevels.All(r => g[r].Count == 5) ? 0 : 1;
    }

    // 0.3.12 filter cost: the dense cave window with 64 point lights + sun, 64 and 128 rays, gather with and without
    // GI Stability (60 fps, 50 %) and PhxGiSmooth at 50 % / 100 % Softness, five interleaved rounds (median).
    static int FilterCost(string exe, string dxbc, string work)
    {
        var s = PerfScene64(out int placed);
        float alpha = C.GiBaseAlpha(1 / 60.0), stable = C.GiStableAlpha(1 / 60.0, 50);
        Line($"filter cost: dense cave window, {placed} point lights + sun, 60 frames per run, 5 interleaved rounds; alpha {F(alpha)}, stable alpha {F(stable)}");
        var cases = new List<(string name, int rays, Filters f)>();
        foreach (int rays in new[] { 64, 128 })
        {
            cases.Add(($"{rays} rays, 0.3.11 path", rays, null));
            cases.Add(($"{rays} rays, Stability 50 %", rays, new Filters { StableAlpha = stable }));
            cases.Add(($"{rays} rays, Stability 50 % + Softness 50 %", rays, new Filters { StableAlpha = stable, Sigma = C.GiSoftSigma(50) }));
            cases.Add(($"{rays} rays, Stability 50 % + Softness 100 %", rays, new Filters { StableAlpha = stable, Sigma = C.GiSoftSigma(100) }));
        }
        var gather = cases.Select(_ => new List<double>()).ToArray(); var smooth = cases.Select(_ => new List<double>()).ToArray();
        uint faces = 0;
        for (int rep = 0; rep < 5; rep++)
            for (int i = 0; i < cases.Count; i++)
            {
                var g = GpuHarness.Run(exe, dxbc, work, s, cases[i].rays, 32f, alpha, 60, out string info, null, cases[i].f);
                Line($"  {cases[i].name}: {info}");
                if (g == null) continue;
                gather[i].Add(g.GatherMs); if (g.SmoothMs >= 0) smooth[i].Add(g.SmoothMs); faces = g.Stats[C.GiStatFaces];
            }
        double Med(List<double> v) { if (v.Count == 0) return double.NaN; var a = v.OrderBy(x => x).ToArray(); return a[a.Length / 2]; }
        Line($"filter cost medians ({faces} receiving faces):");
        for (int i = 0; i < cases.Count; i++) Line($"  {cases[i].name}: gather {Med(gather[i]):F3} ms" + (smooth[i].Count > 0 ? $", smooth {Med(smooth[i]):F3} ms" : ""));
        return gather.All(x => x.Count == 5) ? 0 : 1;
    }

    static Scene PerfScene64(out int placed)
    {
        var s = PerfScene();
        s.Lights.RemoveAll(l => (int)(l[3] + 0.5f) == GiLightMath.Point);
        var rnd = new Random(5);
        placed = 0;
        while (placed < 64)
        {
            int x = rnd.Next(8, 120), y = rnd.Next(8, 100), z = rnd.Next(8, 120);
            if (s.Type(new I3(x, y, z)) != 1) continue;
            float px = x + 0.5f, py = y + 0.5f, pz = z + 0.5f;
            if (placed % 2 == 0)
            {
                // next to a solid neighbour: move to 0.3 m from that face
                bool done = false;
                foreach (var (dx, dy, dz) in new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) })
                    if (!done && s.Type(new I3(x + dx, y + dy, z + dz)) == 2) { px += dx * 0.2f; py += dy * 0.2f; pz += dz * 0.2f; done = true; }
                if (!done) continue;
            }
            s.Lights.Insert(0, PointLight(px, py, pz, 200, 180, 160, placed % 4 == 0 ? 0.5f : 12f));
            placed++;
        }
        return s;
    }

    static Scene PerfScene()
    {
        var s = new Scene("perf");
        var rnd = new Random(3);
        var noise = new float[17, 17, 17];
        for (int i = 0; i < 17; i++) for (int j = 0; j < 17; j++) for (int k = 0; k < 17; k++) noise[i, j, k] = (float)rnd.NextDouble();
        float Sample(float x, float y, float z)
        {
            int ix = (int)x, iy = (int)y, iz = (int)z; float fx = x - ix, fy = y - iy, fz = z - iz;
            float L(int a, int b, int c) => noise[Math.Min(ix + a, 16), Math.Min(iy + b, 16), Math.Min(iz + c, 16)];
            float x00 = L(0, 0, 0) + (L(1, 0, 0) - L(0, 0, 0)) * fx, x10 = L(0, 1, 0) + (L(1, 1, 0) - L(0, 1, 0)) * fx;
            float x01 = L(0, 0, 1) + (L(1, 0, 1) - L(0, 0, 1)) * fx, x11 = L(0, 1, 1) + (L(1, 1, 1) - L(0, 1, 1)) * fx;
            return (x00 + (x10 - x00) * fy) + ((x01 + (x11 - x01) * fy) - (x00 + (x10 - x00) * fy)) * fz;
        }
        for (int z = 0; z < 128; z++) for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++)
            s.Types[Scene.Linear(x, y, z)] = (ushort)(y > 100 ? 1 : Sample(x / 8f, y / 8f, z / 8f) < 0.42f ? 1 : 2);
        for (int i = 0; i < 12; i++) s.Lights.Add(PointLight(20 + 8 * i, 60, 64, 200, 180, 160, 24));
        s.Lights.Add(Sun(0.3f, -1, 0.2f, 50));
        return s;
    }
}
