using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Experimental.Rendering;
using C = InferSSD.PhoenixUltraGI.Shaders.PhoenixShaderContract;

namespace PhoenixUltraGI
{
    // 0.3.8 diagnostics of the HDRP albedo and native lighting investigation (docs/GI_0_3_8_ALBEDO_LIGHTING.md).
    // Read-only: nothing here writes to the game, its materials or its lights. Main thread only, except
    // the reflection read of CustomPassContext.sssBuffer inside the render callback (no allocation of
    // render resources, no state change).
    public sealed partial class NativeObserver
    {
        // Separate log budget so that the investigation lines never consume the observer's 120 lines.
        int diagLines;
        const int DiagLimit = 420;
        void Diag(string message)
        {
            if (diagLines >= DiagLimit) return;
            if (++diagLines == DiagLimit) message += " | investigation log limit reached";
            Debug.Log(Prefix + message);
        }
        static string Inv(FormattableString f) => FormattableString.Invariant(f);

        // ---- Native lighting transitions (Priority 2) ----------------------------------------------
        struct NativeState
        {
            internal int Room, Airlock, SkyClearance, GlobalDepth;
            internal bool FacingInternal, SunEnabled;
            internal float Enclosed, LerpedDepth, SkyExposure, Compensation, TargetCompensation, Reflection, Biome, TransitionRange;
        }
        NativeState lastNative;
        bool nativeSeen;
        double nativeNext;
        readonly List<(double at, string why)> followUps = new List<(double, string)>();
        int transitions;

        static NativeState ReadNative()
        {
            var s = new NativeState();
            var p = WorldScript.instance?.localPlayerInstance;
            if (p != null)
            {
                s.Room = p.CurrentRoomID; s.Airlock = p.CurrentAirlockID; s.FacingInternal = p.FacingInternalAirlock;
                s.Enclosed = p.EnclosedFactor; s.SkyClearance = p.SkyClearance;
            }
            s.GlobalDepth = SurvivalAtmospherics.GlobalDepth;
            s.LerpedDepth = SurvivalAtmospherics.mrLerpedDepth;
            var a = SurvivalAtmospherics.instance;
            if (a != null)
            {
                s.SkyExposure = a.CurrentSkyExposure; s.Compensation = a.CurrentCompensation; s.TargetCompensation = a.TargetCompensation;
                s.TransitionRange = a.UndergroundTransitionRange;
            }
            s.Reflection = RenderSettings.reflectionIntensity;
            var b = AutoBiomeColourControl.instance;
            s.Biome = b != null ? b.CurrentBrightness : float.NaN;
            var sun = SunControl.instance?.mLight;
            s.SunEnabled = sun && sun.isActiveAndEnabled;
            return s;
        }

        string NativeText(NativeState s) => Inv(
            $"room={s.Room} airlock={s.Airlock} facingInternal={s.FacingInternal} enclosed={s.Enclosed:F2} skyClearance={s.SkyClearance} ") +
            Inv($"globalDepth={s.GlobalDepth} lerpedDepth={s.LerpedDepth:F3} transitionRange={s.TransitionRange:G3} skyExposure={s.SkyExposure:G4} ") +
            Inv($"compensation={s.Compensation:G4}/{s.TargetCompensation:G4} reflection={s.Reflection:G3} biome={s.Biome:G3} sunEnabled={s.SunEnabled} | ") +
            GiLights.SunText(GiLights.ReadSun(out _)) +
            Inv($" | gi exposure={(cmpConfirmations == 0 ? float.NaN : BitConverter.Int32BitsToSingle((int)cmpStats[C.GiCmpExposure])):G4} ") +
            Inv($"roiBefore={(cmpConfirmations == 0 || cmpStats[C.GiCmpRoi + C.GiCmpPixels] == 0 ? double.NaN : CmpSum(cmpStats, C.GiCmpRoi, C.GiCmpBeforeLuma, C.GiCmpLumaScale) / cmpStats[C.GiCmpRoi + C.GiCmpPixels]):G4} ") +
            Inv($"roiSun={(cmpConfirmations == 0 || cmpStats[C.GiCmpRoi + C.GiCmpPixels] == 0 ? double.NaN : cmpStats[C.GiCmpSunLuma] / (double)C.GiCmpScale / cmpStats[C.GiCmpRoi + C.GiCmpPixels]):G4}");

