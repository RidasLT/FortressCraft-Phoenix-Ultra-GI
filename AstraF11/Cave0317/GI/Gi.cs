using System;
using InferSSD.PhoenixUltraGI.Shaders;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Experimental.Rendering;
using C = InferSSD.PhoenixUltraGI.Shaders.PhoenixShaderContract;

namespace PhoenixUltraGI
{
    // 0.3.7 world-space light transport (PhoenixGI.hlsl): direct light from the game's Light components
    // with voxel shadow rays, multi-bounce face irradiance cache, no camera-colour injection.
    // 0.3.8 (diagnostic build): HDRP GBuffer0 receiver albedo and albedo probe, room-independent sun in the
    // transport and as the replacement of the natively suppressed sun share, storage scale, rectangles,
    // direct and albedo views, native lighting transition records (Investigate.cs).
    // The menu owns no rendering resources.
    // Keep the 0.6.5 visibility gate, session claim and same-frame ROI measurement.
    public sealed partial class NativeObserver
    {
        // Local single-player only. No save identifiers are read or written.
        readonly string claimToken="CC034-"+Guid.NewGuid().ToString("N");
        private bool OwnsClaim => Environment.GetEnvironmentVariable(Diagnostic.Claim, EnvironmentVariableTarget.Process)==claimToken;
        private static bool Allowed(WorldScript current) =>
            current != null && current == WorldScript.instance && WorldScript.mbIsServer &&
            !PersistentSettings.mbHeadlessServer && !NetworkManager.mbHostingServer &&
            current.mWorldData != null && current.localPlayerInstance != null &&
            ReferenceEquals(current.mWorldData, PersistentSettings.SelectedWorld);

        // Unity 6000.2.7f2 integrated shader bundle, DDA L0 only.
        private static string pinnedBundleSha256 = "CBA7B912E6B96BFF7F063EAF2141A61E3CA87529589E27A66E3D1C08474999A1";

        // Accepted callbacks that must pass with the world verified presentable before GI starts or resumes.
        internal const int StartAfterVisible = 30;
        private PhoenixShaderBundle bundle;
        private Owned owned;
        private VoxelWindow voxels;
        private Variants variants;
        private readonly GiLights lights = new GiLights();
        // 0.3.12 GI Stability: change spheres of this frame (window cells), set by Update, read by DrawGi.
        private readonly GiChangeTracker changes = new GiChangeTracker();
        private readonly float[] changeData = new float[C.GiChangeSpheres * 4];
        private readonly Vector4[] changeSpheres = new Vector4[C.GiChangeSpheres];
        private bool releasePending;
        private bool giEnabled = false;
        private readonly GiSettings settings = new GiSettings();
        private GiApplied applied;                              // what the last recorded GI frame used
        // 0.6.5 composite measurement: the latest same-frame before/after comparison read back.
        private readonly uint[] cmpStats = new uint[C.GiCmpCount];
        private double cmpAt = double.NegativeInfinity;
        private int cmpConfirmations;
        private Vector3 unityOrigin;   // Unity position of the committed window's minimum corner
        private int timingLines;
        private double timingNext, onMs, offMs, giNs;
        private int onFrames, offFrames, giFrames, settle;
        private double lastOnMs, lastOffMs, lastGiMs;          // last completed timing window (indicator)
        private bool recorderLogged;
        // GPU stage counters: the latest read back from a GI frame, and when it was confirmed.
        private readonly uint[] gpuStats = new uint[C.GiStatCount];
        private uint expectedStamp;
        private double confirmedAt = double.NegativeInfinity;
        private int confirmations, staleReadbacks, readbackErrors, confirmEpoch;
        private bool statsSoon = true;                          // read the next GI frame's counters back
        private string blocked;                                 // why GI cannot run in this process
        private readonly FrameTiming[] timing = new FrameTiming[1];

        // Main thread, Update only. Loading, allocation, block copies, uploads and release never
        // happen inside a render callback.
        private void ServiceDiagnostic()
        {
            if (releasePending) ReleaseDiagnostic("ended");
            ObserveNative();
            var p = pass;
            if (p == null || !p.Armed) return;
            if (!p.Activated)
            {
                if (giEnabled && gate.Ready && bundle == null) p.Activate();
                return;
            }
            var o = owned;
            if (o == null) return;
            if (!giEnabled) return;
            LogChange();
            ApplyResolution(o);
            UpdateVoxels(o);
            UpdateLights(o);
            UploadPalette(o);
            MeasureTiming(o);
        }

        // 0.3.10 GI resolution: the trace and the sun trace are reallocated here (Update), never inside a render
        // callback. DrawGi always takes the extent and the divisor code of the textures it binds (o.TraceMode),
        // so a frame never mixes two resolutions. A size above the memory budget is refused and logged; the
        // allocated resolution stays.
        private int resolutionLogs;
        private void ApplyResolution(Owned o)
        {
            int want = resolution < 0 || resolution >= C.GiResolutionCode.Length ? C.GiResolutionHalf : resolution;
            if (o.TraceMode == want || o.TraceRefused == want) return;
            long bytes = C.GiOwnedBytes(o.Width, o.Height, o.TypesCount, want);
            string why = bytes > C.GiMemoryBudgetBytes ? I($"memory {bytes} > {C.GiMemoryBudgetBytes}") : o.ResizeTrace(want);
            if (why != null) o.TraceRefused = want;
            if (resolutionLogs++ < 24)
                Log(I($"gi resolution requested={C.GiResolutionPercent[want]}% active={C.GiResolutionPercent[o.TraceMode]}% trace={o.Trace.width}x{o.Trace.height} ",
                    $"owned={o.Bytes / 1048576.0:F1}MiB of {C.GiMemoryBudgetBytes >> 20} frame={Time.frameCount}") + (why == null ? "" : " refused=" + why));
        }

        // Control Center toggle. Invalidate any stale observation after suspension.
        private void ToggleGi()
        {
            giEnabled = !giEnabled;
            Unconfirm(); // ACTIVE again only after new GPU-confirmed work
            settle = 4; // FrameTiming lags a few frames behind; do not attribute those frames.
            cmpConfirmations=0;
            if (owned != null) {
                owned.History=false;
                owned.ClearPending=true; // no face irradiance survives an OFF period
                if(giEnabled) voxels=new VoxelWindow(variants);
            }
            if (giEnabled) settingsLogAt = Time.realtimeSinceStartupAsDouble + 1.5; // record the ON result once confirmed
            Log($"toggle gi={(giEnabled ? "ON" : "OFF")} frame={Time.frameCount}");
        }

        private void UpdateVoxels(Owned o)
        {
            var w = WorldScript.instance;
            var f = w == null ? null : w.mPlayerFrustrum;
            var cam = pass?.BoundCamera;
            if (f == null || cam == null) return;
            var pos = cam.transform.position;
            long cx = (long)Mathf.Floor(pos.x) + f.mOriginX, cy = (long)Mathf.Floor(pos.y) + f.mOriginY, cz = (long)Mathf.Floor(pos.z) + f.mOriginZ;
            var v = voxels;
            bool committed=v.Step(f, cx, cy, cz, Time.realtimeSinceStartupAsDouble);
            bool edited=v.RefreshNear(f,cx,cy,cz);
            // 0.3.12: placed or removed blocks re-open the 0.3.11 accumulation rate over the window.
            if (edited || (committed && v.GeometryChanged)) changes.Geometry(Time.realtimeSinceStartupAsDouble);
            if (committed || edited)
            {
                // Face caches are world keyed per face: an edit only changes the faces it touches, which
                // the next direct pass recomputes and the gather re-accumulates. History is kept.
                o.Types.SetData(v.Packed);
                if (v.Commits <= 3 || v.Missing > 0 && lines < 100)
                    Log(I($"voxels commit={v.Commits} origin={v.OriginX - f.mOriginX},{v.OriginY - f.mOriginY},{v.OriginZ - f.mOriginZ} ",
                        $"segments copied={v.Copied} empty={v.Empty} missing={v.Missing} frame={Time.frameCount}"));
            }
            // GetCoordsToUnity: unity = cube - mOrigin (mOrigin is set once per frustrum).
            unityOrigin = new Vector3(v.OriginX - f.mOriginX, v.OriginY - f.mOriginY, v.OriginZ - f.mOriginZ);
        }

