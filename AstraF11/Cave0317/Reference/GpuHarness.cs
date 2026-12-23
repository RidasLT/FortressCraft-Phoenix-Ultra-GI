using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace PhoenixUltraGI.Reference
{
    internal sealed class GpuResult
    {
        public uint[] Ed, Ei, Stats;
        public double DirectMs, GatherMs;
        public uint[] Es;          // 0.3.12: PhxGiSmooth output of the final E_i (Filters.Sigma > 0)
        public double SmoothMs = -1;
        public uint[] Probes;      // 0.3.12: frames x probe count, E_i of Filters.Probes after each frame
        public string Adapter;
        public List<ScreenRun> Runs = new List<ScreenRun>();
        public int TraceW, TraceH;
    }

    // 0.3.9 screen stage: one (view mode, intensity) pass through the production trace, composite and compare.
    internal sealed class ScreenRun
    {
        public uint Mode; public float Intensity;
        public float[] Trace;      // tw x th x 4 (RGBA16F of _PhxGiTraceOut, decoded)
        public float[] Sun;        // tw x th (R16F of _PhxGiSunOut, decoded)
        public uint[] TraceStats;  // stage counters after PhxGiTrace
        public uint[] Compare;     // 64 words of _PhxGiCompare after the ROI and FULL dispatches
        public float[] Image;      // W x H x 4, camera colour after the composite draw (RGBA16F, decoded)
    }

    // Camera G-buffer and composite inputs of the screen stage (all CPU-made, see Acceptance.Camera).
#pragma warning disable CS0649 // filled by the Acceptance screen tests, not by GiReference
    internal sealed class Screen
    {
        public int W, H;
        public uint AlbedoMode;
        public uint TraceCode = 2;                // 0.3.10 GI resolution ratio code num | den << 16 (PhoenixShaderContract.GiResolutionCode)
        public uint[] Roi = new uint[4];          // x, y, w, h (Gi.cs: centred 1/8 x 1/8)
        public float[] InvViewProj = new float[16]; // row-major mathematical matrix, mul(M, ndc)
        public float[] Camera = new float[4], Origin = { 0, 0, 0, 1 }, SunDir = new float[4], SunMissing = new float[4];
        public float[] Exposure = { 1, 0, 0, 0 }, Fade = { 32, 44, 0, 0 };
        public List<(uint mode, float intensity)> Runs = new List<(uint, float)>();
        public float[] Depth; public uint[] Normal; public float[] Base, Colour;
    }
#pragma warning restore CS0649

    // 0.3.12 PGI5 options: GI Stability alpha (_PhxGiTune.y), GI Softness sigma (_PhxGiTune.z, PhxGiSmooth),
    // a light set that replaces Scene.Lights from SwitchFrame on (0 = none) and face indices sampled every frame.
#pragma warning disable CS0649 // SwitchFrame is set by the Acceptance tests only
    internal sealed class Filters
    {
        public float StableAlpha, Sigma;
        public int SwitchFrame, BoostFrames;
        public List<float[]> LightsB = new List<float[]>();
        public float[] Spheres = new float[32];   // _PhxGiChange from SwitchFrame for BoostFrames frames (GiChangeTracker.Fill)
        public int[] Probes = Array.Empty<int>();
    }
#pragma warning restore CS0649

    // Runs the compiled PhxGiClear / PhxGiDirect / PhxGiGather DXBC on the local GPU (D3D11) through
    // GpuHarness.exe (GpuHarness/GpuHarness.cpp). File formats (little endian):
    //   scene: 'PGI2', N, paletteFloat4, lightFloat4, frames, rays, maxT (f32), alpha (f32), sky (4 f32),
    //          types (N^3 / 2 uint), palette (float4[]), lights (float4[])
    //          0.3.9 'PGI3' = PGI2 + screen block: W, H, runs, albedoMode, roi (4 uint), invViewProj (16 f32),
    //          camera, origin, sunDir, sunMissing, exposure, fade (4 f32 each), runs x (mode uint, intensity f32),
    //          depth (W x H f32), normal (W x H uint RGBA8), base (W x H x 4 f32), colour (W x H x 4 f32)
    //          0.3.10 'PGI4' = PGI3 with one more uint after albedoMode: the trace ratio code (tw = ceil(W x den / num))
    //          0.3.12 'PGI5' = PGI2 header and blocks + after the lights: stableAlpha (f32), sigma (f32), switchFrame,
    //          lightFloat4B, probeCount, boostFrames, lightsB (float4[]), probes (uint face indices), change spheres
    //          (8 float4: _PhxGiChange from switchFrame for boostFrames frames), hasScreen,
    //          then the PGI4 screen block if hasScreen != 0
    //   result: 'PGR1', N, adapter name (64 bytes UTF-8), directMs (f64), gatherMs (f64),
    //          stats (32 uint, last frame), E_d (N^3 x 6 uint), E_i (N^3 x 6 uint)
    //          0.3.12 'PGR2' (PGI5 scenes): smoothMs (f64) after gatherMs, E_s (N^3 x 6 uint) after E_i if sigma > 0,
    //          probes (frames x probeCount uint) if any
    //          0.3.9 screen: 'PGS1', W, H, tw, th, runs, then per run: trace (tw x th x 4 half), sun (tw x th half),
    //          trace stats (32 uint), compare (64 uint), image (W x H x 4 half)
    internal static class GpuHarness
    {
        public const int StatWords = 32;

        public static GpuResult Run(string exe, string dxbcDir, string work, Scene s, int rays, float maxT, float alpha, int frames, out string info, Screen screen = null, Filters filters = null)
        {
            exe = Path.GetFullPath(exe); dxbcDir = Path.GetFullPath(dxbcDir); work = Path.GetFullPath(work);
            string scenePath = Path.Combine(work, s.Name + ".scene"), outPath = Path.Combine(work, s.Name + ".result");
            if (File.Exists(outPath)) File.Delete(outPath);
            var pal = s.PaletteFloats();
            using (var w = new BinaryWriter(File.Create(scenePath)))
            {
                w.Write(filters != null ? 0x35494750u : screen == null ? 0x32494750u : 0x34494750u); w.Write((uint)Scene.N); w.Write((uint)(pal.Length / 4)); w.Write((uint)(s.Lights.Count * 4));
                w.Write((uint)frames); w.Write((uint)rays); w.Write(maxT); w.Write(alpha);
                foreach (var f in s.Sky) w.Write(f);
                foreach (var u in s.PackedTypes()) w.Write(u);
                foreach (var f in pal) w.Write(f);
                foreach (var l in s.Lights) foreach (var f in l) w.Write(f);
                if (filters != null)
                {
                    w.Write(filters.StableAlpha); w.Write(filters.Sigma); w.Write((uint)filters.SwitchFrame);
                    w.Write((uint)(filters.LightsB.Count * 4)); w.Write((uint)filters.Probes.Length); w.Write((uint)filters.BoostFrames);
                    foreach (var l in filters.LightsB) foreach (var f in l) w.Write(f);
                    foreach (var i in filters.Probes) w.Write((uint)i);
                    for (int i = 0; i < 32; i++) w.Write(i < filters.Spheres.Length ? filters.Spheres[i] : 0f);
                    w.Write(screen != null ? 1u : 0u);
                }
                if (screen != null)
                {
                    var c = screen;
                    w.Write((uint)c.W); w.Write((uint)c.H); w.Write((uint)c.Runs.Count); w.Write(c.AlbedoMode); w.Write(c.TraceCode);
                    foreach (var u in c.Roi) w.Write(u);
                    foreach (var a in new[] { c.InvViewProj, c.Camera, c.Origin, c.SunDir, c.SunMissing, c.Exposure, c.Fade }) foreach (var f in a) w.Write(f);
                    foreach (var (mode, intensity) in c.Runs) { w.Write(mode); w.Write(intensity); }
                    foreach (var f in c.Depth) w.Write(f);
                    foreach (var u in c.Normal) w.Write(u);
                    foreach (var f in c.Base) w.Write(f);
                    foreach (var f in c.Colour) w.Write(f);
                }
            }
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            psi.ArgumentList.Add(dxbcDir); psi.ArgumentList.Add(scenePath); psi.ArgumentList.Add(outPath);
            using var p = Process.Start(psi);
            string stdout = p.StandardOutput.ReadToEnd(), stderr = p.StandardError.ReadToEnd();
            p.WaitForExit();
            info = (stdout + stderr).Trim().Replace("\r", "").Replace("\n", " | ");
            if (p.ExitCode != 0 || !File.Exists(outPath)) { info = $"exit {p.ExitCode}: {info}"; return null; }
            var g = new GpuResult();
            using (var r = new BinaryReader(File.OpenRead(outPath)))
            {
                if (r.ReadUInt32() != (filters != null ? 0x32524750u : 0x31524750u) || r.ReadUInt32() != Scene.N) { info = "bad result header"; return null; }
                g.Adapter = System.Text.Encoding.UTF8.GetString(r.ReadBytes(64)).TrimEnd('\0');
                g.DirectMs = r.ReadDouble(); g.GatherMs = r.ReadDouble();
                if (filters != null) g.SmoothMs = r.ReadDouble();
                g.Stats = Read(r, StatWords);
                int faces = Scene.N * Scene.N * Scene.N * 6;
                g.Ed = Read(r, faces); g.Ei = Read(r, faces);
                if (filters != null && (filters.Sigma > 0f || filters.StableAlpha > 0f)) g.Es = Read(r, faces); // 0.3.13: either filter
                if (filters != null && filters.Probes.Length > 0) g.Probes = Read(r, frames * filters.Probes.Length);
                if (screen != null)
                {
                    if (r.ReadUInt32() != 0x31534750u) { info = "bad screen header"; return null; }
                    int W = (int)r.ReadUInt32(), H = (int)r.ReadUInt32(), tw = (int)r.ReadUInt32(), th = (int)r.ReadUInt32(), runs = (int)r.ReadUInt32();
                    g.TraceW = tw; g.TraceH = th;
                    for (int i = 0; i < runs; i++)
                    {
                        var run = new ScreenRun { Mode = screen.Runs[i].mode, Intensity = screen.Runs[i].intensity };
                        run.Trace = Halves(r, tw * th * 4); run.Sun = Halves(r, tw * th);
                        run.TraceStats = Read(r, StatWords); run.Compare = Read(r, 64); run.Image = Halves(r, W * H * 4);
                        g.Runs.Add(run);
                    }
                }
            }
            File.Delete(outPath); File.Delete(scenePath);
            return g;
        }

        static uint[] Read(BinaryReader r, int n)
        {
            var bytes = r.ReadBytes(n * 4);
            if (bytes.Length != n * 4) throw new EndOfStreamException();
            var u = new uint[n];
            Buffer.BlockCopy(bytes, 0, u, 0, bytes.Length);
            return u;
        }

        static float[] Halves(BinaryReader r, int n)
        {
            var bytes = r.ReadBytes(n * 2);
            if (bytes.Length != n * 2) throw new EndOfStreamException();
            var f = new float[n];
            for (int i = 0; i < n; i++) f[i] = (float)BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(bytes, 2 * i));
            return f;
        }
    }
}
