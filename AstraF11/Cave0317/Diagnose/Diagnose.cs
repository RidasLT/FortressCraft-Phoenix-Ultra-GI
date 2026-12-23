using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PhoenixUltraGI;
using PhoenixUltraGI.Reference;
using C = InferSSD.PhoenixUltraGI.Shaders.PhoenixShaderContract;

// Phoenix Ultra GI 0.3.7 root-cause diagnostics. Every number below comes from the production
// PhxGiClear / PhxGiDirect / PhxGiGather kernels (FXC cs_5_0 /O3 DXBC of Cave037/PhoenixUltraGI)
// executed on this machine's GPU by GpuHarness.exe. The CPU code only builds scenes and indexes faces.
//   Diagnose <GpuHarness.exe> <dxbcDir> <workDir> <report.txt>
static class Diagnose
{
    static readonly List<string> log = new List<string>();
    static int pass, fail;
    static string exe, dxbc, work;
    static void Line(string s) { Console.WriteLine(s); log.Add(s); }
    static void Check(bool ok, string name, string detail = "")
    {
        if (ok) pass++; else fail++;
        Line((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? "  " + detail : ""));
    }
    static string F(double v) => v.ToString("G4", System.Globalization.CultureInfo.InvariantCulture);
    static string P(double v) => (100 * v).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " %";

    static float[] PointLight(float x, float y, float z, float r, float g, float b, float range) =>
        GiLightMath.Pack(GiLightMath.Point, x, y, z, r, g, b, range, 0, 0, 1, 0, 0, true);
    static float[] SpotLight(float x, float y, float z, float r, float g, float b, float range, float fx, float fy, float fz, float angle, float inner) =>
        GiLightMath.Pack(GiLightMath.Spot, x, y, z, r, g, b, range, fx, fy, fz, angle, inner, true);

    static GpuResult Gpu(Scene s, int rays, float maxT, float alpha, int frames)
    {
        var g = GpuHarness.Run(exe, dxbc, work, s, rays, maxT, alpha, frames, out string info);
        Line($"  gpu {s.Name}: {info}");
        if (g == null) throw new InvalidOperationException("GPU run failed: " + s.Name);
        return g;
    }
    static V3 Ed(GpuResult g, Transport t, I3 a, int k) => Rgb9e5.Unpack(g.Ed[t.FaceIndex(a, k)]);
    static V3 Ei(GpuResult g, Transport t, I3 a, int k) => Rgb9e5.Unpack(g.Ei[t.FaceIndex(a, k)]);

    static int Main(string[] args)
    {
        if (args.Length != 4) { Console.Error.WriteLine("usage: Diagnose <GpuHarness.exe> <dxbcDir> <workDir> <report.txt>"); return 2; }
        exe = args[0]; dxbc = args[1]; work = args[2];
        Directory.CreateDirectory(work);
        Line("Phoenix Ultra GI 0.3.7 root-cause diagnostics " + DateTime.UtcNow.ToString("o"));
        RgbChannels();
        ColouredSurfaces();
        AlbedoSweep();
        TraceDistance();
        Line($"TOTAL pass={pass} fail={fail}");
        File.WriteAllLines(args[3], log);
        return fail == 0 ? 0 : 1;
    }