        // Light sources in window coordinates of the committed origin, uploaded in Update.
        int lightLogs, sunLogs;
        bool lastSunValid;
        double sunLogAt;
        // 0.3.8 frame inputs computed in Update for DrawGi: sky rule of the committed window, sun direction
        // and the suppressed share of the sun (PhoenixGI.hlsl _PhxGiSky / _PhxGiSunDir, composite _PhxGiSun).
        private Vector4 skyParams, sunDir, sunMissing;
        private void UpdateLights(Owned o)
        {
            var cam = pass?.BoundCamera;
            if (cam == null || voxels == null || !voxels.Committed) return;
            double now = Time.realtimeSinceStartupAsDouble;
            lights.Update(now, unityOrigin, cam.transform.position);
            o.Lights.SetData(lights.Data);
            o.LightCount = lights.Count;
            changes.Update(now, lights.Used, unityOrigin.x, unityOrigin.y, unityOrigin.z, settings.TraceCells);
            changes.Fill(changeData, unityOrigin.x, unityOrigin.y, unityOrigin.z);
            for (int i = 0; i < changeSpheres.Length; i++) changeSpheres[i] = new Vector4(changeData[i * 4], changeData[i * 4 + 1], changeData[i * 4 + 2], changeData[i * 4 + 3]);
            float range = SurvivalAtmospherics.instance != null ? SurvivalAtmospherics.instance.UndergroundTransitionRange : 16f;
            if (!(range > 0.001f) || float.IsInfinity(range)) range = 16f;
            // factor = saturate((exitY + x) * y + z), exitY in window cells: world y = OriginY + exitY.
            skyParams = new Vector4((float)(voxels.OriginY - C.GiWorldYOffset - 32), 1f / range, 2f, 1f);
            var sun = lights.Sun;
            bool want = sun.Valid && sun.Missing > 0.001f;
            sunDir = new Vector4(sun.TowardSun.x, sun.TowardSun.y, sun.TowardSun.z, want ? 1f : 0f);
            sunMissing = want ? new Vector4(sun.Rgb.x * sun.Missing, sun.Rgb.y * sun.Missing, sun.Rgb.z * sun.Missing, 0f) : Vector4.zero;
            if (lightLogs < 3 || (lights.Count != o.LoggedLights && lightLogs < 40))
            {
                lightLogs++;
                o.LoggedLights = lights.Count;
                Log(I($"lights used={lights.Count} found={lights.Found} directional={lights.Directional} rect={lights.Rectangles} skipped={lights.Skipped} culled={lights.Culled} overCap={lights.OverCap} kept={lights.Kept}/{C.GiMaxLights} ") + "[" + lights.Summary + "] stability " + changes.Describe());
                if (lights.Skipped > 0) Diag("lights skipped [" + lights.SkippedNames + "]");
                Diag("lights groups [" + lights.Groups + "]");
            }
            if (sunLogs < 40 && (sunLogs == 0 || sun.Valid != lastSunValid || now >= sunLogAt))
            {
                sunLogs++;
                lastSunValid = sun.Valid;
                sunLogAt = now + 30;
                Diag("gi sun " + GiLights.SunText(sun) + I($" sky=({skyParams.x:F0},{skyParams.y:G3},{skyParams.z:G2}) windowTopFactor={C.GiSkyFactor(voxels.OriginY + C.GiVolumeSize, range):F2} replacement={(want ? "ON" : "off")}"));
                Diag("native fog " + NativeFogText());
            }
        }

        // 0.3.10 read-only native atmosphere snapshot: the public fields the game's own Developer > Fog page reads
        // (PauseMenusRuntime.DeveloperFogInformation, decompiled). Sky exposure is the GradientSky backdrop EV
        // only; the camera exposure that scales the frame (and the GI composite) is _ExposureTexture, logged as
        // exposure= in the composite lines. Nothing is written.
        private static string NativeFogText()
        {
            var a = SurvivalAtmospherics.instance;
            if (a == null) return "unavailable";
            var f = a.mFog;
            var g = a.mGradSky;
            return I($"globalDepth={SurvivalAtmospherics.GlobalDepth} surfaceBlend={SurvivalAtmospherics.mrLerpedDepth:F3} ") +
                (f == null ? "fog=none " : I($"fog={(f.active && f.enabled.value ? "on" : "off")} volumetric={f.enableVolumetricFog.value} meanFreePath={f.meanFreePath.value:F0}m volumetricRange={f.depthExtent.value:F0}m maxDistance={f.maxFogDistance.value:F0}m ")) +
                (g == null ? "skyExposureEV=none" : I($"skyExposureEV={g.exposure.value:F2}"));
        }

        private void MeasureTiming(Owned o)
        {
            var rec = o.Recorder;
            if (rec != null && rec.isValid)
            {
                long ns = rec.gpuElapsedNanoseconds;
                if (ns > 0) { giNs += ns; giFrames++; }
            }
            if (!recorderLogged && rec != null)
            {
                // 0.6.2 live: giPass stayed 0 samples with supportsGpuRecorder=True. Record the recorder state once.
                recorderLogged = true;
                Log(I($"recorder valid={rec.isValid} enabled={rec.enabled} gpuBlocks={rec.gpuSampleBlockCount} cpuBlocks={rec.sampleBlockCount} supported={SystemInfo.supportsGpuRecorder}"));
            }
            bool fresh = FrameTimingManager.GetLatestTimings(1, timing) == 1;
            if (fresh)
            {
                lastGpuFrameMs = timing[0].gpuFrameTime; // panel: latest frame, also while settling
                lastCpuFrameMs = timing[0].cpuFrameTime;
            }
            if (fresh && settle == 0)
            {
                double gpu = timing[0].gpuFrameTime;
                if (gpu > 0 && gpu < 1000)
                {
                    if (giEnabled) { onMs += gpu; onFrames++; } else { offMs += gpu; offFrames++; }
                }
            }
            if (settle > 0) settle--;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < timingNext) return;
            timingNext = now + 10;
            if (onFrames > 0) lastOnMs = onMs / onFrames;
            if (offFrames > 0) lastOffMs = offMs / offFrames;
            lastGiMs = giFrames == 0 ? 0 : giNs / giFrames / 1e6;
            if (timingLines < 30 && onFrames + offFrames + giFrames > 0)
            {
                timingLines++;
                var g = gpuStats;
                Log(I($"timing gpuFrame on={(onFrames == 0 ? 0 : onMs / onFrames):F3}ms/{onFrames} off={(offFrames == 0 ? 0 : offMs / offFrames):F3}ms/{offFrames} ",
                    $"giPass={lastGiMs:F3}ms/{giFrames} gpuRecorder={SystemInfo.supportsGpuRecorder} gi={(giEnabled ? "ON" : "OFF")} ",
                    $"gpu confirmed={confirmations} age={(confirmations == 0 || double.IsInfinity(confirmedAt) ? "none" : (now - confirmedAt).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + "s")} ",
                    $"stale={staleReadbacks} errors={readbackErrors} {StatsText(g)} ") +
                    I($"| {settings.Describe()} | composite {(cmpConfirmations == 0 ? "none" : CompareText(cmpStats))}"));
            }
            onMs = offMs = giNs = 0;
            onFrames = offFrames = giFrames = 0;
        }

        // Compact GPU counter summary (log and indicator share it).
        internal static string StatsText(uint[] g) => FormattableString.Invariant(
            $"faces={g[C.GiStatFaces]} lightPairs={g[C.GiStatLightPairs]} shadowed={g[C.GiStatShadowed]} directLit={g[C.GiStatLit]} directMax={g[C.GiStatEdMax] / C.GiStatEnergyScale:G4} sunFaces={g[C.GiStatSunFaces]} saturated={g[C.GiStatSaturated]} ") +
            FormattableString.Invariant(
            $"occluders={g[C.GiStatOccluders]} gathered={g[C.GiStatGathered]} anyLit={g[C.GiStatAnyLit]} bounceOnly={g[C.GiStatNewLit]} rayHits={g[C.GiStatRayHits]} indirectMax={g[C.GiStatEiMax] / C.GiStatEnergyScale:G4} ") +
            FormattableString.Invariant(
            $"receivers={g[C.GiStatReceivers]} nonZero={g[C.GiStatNonZero]} meanClipped={MeanTrace(g):G4} traceMax={g[C.GiStatTraceMax] / C.GiStatMaxScale:G4}");

        internal static double MeanTrace(uint[] g) =>
            g[C.GiStatNonZero] == 0 ? 0 : g[C.GiStatLumaSum] / (double)C.GiStatLumaSumScale / g[C.GiStatNonZero];

        // A toggle, pause or release starts a new epoch: readbacks requested before it never confirm.
        private void Unconfirm()
        {
            confirmEpoch++;
            confirmedAt = double.NegativeInfinity;
            statsSoon = true;
        }

        private void Readback(CommandBuffer cmd, Owned o, uint stamp)
        {
            o.Pending++;
            int epoch = confirmEpoch;
            cmd.RequestAsyncReadback(o.Stats, r => { o.Pending--; if (epoch == confirmEpoch) OnStats(o, stamp, r); });
        }