        // Every Update while the observer runs (GI on or off): log each transition of the native lighting
        // state and the same record 0.5, 1.5 and 3 s later (SunControl lerps over about 1 s, the depth
        // factor with rate 5 / s, the exposure compensation with rate 0.1 / s).
        void ObserveNative()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < nativeNext) return;
            nativeNext = now + 0.1;
            NativeState s;
            try { s = ReadNative(); } catch (Exception e) { Diag("native unreadable " + e.GetType().Name); nativeNext = now + 30; return; }
            string why = null;
            if (!nativeSeen) why = "first";
            else if (s.Room != lastNative.Room) why = Inv($"room {lastNative.Room}->{s.Room}");
            else if (s.Airlock != lastNative.Airlock || s.FacingInternal != lastNative.FacingInternal) why = Inv($"airlock {lastNative.Airlock}->{s.Airlock}");
            else if (s.SunEnabled != lastNative.SunEnabled) why = "sun light " + (s.SunEnabled ? "enabled" : "disabled");
            else if (Math.Abs(s.LerpedDepth - lastNative.LerpedDepth) > 0.25f) why = Inv($"depth {lastNative.LerpedDepth:F2}->{s.LerpedDepth:F2}");
            else if (Math.Abs(s.Enclosed - lastNative.Enclosed) >= 0.3f) why = Inv($"enclosed {lastNative.Enclosed:F1}->{s.Enclosed:F1}");
            if (why != null)
            {
                transitions++;
                lastNative = s; nativeSeen = true;
                Diag(Inv($"native transition #{transitions} {why} frame={Time.frameCount} ") + NativeText(s));
                followUps.Clear();
                foreach (double dt in new[] { 0.5, 1.5, 3.0 }) followUps.Add((now + dt, Inv($"#{transitions} +{dt:F1}s")));
            }
            for (int i = followUps.Count - 1; i >= 0; i--)
            {
                if (now < followUps[i].at) continue;
                Diag("native follow-up " + followUps[i].why + Inv($" frame={Time.frameCount} ") + NativeText(s));
                followUps.RemoveAt(i);
                lastNative = s;
            }
        }

        // ---- Terrain material record (Priority 1) ----------------------------------------------------
        static readonly string[] OtherTerrainMaterials = { "twoSidedTerrainMaterial", "armouredResinMaterial", "obsidianMaterial" };

        void DumpMaterials()
        {
            var creator = SegmentMeshCreator.instance;
            if (creator == null) { Diag("material creator unavailable"); return; }
            DumpMaterial("segmentMaterial", creator.segmentMaterial);
            foreach (var name in new[] { "lavaMaterial", "coldCreepMaterial", "softResinMaterial", "hardResinMaterial", "currentMaterial" })
            {
                var f = typeof(SegmentMeshCreator).GetField(name, BindingFlags.Public | BindingFlags.Instance);
                if (f?.GetValue(creator) is Material m && m != creator.segmentMaterial) DumpMaterial(name, m);
            }
            foreach (var name in OtherTerrainMaterials)
            {
                var f = typeof(SegmentMeshCreator).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
                var m = f?.GetValue(creator) as Material; // loaded lazily by the game; never loaded here
                Diag("material " + name + (m == null ? " not loaded" : ""));
                if (m != null) DumpMaterial(name, m);
            }
        }

        void DumpMaterial(string role, Material m)
        {
            if (m == null) { Diag("material " + role + " null"); return; }
            var sh = m.shader;
            var head = new StringBuilder();
            head.Append("material ").Append(role).Append(" name=").Append(m.name).Append(" shader=").Append(sh == null ? "null" : sh.name)
                .Append(Inv($" queue={m.renderQueue} passes={m.passCount} gbuffer={m.FindPass("GBuffer")} forward={m.FindPass("Forward")} forwardOnly={m.FindPass("ForwardOnly")} "))
                .Append("keywords=[").Append(string.Join(",", m.shaderKeywords ?? Array.Empty<string>())).Append(']');
            Diag(head.ToString());
            if (sh == null) return;
            var sb = new StringBuilder();
            int count = sh.GetPropertyCount();
            for (int i = 0; i < count; i++)
            {
                string n = sh.GetPropertyName(i);
                string v;
                try
                {
                    switch (sh.GetPropertyType(i))
                    {
                        case ShaderPropertyType.Color: { var c = m.GetColor(n); v = Inv($"c({c.r:G4},{c.g:G4},{c.b:G4},{c.a:G4})"); break; }
                        case ShaderPropertyType.Vector: { var c = m.GetVector(n); v = Inv($"v({c.x:G4},{c.y:G4},{c.z:G4},{c.w:G4})"); break; }
                        case ShaderPropertyType.Texture:
                        {
                            var t = m.GetTexture(n);
                            v = t == null ? "tex(null)" : Inv($"tex({t.name} {t.width}x{t.height} {t.graphicsFormat} srgb={GraphicsFormatUtility.IsSRGBFormat(t.graphicsFormat)})");
                            break;
                        }
                        case ShaderPropertyType.Int: v = m.GetInteger(n).ToString(CultureInfo.InvariantCulture); break;
                        default: v = m.GetFloat(n).ToString("G4", CultureInfo.InvariantCulture); break;
                    }
                }
                catch (Exception e) { v = "?" + e.GetType().Name; }
                string item = n + "=" + v;
                if (sb.Length + item.Length > 900) { Diag("material " + role + " props " + sb); sb.Clear(); }
                sb.Append(sb.Length == 0 ? "" : " ").Append(item);
            }
            if (sb.Length > 0) Diag("material " + role + " props " + sb);
        }

        // ---- HDRP GBuffer0 (sssBuffer) access (Priority 1) ----------------------------------------
        // CustomPassContext.sssBuffer is internal in HDRP 17.2; CustomPass.ReadRenderTargets declares it
        // read-write for every custom pass, and in deferred mode RenderGBuffer binds it as GBuffer MRT 0
        // (SetupGBufferTargets). Accepted only as a mono one-slice single-sample R8G8B8A8_SRGB array.
        static readonly FieldInfo SssField = typeof(CustomPassContext).GetField("sssBuffer", BindingFlags.NonPublic | BindingFlags.Instance);
        string baseState = "unread";
        int baseLogs;

        RenderTexture GBuffer0(CustomPassContext ctx, int w, int h, out string why)
        {
            why = null;
            var mode = ctx.hdCamera.frameSettings.litShaderMode;
            if (mode != LitShaderMode.Deferred) { why = "lit shader mode " + mode; return null; }
            if (SssField == null) { why = "CustomPassContext.sssBuffer not found"; return null; }
            RTHandle handle;
            try { handle = SssField.GetValue(ctx) as RTHandle; } catch (Exception e) { why = "sssBuffer unreadable " + e.GetType().Name; return null; }
            var rt = handle?.rt;
            if (rt == null) { why = "sssBuffer null"; return null; }
            if (rt.dimension != TextureDimension.Tex2DArray || rt.volumeDepth != 1 || rt.antiAliasing != 1 || rt.bindTextureMS ||
                rt.graphicsFormat != GraphicsFormat.R8G8B8A8_SRGB || rt.width < w || rt.height < h)
            {
                why = Inv($"sssBuffer {rt.dimension}/{rt.graphicsFormat}/{rt.width}x{rt.height}x{rt.volumeDepth}/aa{rt.antiAliasing} not accepted");
                return null;
            }
            return rt;
        }

        void NoteBase(string state)
        {
            if (state == baseState || baseLogs >= 12) return;
            baseState = state;
            baseLogs++;
            Diag("albedo source " + state);
        }

        // ---- Palette copy and the probe accumulation (Priority 1) -------------------------------------
        Vector4[] paletteCpu, paletteOriginal;
        double[] probeSum;           // per entry: count, r, g, b
        long probeSamples, probeAccepted, probeOutOfRange;
        int probeReadbacks, probeLogs, calibrated;
        bool paletteDirty;
        // Transport albedo from the HDRP measurement once an entry has this many pixel samples.
        const double CalibrateSamples = 2048;

        void OnPalette(Owned o, AsyncGPUReadbackRequest r)
        {
            if (owned != o || r.hasError) { if (r.hasError) Diag("palette readback error"); return; }
            var data = r.GetData<Vector4>();
            paletteCpu = new Vector4[data.Length];
            data.CopyTo(paletteCpu);
            paletteOriginal = (Vector4[])paletteCpu.Clone();
            probeSum = new double[paletteCpu.Length * 4];
            Diag(Inv($"palette copy entries={paletteCpu.Length}"));
        }

        void OnProbe(Owned o, uint stamp, AsyncGPUReadbackRequest r)
        {
            o.ProbePending = false;
            if (owned != o || r.hasError || probeSum == null) return;
            var d = r.GetData<uint>();
            if (d.Length < C.GiProbeHeader || d[0] != stamp) { Diag(Inv($"probe stamp={(d.Length > 0 ? d[0] : 0)} expected={stamp}")); return; }
            probeReadbacks++;
            probeSamples += d[1]; probeAccepted += d[2]; probeOutOfRange += d[3];
            int entries = Math.Min(paletteCpu.Length, (d.Length - C.GiProbeHeader) / 4);
            for (int e = 0; e < entries; e++)
            {
                int i = C.GiProbeHeader + e * 4;
                uint n = d[i];
                if (n == 0) continue;
                probeSum[e * 4] += n;
                probeSum[e * 4 + 1] += d[i + 1] / (double)C.GiProbeScale;
                probeSum[e * 4 + 2] += d[i + 2] / (double)C.GiProbeScale;
                probeSum[e * 4 + 3] += d[i + 3] / (double)C.GiProbeScale;
            }
            Calibrate(entries);
            if (probeReadbacks <= 3 || probeReadbacks % 10 == 0 && probeLogs < 30) LogProbe(entries);
        }

        static double Luma(double r, double g, double b) => 0.2126 * r + 0.7152 * g + 0.0722 * b;
        static readonly string[] FaceName = { "top", "side", "bottom" };

        string EntryName(int e)
        {
            int t = e / C.GiPaletteFaces;
            string n = null;
            try { var te = TerrainData.mEntries; if (te != null && t < te.Length && te[t] != null) n = te[t].Name; } catch (Exception) { }
            bool reserved = variants != null && t < variants.reserved.Length && variants.reserved[t];
            return Inv($"{t}{(reserved ? "(variant)" : "")}:{(n ?? "?").Replace(' ', '_')}/{FaceName[e % 3]}");
        }

        void LogProbe(int entries)
        {
            probeLogs++;
            double n = 0, br = 0, bg = 0, bb = 0, pr = 0, pg = 0, pb = 0;
            var top = new List<int>();
            for (int e = 0; e < entries; e++)
            {
                double c = probeSum[e * 4];
                if (c <= 0) continue;
                n += c; br += probeSum[e * 4 + 1]; bg += probeSum[e * 4 + 2]; bb += probeSum[e * 4 + 3];
                var p = paletteOriginal[e];
                pr += p.x * c; pg += p.y * c; pb += p.z * c;
                top.Add(e);
            }
            if (n <= 0) { Diag(Inv($"albedo probe readbacks={probeReadbacks} samples={probeSamples} accepted={probeAccepted} outOfRange={probeOutOfRange}: no receiving face sampled")); return; }
            double lb = Luma(br, bg, bb) / n, lp = Luma(pr, pg, pb) / n;
            Diag(Inv($"albedo probe readbacks={probeReadbacks} samples={probeSamples} accepted={probeAccepted} outOfRange={probeOutOfRange} entries={top.Count} ") +
                Inv($"weighted HDRP=({br / n:G4},{bg / n:G4},{bb / n:G4}) palette=({pr / n:G4},{pg / n:G4},{pb / n:G4}) lumaRatio HDRP/palette={(lp <= 0 ? double.NaN : lb / lp):G4} calibrated={calibrated}"));
            top.Sort((a, b) => probeSum[b * 4].CompareTo(probeSum[a * 4]));
            var sb = new StringBuilder();
            for (int i = 0; i < Math.Min(12, top.Count); i++)
            {
                int e = top[i];
                double c = probeSum[e * 4];
                var p = paletteOriginal[e];
                double hr = probeSum[e * 4 + 1] / c, hg = probeSum[e * 4 + 2] / c, hb = probeSum[e * 4 + 3] / c;
                double ratio = Luma(p.x, p.y, p.z) <= 0 ? double.NaN : Luma(hr, hg, hb) / Luma(p.x, p.y, p.z);
                sb.Append(Inv($"[{EntryName(e)} n={c:F0} HDRP=({hr:G3},{hg:G3},{hb:G3}) palette=({p.x:G3},{p.y:G3},{p.z:G3}) ratio={ratio:G3}] "));
                if (sb.Length > 700) { Diag("albedo probe entries " + sb); sb.Clear(); }
            }
            if (sb.Length > 0) Diag("albedo probe entries " + sb);
        }

        // Transport albedo of an entry := its measured HDRP diffuse colour once enough pixels were sampled.
        // The receiver albedo of the composite already comes from GBuffer0 per pixel in deferred mode; this
        // carries the same measurement into the bounce (faces off screen keep the latest measured value).
        void Calibrate(int entries)
        {
            for (int e = 0; e < entries; e++)
            {
                double c = probeSum[e * 4];
                if (c < CalibrateSamples) continue;
                var m = new Vector3((float)(probeSum[e * 4 + 1] / c), (float)(probeSum[e * 4 + 2] / c), (float)(probeSum[e * 4 + 3] / c));
                var cur = paletteCpu[e];
                if (Math.Abs(cur.x - m.x) + Math.Abs(cur.y - m.y) + Math.Abs(cur.z - m.z) < 0.003f) continue;
                bool first = paletteOriginal[e] == cur;
                paletteCpu[e] = new Vector4(Mathf.Clamp01(m.x), Mathf.Clamp01(m.y), Mathf.Clamp01(m.z), cur.w);
                paletteDirty = true;
                if (first)
                {
                    calibrated++;
                    if (calibrated <= 24)
                    {
                        var p = paletteOriginal[e];
                        Diag(Inv($"transport albedo {EntryName(e)} palette=({p.x:G3},{p.y:G3},{p.z:G3}) -> HDRP=({m.x:G3},{m.y:G3},{m.z:G3}) samples={c:F0}"));
                    }
                }
            }
        }

        // Update: upload a recalibrated palette (owned buffer, outside any render callback).
        void UploadPalette(Owned o)
        {
            if (!paletteDirty || paletteCpu == null || o?.Palette == null) return;
            paletteDirty = false;
            o.Palette.SetData(paletteCpu);
        }
    }
}