    // ---- D1: controlled white, red, green and blue lights on a neutral (0.5) closed room ------------
    static void RgbChannels()
    {
        Line("--- D1. RGB channel mapping: white, red, green, blue point light, neutral grey room (albedo 0.5)");
        var cases = new (string name, float r, float g, float b)[] { ("white", 100, 100, 100), ("red", 100, 0, 0), ("green", 0, 100, 0), ("blue", 0, 0, 100) };
        float d = 44.5f - 41.001f, d2 = d * d, window = 1f - (d2 / 900f) * (d2 / 900f), analytic = 100f / d2 * window * window;
        foreach (var c in cases)
        {
            var s = new Scene("rgb-" + c.name);
            s.Room(40, 40, 40, 60, 60, 60, 2);
            s.Lights.Add(PointLight(50.5f, 44.5f, 50.5f, c.r, c.g, c.b, 30));
            var t = new Transport(s);
            var g = Gpu(s, 16, 32f, 1f, 80);
            var floor = Ed(g, t, new I3(50, 41, 50), 3);
            var ceil = Ei(g, t, new I3(50, 59, 50), 2);
            float[] want = { c.r / 100f, c.g / 100f, c.b / 100f };
            bool exact = true;
            for (int ch = 0; ch < 3; ch++) exact &= MathF.Abs(floor[ch] - want[ch] * analytic) <= MathF.Max(want[ch] * analytic, 1e-6f) * 0.004f;
            Check(exact, $"{c.name}: floor E_d per channel = colour x I / d^2", $"{floor} vs {F(analytic)} x ({want[0]}, {want[1]}, {want[2]})");
            // Cross-talk: a channel the light does not emit must stay exactly 0 in every face, direct and indirect.
            int leaks = 0; double[] sumEd = new double[3], sumEi = new double[3];
            foreach (var (a, k) in t.Faces)
            {
                var e = Ed(g, t, a, k); var i = Ei(g, t, a, k);
                for (int ch = 0; ch < 3; ch++)
                {
                    sumEd[ch] += e[ch]; sumEi[ch] += i[ch];
                    if (want[ch] == 0f && (e[ch] != 0f || i[ch] != 0f)) leaks++;
                }
            }
            Check(leaks == 0, $"{c.name}: no energy in channels the light does not emit (all {t.Faces.Count} faces, E_d and E_i)", $"{leaks} non-zero");
            for (int ch = 0; ch < 3; ch++)
                if (want[ch] > 0f)
                    Check(Math.Abs(sumEi[ch] / sumEd[ch] - 1.0) < 0.03, $"{c.name}: channel {"RGB"[ch]} closed room albedo 0.5, sum E_i / sum E_d = rho / (1 - rho) = 1",
                        F(sumEi[ch] / sumEd[ch]));
            Line($"  {c.name}: ceiling E_i (no direct light there) = {ceil}");
        }
    }

    // ---- D1b: white light, red / green / blue floor: the bounce takes the floor colour ----------------
    static void ColouredSurfaces()
    {
        Line("--- D1b. white spot down onto a red, green or blue floor; ceiling outside the cone (indirect only)");
        var floors = new (string name, V3 rho, int ch)[] { ("red", new V3(0.6f, 0.05f, 0.05f), 0), ("green", new V3(0.05f, 0.6f, 0.05f), 1), ("blue", new V3(0.05f, 0.05f, 0.6f), 2) };
        foreach (var f in floors)
        {
            var s = new Scene("floor-" + f.name);
            s.Room(40, 40, 40, 60, 60, 60, s.AddType(new V3(0.1f, 0.1f, 0.1f), 3)); // dark neutral walls
            ushort floorType = s.AddType(f.rho, 3);
            s.Fill(41, 40, 41, 59, 40, 59, floorType);
            s.Lights.Add(SpotLight(50.5f, 58.5f, 50.5f, 400, 400, 400, 40, 0, -1, 0, 40f, 80f));
            var t = new Transport(s);
            var g = Gpu(s, 16, 32f, 1f, 60);
            var ceil = Ei(g, t, new I3(50, 59, 50), 2);
            bool direct = Ed(g, t, new I3(50, 59, 50), 2).Luma == 0f;
            float dom = ceil[f.ch], other = MathF.Max(ceil[(f.ch + 1) % 3], ceil[(f.ch + 2) % 3]);
            Check(direct && dom > 0f && dom > 3f * other, $"{f.name} floor: ceiling indirect light is dominated by the {f.name} channel", ceil.ToString());
        }
    }