        // Capture lamp state when recording, not when the async GPU response arrives.
        static string RobotState()
        {
            try {
                var robot=ARTHERPetSurvival.instance;
                if(!robot) return "unavailable";
                string Lamp(Light lamp) => !lamp ? "missing" : !lamp.isActiveAndEnabled ? "off" :
                    lamp.intensity.ToString("G4",System.Globalization.CultureInfo.InvariantCulture);
                return $"electric={Lamp(robot.ElectricLight)} nav={Lamp(robot.NavLight)} red={Lamp(robot.RedLight)} green={Lamp(robot.GreenLight)}";
            } catch(Exception){return "unreadable";}
        }
        string measuredLights="none";
        int measuredFrame;
        private void ReadbackCompare(CommandBuffer cmd, Owned o, uint stamp)
        {
            o.Pending++;
            int epoch = confirmEpoch;
            int frame=Time.frameCount;
            var player=WorldScript.instance?.localPlayerInstance;
            string lights=RobotState()+I($" room={player?.CurrentRoomID} sun={SunControl.instance?.CurrentIntensity:G4} depth={SurvivalAtmospherics.mrLerpedDepth:G4}");
            cmd.RequestAsyncReadback(o.Compare, r => {
                o.Pending--;
                if(epoch==confirmEpoch && owned==o && frame>=measuredFrame) OnCompare(o,stamp,r,frame,lights);
            });
        }

        // Main thread. The compare kernel stamps its own buffer with the frame index, like the trace.
        private void OnCompare(Owned o, uint stamp, AsyncGPUReadbackRequest r, int frame, string lights)
        {
            if (owned != o) return;
            if (r.hasError) { readbackErrors++; if (readbackErrors <= 3) Log("composite readback error"); return; }
            var data = r.GetData<uint>();
            if (data.Length < C.GiCmpCount) { readbackErrors++; return; }
            if (data[C.GiCmpStamp] != stamp) { staleReadbacks++; if (staleReadbacks <= 3) Log(I($"composite stamp={data[C.GiCmpStamp]} expected={stamp}")); return; }
            for (int i = 0; i < C.GiCmpCount; i++) cmpStats[i] = data[i];
            measuredFrame=frame; measuredLights=lights;
            cmpAt = Time.realtimeSinceStartupAsDouble;
            if (++cmpConfirmations == 1 || cmpConfirmations == 2 && cmpStats[C.GiCmpRoi + C.GiCmpLit] > 0)
                Log(I($"composite measured stamp={stamp} frame={Time.frameCount} ") + CompareText(cmpStats));
        }

        internal static double CmpSum(uint[] m, int region, int lane, float scale) => m[region + lane] / (double)scale;

        // Same-frame composite measurement summary (log, panel and tests share it). Means are per sampled
        // pixel of the region; ratio = measured / predicted added luma; relative = measured / before.
        internal string CompareText(uint[] m)
        {
            int R = C.GiCmpRoi, F = C.GiCmpFull;
            uint px = m[R + C.GiCmpPixels], fpx = m[F + C.GiCmpPixels];
            double pred = CmpSum(m, R, C.GiCmpPredicted, C.GiCmpScale), meas = CmpSum(m, R, C.GiCmpMeasured, C.GiCmpScale);
            double before = CmpSum(m, R, C.GiCmpBeforeLuma, C.GiCmpLumaScale);
            double P(uint v, uint of) => of == 0 ? 0 : 100.0 * v / of;
            double M(double v, uint of) => of == 0 ? 0 : v / of;
            string Rgb(int start,uint count,double scale=4096) {
                double V(int lane)=>M(m[start+lane]/scale,count);
                return FormattableString.Invariant($"({V(0):G4},{V(1):G4},{V(2):G4})");
            }
            uint acc = m[R + C.GiCmpLit] + m[R + C.GiCmpZero], facc = m[F + C.GiCmpLit] + m[F + C.GiCmpZero];
            return $"sampleFrame={measuredFrame} ARTHER[{measuredLights}] preRGB={Rgb(38,px)} postRGB={Rgb(41,px)} albedoRGB={Rgb(44,acc)} irradianceRGB={Rgb(47,acc,1048576)} " +
                $"gbuffer0RGB={Rgb(C.GiCmpBaseRgb,m[C.GiCmpBasePixels])} gbuffer0Px={m[C.GiCmpBasePixels]} paletteRGB={Rgb(C.GiCmpPaletteRgb,acc)} " +
                FormattableString.Invariant(
                $"sunAdd={M(m[C.GiCmpSunLuma] / (double)C.GiCmpScale, acc):G4} sunPx={m[C.GiCmpSunPixels]} sunFactor={M(m[C.GiCmpSunFactor] / (double)C.GiCmpScale, acc):G4} ") +
                FormattableString.Invariant(
                $"roi px={px} accepted={P(acc, px):F1}% lit={m[R + C.GiCmpLit]} sky={P(m[R + C.GiCmpSky], px):F1}% noFace={P(m[R + C.GiCmpNoFace], px):F1}% ") +
                FormattableString.Invariant(
                $"outside={P(m[R + C.GiCmpOutside], px):F1}% notReceiver={P(m[R + C.GiCmpNotReceiver], px):F1}% noTrace={P(m[R + C.GiCmpNoTrace], px):F1}% ") +
                FormattableString.Invariant(
                $"before={M(before, px):G4} predicted={M(pred, px):G4} measured={M(meas, px):G4} ratio={(pred <= 0 ? 0 : meas / pred):F3} relative={(before <= 0 ? 0 : 100 * meas / before):F2}% ") +
                FormattableString.Invariant(
                $"mismatch={m[R + C.GiCmpMismatch]} darkened={m[R + C.GiCmpDarkened]} maxDelta={m[C.GiCmpMaxDelta] / C.GiCmpScale:G4} maxPredicted={m[C.GiCmpMaxPredicted] / C.GiCmpScale:G4} ") +
                FormattableString.Invariant(
                $"albedo={M(CmpSum(m, R, C.GiCmpAlbedo, C.GiCmpScale), acc):G4} irradiance={M(CmpSum(m, R, C.GiCmpIrradiance, 1048576f), acc):G4} fade={M(CmpSum(m, R, C.GiCmpFade, C.GiCmpScale), acc):G4} ") +
                FormattableString.Invariant(
                $"exposure={BitConverter.Int32BitsToSingle((int)m[C.GiCmpExposure]):G4} mode={m[C.GiCmpMode]} gain={BitConverter.Int32BitsToSingle((int)m[C.GiCmpIntensity]):G3} ") +
                FormattableString.Invariant(
                $"full px={fpx} accepted={P(facc, fpx):F1}% sky={P(m[F + C.GiCmpSky], fpx):F1}% noFace={P(m[F + C.GiCmpNoFace], fpx):F1}% outside={P(m[F + C.GiCmpOutside], fpx):F1}% ") +
                FormattableString.Invariant(
                $"notReceiver={P(m[F + C.GiCmpNotReceiver], fpx):F1}% noTrace={P(m[F + C.GiCmpNoTrace], fpx):F1}% predictedMean={M(CmpSum(m, F, C.GiCmpPredicted, C.GiCmpScale), fpx):G4} ") +
                FormattableString.Invariant(
                $"modelPx={m[C.GiCmpModelPixels]} nativeLuma={M(m[C.GiCmpNativeLuma] / (double)C.GiCmpLumaScale, m[C.GiCmpModelPixels]):G4} modelDirect={M(m[C.GiCmpModelDirect] / (double)C.GiCmpLumaScale, m[C.GiCmpModelPixels]):G4} modelToNative={(m[C.GiCmpNativeLuma] == 0 ? 0 : (double)m[C.GiCmpModelDirect] / m[C.GiCmpNativeLuma]):F3} modelOver={P(m[C.GiCmpModelOver], m[C.GiCmpModelPixels]):F1}%");
        }

        // One-word reading of the latest measurement for the panel.
        internal static string CompareVerdict(uint[] m)
        {
            int R = C.GiCmpRoi;
            uint px = m[R + C.GiCmpPixels];
            if (px == 0) return "no measurement yet";
            if (m[R + C.GiCmpMismatch] > px / 1000) return "MISMATCH: the target changed differently from the prediction";
            if (m[R + C.GiCmpLit] == 0) return "composite matches prediction, but adds nothing in the centre region";
            return "composite matches prediction: GI was added to the target";
        }

        // Main thread (Unity invokes readback callbacks in a later frame). Only the request's own copy is read.
        private void OnStats(Owned o, uint stamp, AsyncGPUReadbackRequest r)
        {
            if (owned != o) return; // released meanwhile: the copy is valid but no longer ours to report
            if (r.hasError) { readbackErrors++; if (readbackErrors <= 3) Log("gpu stats readback error"); return; }
            var data = r.GetData<uint>();
            if (data.Length < C.GiStatCount) { readbackErrors++; return; }
            // The stamp is written by the last kernel of the chain: a mismatch means that frame's work did not run.
            if (data[C.GiStatStamp] != stamp) { staleReadbacks++; if (staleReadbacks <= 3) Log(I($"gpu stats stamp={data[C.GiStatStamp]} expected={stamp}")); return; }
            for (int i = 0; i < C.GiStatCount; i++) gpuStats[i] = data[i];
            confirmedAt = Time.realtimeSinceStartupAsDouble;
            if (++confirmations == 1)
                Log(I($"gpu confirmed stamp={stamp} frame={Time.frameCount} ") + StatsText(gpuStats));
        }

        private void ReleaseDiagnostic(string why)
        {
            releasePending = false;
            var o = owned;
            var b = bundle;
            owned = null;
            bundle = null;
            voxels = null;
            Unconfirm();
            applied = default;
            
            
            int pending = o == null ? 0 : o.Dispose();
            b?.Dispose();
            if(OwnsClaim) Environment.SetEnvironmentVariable(Diagnostic.Claim,null,EnvironmentVariableTarget.Process);
            if(o==null && b==null)return;
            Log($"released why={why} owned={o != null} pendingReadbacks={pending} bundle={(b == null ? "none" : b.State.ToString())}");
        }

        // Culture-invariant formatting of several interpolated segments joined with '+'.
        private static string I(params FormattableString[] parts)
        {
            var b = new System.Text.StringBuilder();
            foreach (var f in parts) b.Append(FormattableString.Invariant(f));
            return b.ToString();
        }

        // Owned GPU resources. Created and destroyed in Update only, never inside a render callback.
        private sealed class Owned
        {
            internal RenderTexture Trace, Roi, SunTrace;
            internal ComputeBuffer FaceEd, FaceEi, FaceEs, Lights, Types, Palette, Rects, Flags, Stats, Compare, Probe;
            internal uint[] ProbeZero;
            internal bool ProbePending;
            internal int ProbeCountdown = 30;
            internal readonly uint[] StatsZero = new uint[C.GiStatCount];
            internal readonly uint[] CompareZero = new uint[C.GiCmpCount];
            internal int Pending;
            internal readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
            internal CustomSampler Sampler;
            internal Recorder Recorder;
            internal int Width, Height, TypesCount, RoiW, RoiH, LightCount, LoggedLights = -1;
            internal int TraceMode, TraceRefused = -1;   // 0.3.10: allocated GI resolution (C.GiResolution*)
            internal long Bytes;
            internal bool History, ClearPending = true;
            // 0.3.13: FaceEs holds last GI frame's display (PhxGiSmooth ran); otherwise its GI Stability mean restarts.
            internal bool EsValid;
            internal long LastX, LastY, LastZ;

            internal static Owned Create(int w, int h, int types, int mode)
            {
                int n = C.GiVolumeSize;
                var o = new Owned { Width = w, Height = h, TypesCount = types, RoiW = C.GiRoiExtent(w), RoiH = C.GiRoiExtent(h), TraceMode = mode };
                try
                {
                    o.Trace = Make(Describe(C.GiTraceExtent(w, mode), C.GiTraceExtent(h, mode), TextureDimension.Tex2D, 1, true), "trace", false);
                    var sd = Describe(C.GiTraceExtent(w, mode), C.GiTraceExtent(h, mode), TextureDimension.Tex2D, 1, true);
                    sd.graphicsFormat = GraphicsFormat.R16_SFloat;
                    o.SunTrace = Make(sd, "sun trace", false);
                    o.Probe = new ComputeBuffer(C.GiProbeWords(types), sizeof(uint)); // structured (Vulkan HLSLcc)
                    o.ProbeZero = new uint[C.GiProbeWords(types)];
                    // 0.6.5: centre-region colour immediately before (slice 0) and after (slice 1) the composite.
                    o.Roi = Make(Describe(o.RoiW, o.RoiH, TextureDimension.Tex2DArray, 2, false), "composite ROI", false);
                    o.FaceEd = new ComputeBuffer(n * n * n * C.GiFaceDirections, sizeof(uint));
                    o.FaceEi = new ComputeBuffer(n * n * n * C.GiFaceDirections, sizeof(uint));
                    o.FaceEs = new ComputeBuffer(n * n * n * C.GiFaceDirections, sizeof(uint)); // GI Softness / Stability display (0.3.12, 0.3.13)
                    o.Lights = new ComputeBuffer(C.GiMaxLights * C.GiLightStride, 16);
                    o.Types = new ComputeBuffer(n * n * n / 2, sizeof(uint));
                    o.Palette = new ComputeBuffer(types * C.GiPaletteFaces, 16);
                    o.Rects = new ComputeBuffer(types * C.GiPaletteFaces, 16);
                    o.Flags = new ComputeBuffer(types, sizeof(uint));
                    o.Stats = new ComputeBuffer(C.GiStatCount, sizeof(uint), ComputeBufferType.Raw);
                    o.Compare = new ComputeBuffer(C.GiCmpCount, sizeof(uint), ComputeBufferType.Raw);
                    o.Bytes = C.GiOwnedBytes(w, h, types, mode);
                    o.Sampler = CustomSampler.Create(C.GiProfilerSample, true);
                    o.Recorder = o.Sampler.GetRecorder();
                    if (o.Recorder != null) o.Recorder.enabled = true;
                    return o;
                }
                catch
                {
                    o.Dispose();
                    throw;
                }
            }

            // 0.3.10: new trace and sun trace at another GI resolution. Both are created before the old pair is
            // freed, so a failed allocation leaves the working resolution in place. Update only.
            internal string ResizeTrace(int mode)
            {
                RenderTexture t = null, s = null;
                try
                {
                    t = Make(Describe(C.GiTraceExtent(Width, mode), C.GiTraceExtent(Height, mode), TextureDimension.Tex2D, 1, true), "trace", false);
                    var sd = Describe(C.GiTraceExtent(Width, mode), C.GiTraceExtent(Height, mode), TextureDimension.Tex2D, 1, true);
                    sd.graphicsFormat = GraphicsFormat.R16_SFloat;
                    s = Make(sd, "sun trace", false);
                }
                catch (Exception e)
                {
                    Free(ref t); Free(ref s);
                    return e.GetType().Name + " " + e.Message;
                }
                Free(ref Trace); Free(ref SunTrace);
                Trace = t; SunTrace = s; TraceMode = mode; TraceRefused = -1;
                Bytes = C.GiOwnedBytes(Width, Height, TypesCount, mode);
                return null;
            }

            private static RenderTextureDescriptor Describe(int w, int h, TextureDimension dim, int depth, bool uav) =>
                new RenderTextureDescriptor(w, h, GraphicsFormat.R16G16B16A16_SFloat, 0)
                {
                    dimension = dim, volumeDepth = depth, msaaSamples = 1, useMipMap = false,
                    autoGenerateMips = false, enableRandomWrite = uav,
                };

            // Radiance volumes are sampled trilinearly with wrap addressing (toroidal storage).
            private static RenderTexture Make(RenderTextureDescriptor d, string label, bool radiance)
            {
                var rt = new RenderTexture(d)
                {
                    name = "PhoenixUltraGI " + label, hideFlags = HideFlags.HideAndDontSave,
                    filterMode = radiance ? FilterMode.Bilinear : FilterMode.Point,
                    wrapMode = radiance ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
                };
                if (!rt.Create())
                {
                    UnityEngine.Object.Destroy(rt);
                    throw new NotSupportedException(label + " allocation failed");
                }
                return rt;
            }

            private static void Free(ref RenderTexture rt)
            {
                var t = rt;
                rt = null;
                if (t == null) return;
                t.Release();
                UnityEngine.Object.Destroy(t);
            }

            private static void Free(ref ComputeBuffer b)
            {
                b?.Release();
                b = null;
            }

            // Returns the readbacks that were still pending. They complete before anything is freed.
            internal int Dispose()
            {
                int pending = Pending;
                if (pending > 0) AsyncGPUReadback.WaitAllRequests();
                Free(ref Trace);
                Free(ref Roi);
                Free(ref SunTrace);
                Free(ref FaceEd); Free(ref FaceEi); Free(ref FaceEs); Free(ref Lights); Free(ref Types); Free(ref Palette); Free(ref Rects); Free(ref Flags); Free(ref Stats); Free(ref Compare);
                Free(ref Probe);
                if (Recorder != null) Recorder.enabled = false;
                Recorder = null;
                Sampler = null;
                Block.Clear();
                return pending;
            }
        }