    // ---- D2: indirect / direct versus terrain albedo in a lit cave ---------------------------------
    // Dense noise cave (about 60 % solid, like the logged windows), 12 warm point lights in carved
    // pockets, no sun (directional=0 in every live 0.3.7 light record: native sun suppression underground).
    static Scene Cave(string name, float rho)
    {
        var s = new Scene(name);
        ushort rock = s.AddType(new V3(rho, rho, rho), 3);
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
            s.Types[Scene.Linear(x, y, z)] = (ushort)(Sample(x / 8f, y / 8f, z / 8f) < 0.42f ? 1 : rock);
        // Sealed shell: the window boundary is rock, so no ray escapes the window (isolates albedo).
        for (int z = 0; z < 128; z++) for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++)
            if (x == 0 || y == 0 || z == 0 || x == 127 || y == 127 || z == 127) s.Types[Scene.Linear(x, y, z)] = rock;
        for (int i = 0; i < 12; i++)
        {
            int lx = 20 + 8 * i, ly = 60, lz = 64;
            s.Fill(lx - 1, ly - 1, lz - 1, lx + 1, ly + 1, lz + 1, 1);
            s.Lights.Add(PointLight(lx + 0.5f, ly + 0.5f, lz + 0.5f, 200, 180, 160, 24));
        }
        return s;
    }

    static void AlbedoSweep()
    {
        Line("--- D2. indirect vs direct as a function of terrain albedo (sealed cave, 12 lights, all bounces)");
        Line("  live 0.3.7 palette albedo: ROI A luma 0.0315 (0.0337, 0.0325, 0.0171), ROI B 0.110; rock tile mean 0.054 (0.3.7 report)");
        Line("  rho     faces  directLit  sumEi/sumEd  rho/(1-rho)  medianEi/Ed(lit)  lit>=+25%  bounceOnly  bounceOnlyMean/litMean  gain for +25% median");
        foreach (float rho in new[] { 0.0315f, 0.054f, 0.11f, 0.25f, 0.5f, 0.8f })
        {
            var s = Cave("cave-" + rho.ToString("F3", System.Globalization.CultureInfo.InvariantCulture), rho);
            var t = new Transport(s);
            var g = Gpu(s, 16, 48f, 1f, rho > 0.7f ? 90 : 50);
            double sumEd = 0, sumEi = 0; int lit = 0, visible = 0, bounceOnly = 0; double bounceSum = 0;
            var ratios = new List<double>();
            foreach (var (a, k) in t.Faces)
            {
                double ed = Ed(g, t, a, k).Luma, ei = Ei(g, t, a, k).Luma;
                sumEd += ed; sumEi += ei;
                if (ed > 1e-7) { lit++; ratios.Add(ei / ed); if (ei / ed >= 0.25) visible++; }
                else if (ei > 1e-7) { bounceOnly++; bounceSum += ei; }
            }
            ratios.Sort();
            double median = ratios.Count == 0 ? 0 : ratios[ratios.Count / 2];
            double litMean = lit == 0 ? 0 : sumEd / lit, bounceMean = bounceOnly == 0 ? 0 : bounceSum / bounceOnly;
            double expect = rho / (1 - rho);
            Line($"  {rho,-6:F4} {t.Faces.Count,6} {lit,10} {F(sumEi / sumEd),12} {F(expect),12} {F(median),17} {P((double)visible / Math.Max(lit, 1)),10} {bounceOnly,11} {F(bounceMean / Math.Max(litMean, 1e-12)),23} {F(0.25 / Math.Max(median, 1e-12)),20}");
            Check(Math.Abs(sumEi / sumEd - expect) / expect < 0.05, $"albedo {rho}: GPU sum E_i / sum E_d matches the closed-form rho / (1 - rho) (no energy lost in Direct -> Gather)",
                $"{F(sumEi / sumEd)} vs {F(expect)}");
        }
    }

    // ---- D3: energy not collected because gather rays stop at the trace distance -------------------
    static void TraceDistance()
    {
        Line("--- D3. gather ray length (UI trace distance): energy collected at 8 / 16 / 32 / 48 cells (albedo 0.5 sealed cave)");
        var s = Cave("cave-maxT", 0.5f);
        var t = new Transport(s);
        double reference = 0;
        foreach (float maxT in new[] { 48f, 32f, 16f, 8f })
        {
            var g = Gpu(s, 16, maxT, 1f, 50);
            double sumEd = 0, sumEi = 0;
            foreach (var (a, k) in t.Faces) { sumEd += Ed(g, t, a, k).Luma; sumEi += Ei(g, t, a, k).Luma; }
            if (maxT == 48f) reference = sumEi;
            double hits = g.Stats[C.GiStatRayHits] / (double)Math.Max(1u, g.Stats[C.GiStatGathered] * 16u);
            Line($"  maxT={maxT,2}: sum E_i / sum E_d = {F(sumEi / sumEd)}  ({P(sumEi / reference)} of 48 cells)  ray hits {P(hits)}");
        }
        Line("  live 0.3.7 window (frame 3972, 12 rays, 32 cells): rayHits 586884 of 71998 x 12 = 863976 rays -> 67.9 % hit a face, 32.1 % returned 0");
    }
}