        private sealed partial class Diagnostic
        {
            // Process-wide claim, taken when activation starts. Released after cleanup.
            internal const string Claim = "INFERSSD_PHOENIX_GI065_CLAIMED";
            
            
            private double lastRecorded;
            private int lastMode=-1;
            private int reportedW, reportedH, viewportLogs;
            private int draws, visible, seenW, seenH, pauses, frameIndex, statsCountdown;
            private string paused;
            internal string Paused => paused;
            internal string Waiting { get; private set; } = "arming";
            internal int Visible => visible;
            internal bool Armed { get; private set; }
            internal bool Activated { get; private set; }
            internal Camera BoundCamera => camera;

            internal void Arm()
            {
                if (!Allowed(world) || string.IsNullOrEmpty(pinnedBundleSha256)) return;
                if (!plugin.OwnsClaim && Environment.GetEnvironmentVariable(Claim, EnvironmentVariableTarget.Process) != null)
                {
                    plugin.blocked="GI already active in another module";
                    return;
                }
                plugin.blocked=null;
                Armed = true;
            }

            // Update only.
            internal void Activate()
            {
                if (!Armed || Activated) return;
                if (Environment.GetEnvironmentVariable(Claim, EnvironmentVariableTarget.Process) != null)
                { EndWindow("claimed"); return; }
                Environment.SetEnvironmentVariable(Claim, plugin.claimToken, EnvironmentVariableTarget.Process);
                if (!plugin.OwnsClaim)
                { EndWindow("claim"); return; }
                if (seenW < 256 || seenH < 256) { EndWindow("size"); return; }
                // Scene data first: without the atlas and block data Route C has no albedo or geometry.
                var atlas = Palette.Atlas(out string why);
                if (atlas == null) { plugin.Log("blocker atlas " + why); EndWindow("atlas"); return; }
                why = Palette.Build(atlas.width, atlas.height, out var rects, out var flags, out int types, out int occluders, out int receivers, out plugin.variants);
                if (why != null) { plugin.Log("blocker palette " + why); EndWindow("palette"); return; }
                if (WorldScript.instance?.mPlayerFrustrum == null) { plugin.Log("blocker frustrum unavailable"); EndWindow("frustrum"); return; }
                int mode = plugin.resolution < 0 || plugin.resolution >= C.GiResolutionCode.Length ? C.GiResolutionHalf : plugin.resolution;
                long bytes = C.GiOwnedBytes(seenW, seenH, types, mode);
                if (bytes > C.GiMemoryBudgetBytes && mode != C.GiResolutionHalf) { mode = C.GiResolutionHalf; bytes = C.GiOwnedBytes(seenW, seenH, types, mode); }
                if (bytes > C.GiMemoryBudgetBytes) { plugin.Log(I($"blocker memory {bytes} > {C.GiMemoryBudgetBytes}")); EndWindow("memory"); return; }
                var loaded = PhoenixShaderBundle.TryLoad(typeof(NativeObserver).Assembly.Location, pinnedBundleSha256);
                if (loaded.State != PhoenixShaderBundle.LoadState.Ready)
                {
                    plugin.Log("bundle failed reason=" + loaded.FailureReason);
                    EndWindow("bundle");
                    return;
                }
                plugin.bundle = loaded;
                try { plugin.owned = Owned.Create(seenW, seenH, types, mode); }
                catch (Exception e)
                {
                    plugin.Log("owned failed " + e.GetType().Name + " " + e.Message);
                    EndWindow("owned");
                    return;
                }
                Activated = true;
                plugin.voxels = new VoxelWindow(plugin.variants);
                
                
                var o = plugin.owned;
                o.Rects.SetData(rects);
                o.Flags.SetData(flags);
                Prepare(loaded, o, atlas);
                plugin.Log($"activate gateStable={plugin.gate.Stable} frame={Time.frameCount} contract={C.ContractVersion} shader={loaded.MarkerShader.name} integrated");
                try { plugin.DumpMaterials(); } catch (Exception e) { plugin.Diag("material dump failed " + e.GetType().Name + " " + e.Message); }
                // 0.3.10: the runtime binding (segment material instance, texture instance id, mips): several TB_diffuse
                // resources exist in the native GPU memory report; this is the one the terrain material binds.
                plugin.Log(I($"atlas {atlas.name} {atlas.width}x{atlas.height} {atlas.graphicsFormat} srgb={GraphicsFormatUtility.IsSRGBFormat(atlas.graphicsFormat)} ",
                    $"types={types} occluders={occluders} receivers={receivers} binding=segmentMaterial:{SegmentMeshCreator.instance?.segmentMaterial?.name} id={atlas.GetInstanceID()} mips={atlas.mipmapCount}"));
                plugin.Log(I($"owned bytes={o.Bytes} ({o.Bytes / 1048576.0:F1} MiB of {C.GiMemoryBudgetBytes >> 20}) trace={o.Trace.width}x{o.Trace.height} res={C.GiResolutionPercent[o.TraceMode]}% rays={plugin.rays} ",
                    $"faces={C.GiVolumeSize}^3x6x2 RGB9E5 lights={C.GiMaxLights} types={C.GiVolumeSize}^3x2B palette={types}x3 roi={o.RoiW}x{o.RoiH}x2"));
            }

            // Palette from the atlas and cleared volumes, once, in Update on owned resources.
            private void Prepare(PhoenixShaderBundle b, Owned o, Texture atlas)
            {
                var cs = b.Capability;
                int K(string name) => b.KernelIndices[C.Kernel(name)];
                var cmd = new CommandBuffer { name = "Phoenix Ultra GI prepare" };
                try
                {
                    int entries = o.TypesCount * C.GiPaletteFaces;
                    int kp = K("PhxGiPalette");
                    // Raw atlas values: the game's terrain shader samples the same texture and format.
                    cmd.SetComputeVectorParam(cs, "_PhxGiFrame", new Vector4(0, 0, 0, 0));
                    cmd.SetComputeIntParams(cs, "_PhxGiCount", entries, 1, 0, 0);
                    cmd.SetComputeTextureParam(cs, kp, "_PhxGiAtlas", atlas);
                    cmd.SetComputeBufferParam(cs, kp, "_PhxGiRects", o.Rects);
                    cmd.SetComputeBufferParam(cs, kp, "_PhxGiTypeFlags", o.Flags);
                    cmd.SetComputeBufferParam(cs, kp, "_PhxGiPalette", o.Palette);
                    cmd.DispatchCompute(cs, kp, (entries + 63) / 64, 1, 1);
                    ClearFaces(cmd, b, o);
                    // 0.3.8: CPU copy of the palette for the albedo probe comparison and transport calibration.
                    o.Pending++;
                    cmd.RequestAsyncReadback(o.Palette, r => { o.Pending--; plugin.OnPalette(o, r); });
                    Graphics.ExecuteCommandBuffer(cmd);
                }
                finally { cmd.Release(); }
            }

            // Both face caches to zero (allocation, and every OFF -> ON).
            private static void ClearFaces(CommandBuffer cmd, PhoenixShaderBundle b, Owned o)
            {
                var cs = b.Capability;
                int kc = b.KernelIndices[C.Kernel("PhxGiClear")];
                int g = C.GiVolumeSize / 4;
                cmd.SetComputeBufferParam(cs, kc, "_PhxGiFaceEd", o.FaceEd);
                cmd.SetComputeBufferParam(cs, kc, "_PhxGiFaceEi", o.FaceEi);
                cmd.DispatchCompute(cs, kc, g, g, g);
                o.ClearPending = false;
                o.EsValid = false;
            }

            internal void EndWindow(string reason)
            {
                if (!Armed) return;
                Armed = false;
                // Leaving the world detaches the pass (indicator hidden outside Playing). Everything else
                // ends this GI binding and is shown as BLOCKED with the reason.
                if (reason != "detach")
                    plugin.blocked = reason == "fault" && plugin.fault != null ? "fault: " + plugin.fault.Message :
                        reason == "rejected" ? "camera or world changed" : reason;
                plugin.releasePending = true; // Released in the next Update, never mid-callback.
                plugin.Log($"gi stop reason={reason} accepted={executed} visible={visible} camera={boundCamera} draws={draws} pauses={pauses}");
            }

            private bool StillBound(CustomPassContext ctx)
            {
                var v = plugin.volume;
                var view = new View(GameState.State, true);
                return plugin.pass == this && plugin.running && plugin.registered && owner == plugin &&
                    plugin.fault == null && view.Failure == null && Matches(view.Player, view.World, view.Asset) &&
                    Allowed(world) && ctx.hdCamera.camera == camera && v != null && v.isActiveAndEnabled &&
                    v.targetCamera == camera && v.customPasses.Count == 1 && v.customPasses[0] == this &&
                    injectionPoint == CustomPassInjectionPoint.AfterOpaqueAndSky;
            }

            // Fresh read inside the callback in addition to the latched Update gate.
            private string Presentable() =>
                !plugin.gate.Ready ? "gate/" + (plugin.gate.Reason ?? "settling") :
                VisibilityRules.Evaluate(plugin.CaptureVisibility(null));

            private static string Describe(RTHandle h)
            {
                var rt = h?.rt;
                return rt == null ? "null" :
                    $"{rt.dimension}/{rt.graphicsFormat}/{rt.depthStencilFormat}/{rt.width}x{rt.height}x{rt.volumeDepth}/aa{rt.antiAliasing}";
            }

            // Camera buffer accepted only as a mono one-slice single-sample array of the HDRP format.
            private static RenderTexture Optional(RTHandle h, GraphicsFormat format, int w, int hh)
            {
                var rt = h?.rt;
                return rt != null && rt.dimension == TextureDimension.Tex2DArray && rt.volumeDepth == 1 &&
                    rt.graphicsFormat == format && rt.antiAliasing == 1 && !rt.bindTextureMS &&
                    rt.width >= w && rt.height >= hh ? rt : null;
            }

            private static string DynamicResolution()
            {
                var d = DynamicResolutionHandler.instance;
                return d == null ? "none" : I($"scaling={d.DynamicResolutionEnabled()}/hardwareRequested={d.RequestsHardwareDynamicResolution()}/hardwareActive={d.HardwareDynamicResIsEnabled()}");
            }

            // Skips this frame and restarts the fresh visible counter. GI resumes by itself.
            private void Pause(string why)
            {
                visible = 0;
                Waiting = "paused: " + why;
                if (paused != why) plugin.Unconfirm();
                if (paused == why || draws == 0) return; // before the first GI frame the gate already logs why
                paused = why;
                CountOne(ref pauses);
                if (pauses <= 12) plugin.Log($"gi paused reason={why} frame={Time.frameCount} draws={draws}");
            }

            private void DrawGi(CustomPassContext ctx)
            {
                if (!Armed) return;
                seenW = Math.Max(camera.pixelWidth, ctx.hdCamera.actualWidth);
                seenH = Math.Max(camera.pixelHeight, ctx.hdCamera.actualHeight);
                string hidden = Presentable();
                if (hidden != null) { Pause("visibility " + hidden); return; }
                // Reserve native capacity once. Dispatch and sample only the active HDRP rectangle.
                float hwX = ScalableBufferManager.widthScaleFactor, hwY = ScalableBufferManager.heightScaleFactor;

                CountOne(ref visible);
                if (!Activated) { Waiting = "world gate"; return; }
                if (visible < StartAfterVisible) { Waiting = I($"visible frames {visible}/{StartAfterVisible}"); return; }
                if (!StillBound(ctx)) { EndWindow("guard"); return; }

                var o = plugin.owned;
                var b = plugin.bundle;
                var vox = plugin.voxels;
                var paint = b?.MarkerMaterial;
                if (o == null || b == null || vox == null || b.State != PhoenixShaderBundle.LoadState.Ready || paint == null ||
                    paint.shader == null || !paint.shader.isSupported)
                    throw new NotSupportedException("lost GI resources");
                if (!plugin.giEnabled) { paused = "off"; return; } // OFF: no GI GPU work at all (ON/OFF comparison)
                if (!vox.Committed) { Waiting = "block data"; return; } // first window snapshot still being copied
                Waiting = "GPU confirmation";
                if (paused != null && paused != "off" && pauses <= 12) plugin.Log($"gi resumed after={paused} frame={Time.frameCount}");
                paused = null;

                var color = ctx.cameraColorBuffer;
                var crt = color?.rt;
                if (crt == null || crt.dimension != TextureDimension.Tex2DArray || crt.volumeDepth != 1 ||
                    crt.graphicsFormat != GraphicsFormat.R16G16B16A16_SFloat || crt.antiAliasing != 1 ||
                    crt.bindTextureMS || ctx.hdCamera.msaaEnabled || camera.stereoEnabled || TextureXR.slices != 1)
                    throw new NotSupportedException("expected mono one-slice RGBA16F array with one sample");
                int w = ctx.hdCamera.actualWidth, h = ctx.hdCamera.actualHeight;
                // Software dynamic resolution may shrink the actual viewport: every kernel takes the
                // actual extent. Growing beyond the allocation fails closed.
                if (w > o.Width || h > o.Height) throw new NotSupportedException("camera size grew beyond the allocation");
                var p = color.rtHandleProperties;
                var rect = camera.rect;
                if (!GiViewport.Axis(w, p.currentViewportSize.x, camera.pixelWidth, hwX, crt.useDynamicScale) ||
                    !GiViewport.Axis(h, p.currentViewportSize.y, camera.pixelHeight, hwY, crt.useDynamicScale))
                {
                    Pause(I($"viewport mismatch actual={w}x{h} rt={p.currentViewportSize} scale={hwX:F4},{hwY:F4}"));
                    return;
                }
                if (crt.width < w || crt.height < h ||
                    rect.x != 0 || rect.y != 0 || rect.width != 1 || rect.height != 1)
                    throw new NotSupportedException("unverified viewport or scale");
                var depth = ctx.cameraDepthBuffer?.rt;
                if (depth == null || depth.dimension != TextureDimension.Tex2DArray || depth.volumeDepth != 1 ||
                    depth.depthStencilFormat == GraphicsFormat.None || depth.antiAliasing != 1 || depth.bindTextureMS ||
                    depth.width < w || depth.height < h)
                    throw new NotSupportedException("expected mono one-slice single-sample depth array");
                var normal = Optional(ctx.cameraNormalBuffer, GraphicsFormat.R8G8B8A8_UNorm, w, h);
                if (normal == null) throw new NotSupportedException("GI requires the HDRP normal buffer (R8G8B8A8_UNorm array)");
                // 0.3.8 receiver albedo: HDRP GBuffer0 when deferred and verified, else the palette.
                var gbuffer0 = plugin.GBuffer0(ctx, w, h, out string baseWhy);
                int albedoMode = gbuffer0 != null ? C.GiAlbedoGBuffer : C.GiAlbedoPalette;
                plugin.NoteBase(gbuffer0 != null ? I($"HDRP GBuffer0 litShaderMode={ctx.hdCamera.frameSettings.litShaderMode} {gbuffer0.dimension}/{gbuffer0.graphicsFormat}/{gbuffer0.width}x{gbuffer0.height}") : "palette (" + baseWhy + ")");
                Texture baseTex = gbuffer0 != null ? (Texture)gbuffer0 : normal; // bound in every case (unused in palette mode)

                bool uvTop = SystemInfo.graphicsUVStartsAtTop;
                float flipY = uvTop ? -1f : 1f;
                float ySign = uvTop ? -1f : 1f;  // HDRP ComputeClipSpacePosition convention (T2 live verified)
                bool reversedZ = SystemInfo.usesReversedZBuffer;
                bool relative = ShaderConfig.s_CameraRelativeRendering != 0;
                var vc = ctx.hdCamera.mainViewConstants;
                var inv = vc.invViewProjMatrix;
                var cam = vc.worldSpaceCameraPos;
                // 0.3.10: extent and divisor code of the allocated trace (Update reallocates on a resolution change).
                int traceCode = C.GiResolutionCode[o.TraceMode];
                int tw = C.GiTraceExtent(w, o.TraceMode), th = C.GiTraceExtent(h, o.TraceMode);
                if (tw > o.Trace.width || th > o.Trace.height) throw new NotSupportedException("trace smaller than the camera extent");
                int n = C.GiVolumeSize;
                // Validated settings, read once for the whole frame (the panel changes them only in Update).
                var s = plugin.settings;
                float intensity = s.Intensity, traceCells = s.TraceCells;
                int view = s.View;
                // Invalidate old readbacks on a mode transition. A diagnostic replacement
                // cannot serve as evidence of additive Normal output.
                if (lastMode!=view) {
                    lastMode=view; plugin.Unconfirm(); plugin.cmpConfirmations=0;
                }
                int drawPass = view == C.GiViewNormal ? C.PassGiComposite : C.PassGiView;
                // 0.6.5 measurement region: the centred 1/8 x 1/8 of the actual camera.
                int rw = Math.Min(o.RoiW, w), rh = Math.Min(o.RoiH, h), rx = (w - rw) / 2, ry = (h - rh) / 2;
                int entries = o.TypesCount * C.GiPaletteFaces;
                if (draws == 0)
                    plugin.Log(I($"gi frame={Time.frameCount} actual={w}x{h} rt={crt.width}x{crt.height} scale={p.rtHandleScale.x:F4},{p.rtHandleScale.y:F4} ",
                        $"drs={DynamicResolution()} hwScale={hwX:F4},{hwY:F4} cameraRelative={relative} uvTop={uvTop} reversedZ={reversedZ} ",
                        $"injection={injectionPoint} depth={Describe(ctx.cameraDepthBuffer)} normal={Describe(ctx.cameraNormalBuffer)} trace={tw}x{th} res={C.GiResolutionPercent[o.TraceMode]}% ",
                        $"motion={Describe(ctx.cameraMotionVectorsBuffer)} motionFS={ctx.hdCamera.frameSettings.IsEnabled(FrameSettingsField.MotionVectors)} ",
                        $"opaqueMV={ctx.hdCamera.frameSettings.IsEnabled(FrameSettingsField.ObjectMotionVectors)} litMode={ctx.hdCamera.frameSettings.litShaderMode} ",
                        $"origin={plugin.unityOrigin.x:F0},{plugin.unityOrigin.y:F0},{plugin.unityOrigin.z:F0} cam={cam.x:F2},{cam.y:F2},{cam.z:F2}"));

                var cmd = ctx.cmd;
                var cs = b.Capability;
                int K(string name) => b.KernelIndices[C.Kernel(name)];
                int wrapX = C.GiWrap(vox.OriginX), wrapY = C.GiWrap(vox.OriginY), wrapZ = C.GiWrap(vox.OriginZ);
                var origin = plugin.unityOrigin;
                var target = new RenderTargetIdentifier(color.nameID, 0, CubemapFace.Unknown, 0);
                bool sampleOpen = false;
                try
                {
                    cmd.BeginSample(o.Sampler);
                    sampleOpen = true;
                    cmd.SetBufferData(o.Stats, o.StatsZero); // stage counters of this frame only
                    cmd.SetComputeMatrixParam(cs, "_PhxGiInvViewProj", inv);
                    cmd.SetComputeVectorParam(cs, "_PhxGiCamera", new Vector4(cam.x, cam.y, cam.z, relative ? 1 : 0));
                    cmd.SetComputeVectorParam(cs, "_PhxGiOrigin", new Vector4(origin.x, origin.y, origin.z, 1));
                    cmd.SetComputeIntParams(cs, "_PhxGiWrap", wrapX, wrapY, wrapZ, n);
                    double now = Time.realtimeSinceStartupAsDouble;
                    double gap = now-lastRecorded;
                    bool history = o.History && gap>=0 && gap<0.25;
                    lastRecorded=now;
                    cmd.SetComputeIntParams(cs, "_PhxGiShift", history ? (int)(vox.OriginX - o.LastX) : 0, history ? (int)(vox.OriginY - o.LastY) : 0,
                        history ? (int)(vox.OriginZ - o.LastZ) : 0, history ? 1 : 0);
                    cmd.SetComputeVectorParam(cs, "_PhxGiFrame", new Vector4(ySign, reversedZ ? 1 : 0, frameIndex++ & 0xFFFF, 0));
                    cmd.SetComputeIntParams(cs, "_PhxGiExtent", w, h, tw, th);
                    // Indirect accumulation: exponential moving average with time constant GiGatherTau.
                    float alpha = Mathf.Clamp(1f - Mathf.Exp(-Mathf.Clamp((float)gap, 0.002f, 0.25f) / C.GiGatherTau), 0.02f, 1f);
                    // GI Stability (0.3.13: display alpha of PhxGiSmooth, 0 = off) and GI Softness (filter sigma in
                    // cells, 0 = off). Neither reaches the gather: light transport is the 0.3.11 one for every setting.
                    float stableAlpha = view == C.GiViewDirect ? 0f : C.GiStableAlpha(gap, plugin.stability);
                    float softSigma = view == C.GiViewDirect ? 0f : C.GiSoftSigma(plugin.softness);
                    bool display = softSigma > 0f || stableAlpha > 0f;
                    if (o.ClearPending) o.EsValid = false;
                    // The display mean continues only from last GI frame's display of the same cells (history).
                    float displayAlpha = display && o.EsValid && history ? stableAlpha : 0f;
                    cmd.SetComputeVectorParam(cs, "_PhxGiTune", new Vector4(alpha, displayAlpha, softSigma, traceCells));
                    cmd.SetComputeVectorArrayParam(cs, "_PhxGiChange", plugin.changeSpheres);
                    cmd.SetComputeIntParams(cs, "_PhxGiCount", entries, traceCode, plugin.rays, o.LightCount);
                    var sunMissing = plugin.sunMissing;
                    cmd.SetComputeVectorParam(cs, "_PhxGiSky", plugin.skyParams);
                    cmd.SetComputeVectorParam(cs, "_PhxGiSunDir", plugin.sunDir);
                    cmd.SetComputeVectorParam(cs, "_PhxGiSunMissing", new Vector4(sunMissing.x, sunMissing.y, sunMissing.z, albedoMode));
                    if (o.ClearPending) ClearFaces(cmd, b, o);
                    // 1. Direct irradiance of every receiving face in the window from the game's lights.
                    int kd = K("PhxGiDirect");
                    cmd.SetComputeBufferParam(cs, kd, "_PhxGiTypes", o.Types);
                    cmd.SetComputeBufferParam(cs, kd, "_PhxGiPaletteRO", o.Palette);
                    cmd.SetComputeBufferParam(cs, kd, "_PhxGiLights", o.Lights);
                    cmd.SetComputeBufferParam(cs, kd, "_PhxGiFaceEd", o.FaceEd);
                    cmd.SetComputeBufferParam(cs, kd, "_PhxGiStats", o.Stats);
                    cmd.DispatchCompute(cs, kd, n / 4, n / 4, n / 4);
                    // 2. Indirect irradiance: hemisphere gather over the faces' outgoing radiance (all bounces).
                    int kg = K("PhxGiGather");
                    cmd.SetComputeBufferParam(cs, kg, "_PhxGiTypes", o.Types);
                    cmd.SetComputeBufferParam(cs, kg, "_PhxGiPaletteRO", o.Palette);
                    cmd.SetComputeBufferParam(cs, kg, "_PhxGiFaceEd", o.FaceEd);
                    cmd.SetComputeBufferParam(cs, kg, "_PhxGiFaceEi", o.FaceEi);
                    cmd.SetComputeBufferParam(cs, kg, "_PhxGiStats", o.Stats);
                    cmd.DispatchCompute(cs, kg, n / 4, n / 4, n / 4);
                    // 2b. GI Softness / GI Stability: display filter of E_i into FaceEs, read only by the trace.
                    if (display)
                    {
                        int ks = K("PhxGiSmooth");
                        cmd.SetComputeBufferParam(cs, ks, "_PhxGiTypes", o.Types);
                        cmd.SetComputeBufferParam(cs, ks, "_PhxGiPaletteRO", o.Palette);
                        cmd.SetComputeBufferParam(cs, ks, "_PhxGiFaceEi", o.FaceEi);
                        cmd.SetComputeBufferParam(cs, ks, "_PhxGiFaceOut", o.FaceEs);
                        cmd.DispatchCompute(cs, ks, n / 4, n / 4, n / 4);
                    }
                    o.EsValid = display;
                    // 3. Per receiver texel: the face's indirect irradiance / pi, interpolated over coplanar faces.
                    int kt = K("PhxGiTrace");
                    cmd.SetComputeTextureParam(cs, kt, "_PhxGiDepth", depth, 0, RenderTextureSubElement.Depth);
                    cmd.SetComputeTextureParam(cs, kt, "_PhxGiNormal", normal);
                    cmd.SetComputeBufferParam(cs, kt, "_PhxGiTypes", o.Types);
                    cmd.SetComputeBufferParam(cs, kt, "_PhxGiPaletteRO", o.Palette);
                    // Direct view: the trace interpolates E_d instead of E_i (same kernel, same binding name);
                    // with GI Softness or GI Stability the display field (0.3.12, 0.3.13).
                    cmd.SetComputeBufferParam(cs, kt, "_PhxGiFaceEi", view == C.GiViewDirect ? o.FaceEd : display ? o.FaceEs : o.FaceEi);
                    cmd.SetComputeTextureParam(cs, kt, "_PhxGiTraceOut", o.Trace);
                    cmd.SetComputeTextureParam(cs, kt, "_PhxGiSunOut", o.SunTrace);
                    cmd.SetComputeBufferParam(cs, kt, "_PhxGiStats", o.Stats);
                    uint stamp = C.GiStatStampOf(frameIndex - 1);   // _PhxGiFrame.z of this frame
                    cmd.DispatchCompute(cs, kt, (tw + 7) / 8, (th + 7) / 8, 1);
                    // 0.3.8 albedo probe: GBuffer0 per palette entry, every GiProbeEvery GI frames (deferred only).
                    if (albedoMode == C.GiAlbedoGBuffer && plugin.probeSum != null && !o.ProbePending && --o.ProbeCountdown <= 0)
                    {
                        o.ProbeCountdown = C.GiProbeEvery;
                        o.ProbePending = true;
                        int kpr = K("PhxGiAlbedoProbe");
                        int pw = (w + C.GiProbeStride - 1) / C.GiProbeStride, ph = (h + C.GiProbeStride - 1) / C.GiProbeStride;
                        cmd.SetBufferData(o.Probe, o.ProbeZero);
                        cmd.SetComputeIntParams(cs, "_PhxGiCmpMode", C.GiProbeStride, 0, 0, 0);
                        cmd.SetComputeTextureParam(cs, kpr, "_PhxGiDepth", depth, 0, RenderTextureSubElement.Depth);
                        cmd.SetComputeTextureParam(cs, kpr, "_PhxGiNormal", normal);
                        cmd.SetComputeTextureParam(cs, kpr, "_PhxGiBase", baseTex);
                        cmd.SetComputeBufferParam(cs, kpr, "_PhxGiTypes", o.Types);
                        cmd.SetComputeBufferParam(cs, kpr, "_PhxGiPaletteRO", o.Palette);
                        cmd.SetComputeBufferParam(cs, kpr, "_PhxGiProbe", o.Probe);
                        cmd.DispatchCompute(cs, kpr, (pw + 7) / 8, (ph + 7) / 8, 1);
                        o.Pending++;
                        int epoch = plugin.confirmEpoch;
                        cmd.RequestAsyncReadback(o.Probe, r => { o.Pending--; if (epoch == plugin.confirmEpoch) plugin.OnProbe(o, stamp, r); else o.ProbePending = false; });
                    }
                    // Every GiStatsEveryFrames GI frames (and the first), at most two measured frames in flight
                    // (each reads back the stage counters and the composite measurement).
                    bool measure = false;
                    if ((--statsCountdown <= 0 || plugin.statsSoon) && o.Pending < 3)
                    {
                        plugin.statsSoon = false;
                        statsCountdown = C.GiStatsEveryFrames;
                        plugin.expectedStamp = stamp;
                        plugin.Readback(cmd, o, stamp);
                        measure = true;
                    }
                    // 6. Additive composite into camera colour slice 0 (reads depth, normal, trace,
                    //    block types and palette; never the colour it writes).
                    var k = o.Block;
                    k.Clear();
                    k.SetTexture("_PhxDepth", depth, RenderTextureSubElement.Depth);
                    k.SetTexture("_PhxNormal", normal);
                    k.SetTexture("_PhxGiTrace", o.Trace);
                    k.SetTexture("_PhxGiSunTrace", o.SunTrace);
                    k.SetTexture("_PhxGiBase", baseTex);
                    k.SetVector("_PhxGiSun", sunMissing);
                    k.SetVector("_PhxGiAlbedoMode", new Vector4(albedoMode, 0, 0, 0));
                    k.SetBuffer("_PhxGiTypes", o.Types);
                    k.SetBuffer("_PhxGiPaletteRO", o.Palette);
                    k.SetMatrix(C.InvViewProjUniform, inv);
                    k.SetVector("_PhxBufferInfo", new Vector4(w, h, ySign, n));
                    k.SetVector("_PhxBufferFlags", new Vector4(1, 0, reversedZ ? 1 : 0, 0));
                    k.SetVector("_PhxCameraPosWS", new Vector4(cam.x, cam.y, cam.z, relative ? 1 : 0));
                    k.SetVector("_PhxGiOrigin", new Vector4(origin.x, origin.y, origin.z, 1));
                    k.SetVector("_PhxGiWrap", new Vector4(wrapX, wrapY, wrapZ, n));
                    k.SetVector("_PhxGiExtent", new Vector4(tw, th, traceCode, entries)); // code < 2^24: exact as float
                    k.SetVector("_PhxGiView", new Vector4(C.GiFadeStart, C.GiFadeEnd, intensity, view));
                    k.SetFloat("_PhxFlipY", flipY);
                    k.SetFloat("_PhxClipZ", C.MarkerClipZ);
                    if (!StillBound(ctx)) { EndWindow("late guard"); return; }
                    // Measured frames: the target region immediately before the draw (nothing else writes the
                    // camera colour between this copy and the draw).
                    if (measure)
                    {
                        cmd.SetBufferData(o.Compare, o.CompareZero);
                        cmd.CopyTexture(color.nameID, 0, 0, rx, ry, rw, rh, o.Roi, 0, 0, 0, 0);
                    }
                    cmd.SetRenderTarget(target, RenderBufferLoadAction.Load, RenderBufferStoreAction.Store);
                    cmd.SetViewport(new Rect(0, 0, w, h));
                    cmd.DrawProcedural(Matrix4x4.identity, paint, drawPass, MeshTopology.Triangles,
                        C.PassVertexCounts[drawPass], 1, k);
                    if (measure)
                    {
                        // ... and immediately after it, then classify and compare on the GPU (same frame).
                        cmd.CopyTexture(color.nameID, 0, 0, rx, ry, rw, rh, o.Roi, 1, 0, 0, 0);
                        int kc = K("PhxGiCompare");
                        cmd.SetComputeIntParams(cs, "_PhxGiCount", entries, traceCode, 0, 0);
                        cmd.SetComputeVectorParam(cs, "_PhxGiCmpView", new Vector4(C.GiFadeStart, C.GiFadeEnd, intensity, 0));
                        cmd.SetComputeTextureParam(cs, kc, "_PhxGiDepth", depth, 0, RenderTextureSubElement.Depth);
                        cmd.SetComputeTextureParam(cs, kc, "_PhxGiNormal", normal);
                        cmd.SetComputeTextureParam(cs, kc, "_PhxGiTraceIn", o.Trace);
                        cmd.SetComputeTextureParam(cs, kc, "_PhxGiSunIn", o.SunTrace);
                        cmd.SetComputeTextureParam(cs, kc, "_PhxGiBase", baseTex);
                        cmd.SetComputeTextureParam(cs, kc, "_PhxGiRoi", o.Roi);
                        // 0.3.10 light-model consistency (words 60-63): the compare kernel reconstructs E_d per ROI pixel.
                        cmd.SetComputeBufferParam(cs, kc, "_PhxGiFaceEi", o.FaceEd);
                        cmd.SetComputeBufferParam(cs, kc, "_PhxGiTypes", o.Types);
                        cmd.SetComputeBufferParam(cs, kc, "_PhxGiPaletteRO", o.Palette);
                        cmd.SetComputeBufferParam(cs, kc, "_PhxGiCompare", o.Compare);
                        cmd.SetComputeIntParams(cs, "_PhxGiCmpRect", rx, ry, rw, rh);
                        cmd.SetComputeIntParams(cs, "_PhxGiCmpMode", 1, C.GiCmpRoi, 1, view);
                        cmd.DispatchCompute(cs, kc, (rw + 7) / 8, (rh + 7) / 8, 1);
                        int fw = (w + C.GiCmpFullStride - 1) / C.GiCmpFullStride, fh = (h + C.GiCmpFullStride - 1) / C.GiCmpFullStride;
                        cmd.SetComputeIntParams(cs, "_PhxGiCmpRect", 0, 0, fw, fh);
                        cmd.SetComputeIntParams(cs, "_PhxGiCmpMode", C.GiCmpFullStride, C.GiCmpFull, 0, view);
                        cmd.DispatchCompute(cs, kc, (fw + 7) / 8, (fh + 7) / 8, 1);
                        plugin.ReadbackCompare(cmd, o, stamp);
                    }
                    cmd.EndSample(o.Sampler); // the GI sample now covers the composite too
                    sampleOpen = false;
                    CountOne(ref draws);
                    if ((reportedW != w || reportedH != h) && viewportLogs < 32)
                    {
                        reportedW = w; reportedH = h; viewportLogs++;
                        plugin.Log(I($"GI viewport frame={Time.frameCount} actual={w}x{h} trace={tw}x{th} scale={hwX:F4},{hwY:F4} view={view} draws={draws}"));
                    }
                    plugin.applied = new GiApplied(s, drawPass);
                    o.History = true;
                    o.LastX = vox.OriginX; o.LastY = vox.OriginY; o.LastZ = vox.OriginZ;
                }
                finally
                {
                    if (sampleOpen) cmd.EndSample(o.Sampler);
                    CoreUtils.SetRenderTarget(cmd, color, ClearFlag.None);
                    cmd.SetViewport(new Rect(0, 0, w, h));
                }
                if (draws == 1)
                    plugin.Log($"gi recorded accepted={executed} visible={visible} frame={last} camera={boundCamera} slice=0 viewport=0,0,{w},{h} pass={drawPass} roi={rw}x{rh}@{rx},{ry}");
            }
        }
    }
}

