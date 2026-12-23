// Phoenix Ultra GI shader bundle contract. Contract 0.3.13-gi (0.3.13: PhxGiSmooth local linear fit keeps light gradients; 0.3.12: GI Softness kernel PhxGiSmooth, GI Stability
// in the gather, surface smoothness view 5; 0.3.10: 8..128 gather rays, 50 / 75 / 100 % trace
// resolution, light-model consistency words 60-63; 0.3.9: near-field face-mean injection, 64 lights, cubic
// B-spline trace reconstruction, grazing-angle composite fallback; 0.3.8: HDRP albedo probe, room-independent sun,
// storage scale, area rectangles, direct and albedo views).
// Plain C# with no UnityEditor or UnityEngine dependency. It is shared by:
//  - the Editor build scripts in this builder project, and
//  - the offline runtime-reference loader (tools/PhoenixShaderBuilder/RuntimeReference),
// so names, passes, kernels and versions cannot drift between build and load.
namespace InferSSD.PhoenixUltraGI.Shaders
{
    public static class PhoenixShaderContract
    {
        public const string ContractVersion = "0.3.13-gi";

        // Exact toolchain. Game: Phoenix 1.00d, data.unity3d header 6000.2.7f2,
        // LIVE log revision 2b518236b676. Package cache suffixes come from the
        // installed game assemblies' embedded source paths.
        public const string UnityVersion = "6000.2.7f2";
        public const string UnityRevision = "2b518236b676";
        public const string HdrpPackage = "com.unity.render-pipelines.high-definition";
        public const string CorePackage = "com.unity.render-pipelines.core";
        public const string HdrpVersion = "17.2.0";
        public const string CoreVersion = "17.2.0";
        public const string HdrpPackageCacheSuffix = "01f8b51ba9fc";
        public const string CorePackageCacheSuffix = "67f868dbad82";

        // Bundle identity and placement inside the mod's version folder.
        public const string BundleFolder = "GI";
        public const string BundleFileName = "phoenix_ultra_gi_shaders.bundle";

        // Assets (addressable names are exact. Load-by-file-name is disabled).
        public const string MarkerAssetPath = "Assets/PhoenixUltraGI/Shaders/PhoenixMarker.shader";
        public const string MarkerAssetName = "PhoenixMarker";
        public const string MarkerShaderName = "Hidden/InferSSD/PhoenixUltraGI/Marker";
        public const string CapabilityAssetPath = "Assets/PhoenixUltraGI/Compute/PhoenixCapability.compute";
        public const string CapabilityAssetName = "PhoenixCapability";

        public static readonly string[] SourceFiles =
        {
            "Assets/PhoenixUltraGI/Shaders/PhoenixCommon.hlsl",
            "Assets/PhoenixUltraGI/Shaders/PhoenixMarker.hlsl",
            "Assets/PhoenixUltraGI/Compute/PhoenixGI.hlsl",
            MarkerAssetPath,
            CapabilityAssetPath,
        };

        // Marker shader passes, in pass-index order.
        public const int PassMarker = 0;
        public const int PassArrayView = 1;
        public const int PassAdditiveComposite = 2;
        public const int PassBufferView = 3;
        public const int PassGiComposite = 4;
        // 0.6.5: same GI programs as pass 4 but Blend Off (replaces the colour) for the temporary
        // development views "indirect lighting only" and "GI contribution".
        public const int PassGiView = 5;
        public static readonly string[] MarkerPasses = { "PhoenixMarker", "PhoenixArrayView", "PhoenixAdditiveComposite", "PhoenixBufferView", "PhoenixGIComposite", "PhoenixGIView" };

        // T2 buffer view: one draw of TileCount quads (6 vertices each) in a TileColumns x TileRows
        // panel. Tile order is fixed and mirrored by PHX_TILE_* in PhoenixCommon.hlsl.
        public const int TileColumns = 4;
        public const int TileRows = 2;
        public const int TileCount = TileColumns * TileRows;
        public static readonly string[] Tiles =
        {
            "colour copy", "eye distance", "decoded normal", "world grid",
            "normal agreement", "motion vectors", "3D UAV slices", "array slices + exposure",
        };
        public static readonly int[] PassVertexCounts = { 12, 6, 3, 6 * TileCount, 3, 3 };

        public static readonly string[] MarkerProperties =
        {
            "_PhxRectNdc", "_PhxIndicatorNdc", "_PhxColor", "_PhxIndicatorColor", "_PhxFlipY", "_PhxClipZ",
            "_PhxViewParams", "_PhxSourceInfo", "_PhxViewScale", "_PhxViewBias", "_PhxUseExposure", "_PhxIntensity",
            "_PhxPanelRectNdc", "_PhxBufferInfo", "_PhxBufferFlags", "_PhxCameraPosWS",
            "_PhxGiOrigin", "_PhxGiWrap", "_PhxGiExtent", "_PhxGiView",
            "_PhxGiSun", "_PhxGiAlbedoMode",
        };

        // Texture properties of the buffer view pass, declared in Properties (2DArray / 3D) so the
        // runtime can verify them with HasProperty. Values always come from a MaterialPropertyBlock.
        public static readonly string[] TextureProperties =
        {
            "_PhxColorCopy", "_PhxDepth", "_PhxNormal", "_PhxMotion", "_PhxVolume", "_PhxSliceTest",
            "_PhxGiTrace", "_PhxGiSunTrace", "_PhxGiBase",
        };
        // Structured buffers of the GI composite pass (bound per draw, cannot be declared in Properties).
        public static readonly string[] GiCompositeBuffers = { "_PhxGiTypes", "_PhxGiPaletteRO" };
        // Matrix uniform (cannot be declared in Properties). Set per draw and per dispatch.
        public const string InvViewProjUniform = "_PhxInvViewProj";
        // HDRP's global exposure texture (1x1 R32G32_SFloat: x = multiplier, y = EV100). Bound by
        // HDRP each frame with SetGlobalTexture. Read by name, never set by this mod.
        public const string HdrpExposureTexture = "_ExposureTexture";

        // T2 diagnostic window after the fresh visible counter reaches its start value.
        public const double BufferWindowSeconds = 6.0;
        public const int PanelMarginPx = 48;
        public const int TileDivisor = 6; // each tile is 1/6 of the target in each dimension

        // Panel rect (xMin, yMin, xMax, yMax) in screen-oriented NDC (+y = screen top once the
        // vertex program applies _PhxFlipY, which T1 measured live). Anchored bottom-left.
        public static float[] PanelRectNdc(int width, int height)
        {
            float w = System.Math.Max(width, 1), h = System.Math.Max(height, 1);
            float x0 = -1f + 2f * PanelMarginPx / w, y0 = -1f + 2f * PanelMarginPx / h;
            return new[] { x0, y0, x0 + 2f * TileColumns / TileDivisor, y0 + 2f * TileRows / TileDivisor };
        }

        // Owned capability resources (bounded, allocated once per activation).
        public const int Volume3DSize = 32;          // RGBA16F 32^3 3D UAV (256 KiB)
        public const int SliceTestSize = 64;         // RGBA16F 64x64x2 array UAV (64 KiB)
        public const int SliceTestSlices = 2;
        public const int SliceTestCheckedSlice = 1;  // checksum reads slice 1: proves slice addressing

        // Buffer probe (PhxBufferProbe): one sample every ProbeStep pixels, stats as uint.
        public const int ProbeStep = 16;
        public const int ProbeStatsEntries = 24;
        public static readonly string[] ProbeStats =
        {
            "samples", "sky", "depthNonFinite", "depthMin", "depthMax", "normalZero", "normalAxis",
            "agreeSamples", "agree", "disagree", "colorNonFinite", "lumaMax", "colorNegative",
            "motionNonZero", "motionMax", "motionNonFinite", "exposure", "ev100", "distMin", "distMax",
            "edges", "reserved21", "reserved22", "reserved23",
        };
        public static int ProbeIndex(string name) => System.Array.IndexOf(ProbeStats, name);

        // T0-B marker: centred cyan square with a magenta right-triangle indicator in its
        // (+x, +y) clip-space corner. Sizes are in target pixels and are recomputed from
        // the actual camera target, so they hold at any resolution, not only 3840x2160.
        public const int MarkerSizePx = 192;
        public const int MarkerIndicatorLegPx = 64;
        public const double MarkerWindowSeconds = 2.5;
        public const float MarkerClipZ = 0.5f;
        public static readonly float[] MarkerColor = { 0f, 1f, 1f, 1f };
        public static readonly float[] MarkerIndicatorColor = { 1f, 0f, 1f, 1f };

        // (xMin, yMin, xMax, yMax) in NDC for a centred MarkerSizePx square. NDC spans two
        // units across the target, so a half size of S/2 pixels is S/width.
        public static float[] MarkerRectNdc(int width, int height)
        {
            float hx = (float)MarkerSizePx / System.Math.Max(width, 1);
            float hy = (float)MarkerSizePx / System.Math.Max(height, 1);
            return new[] { -hx, -hy, hx, hy };
        }

        // Indicator legs (x, y) in NDC.
        public static float[] MarkerIndicatorNdc(int width, int height) => new[]
        {
            2f * MarkerIndicatorLegPx / System.Math.Max(width, 1),
            2f * MarkerIndicatorLegPx / System.Math.Max(height, 1),
        };

        // CPU mirror of PhxMarkerVertexNdc in PhoenixCommon.hlsl: per vertex (x, y, isIndicator).
        private static readonly int[] MarkerIndex = { 0, 1, 2, 0, 2, 3, 0, 3, 4, 3, 2, 5 };
        public static float[][] MarkerVerticesNdc(float[] rect, float[] leg)
        {
            var corner = new[]
            {
                new[] { rect[0], rect[1] }, new[] { rect[2], rect[1] }, new[] { rect[2], rect[3] - leg[1] },
                new[] { rect[2] - leg[0], rect[3] }, new[] { rect[0], rect[3] }, new[] { rect[2], rect[3] },
            };
            var v = new float[12][];
            for (int i = 0; i < 12; i++)
                v[i] = new[] { corner[MarkerIndex[i]][0], corner[MarkerIndex[i]][1], i >= 9 ? 1f : 0f };
            return v;
        }

        // Capability kernels and their declared thread-group sizes.
        public static readonly string[] CapabilityKernels =
        {
            "PhxFillArray", "PhxFill3D", "PhxStatsArray", "PhxStatsDepthArray", "PhxChecksum3D", "PhxChecksumArray",
            "PhxBufferProbe",
            "PhxGiClear", "PhxGiPalette", "PhxGiDirect", "PhxGiGather", "PhxGiTrace", "PhxGiCompare",
            "PhxGiAlbedoProbe", "PhxGiSmooth",
        };
        public static readonly int[][] KernelThreadGroups =
        {
            new[] { 8, 8, 1 }, new[] { 4, 4, 4 }, new[] { 8, 8, 1 }, new[] { 8, 8, 1 }, new[] { 4, 4, 4 }, new[] { 8, 8, 1 },
            new[] { 8, 8, 1 },
            new[] { 4, 4, 4 }, new[] { 64, 1, 1 }, new[] { 4, 4, 4 }, new[] { 4, 4, 4 }, new[] { 8, 8, 1 }, new[] { 8, 8, 1 },
            new[] { 8, 8, 1 }, new[] { 4, 4, 4 },
        };
        public static int Kernel(string name) => System.Array.IndexOf(CapabilityKernels, name);

        // ---- 0.3.7 world-space light transport (PhoenixGI.hlsl header has the full model) ----------
        // World-anchored voxel window built from the game's own block data (Segment.maCubes): N^3 cells
        // of one block (1 m), origin snapped to segments (16 cells). Face caches are stored toroidally
        // (storage index = (window cell + wrap) mod N), so a window move keeps every cell that stays.
        // One RGB9E5 word per (air cell, direction) for direct and for indirect irradiance; direct from
        // the game's Light components with voxel shadow rays, indirect gathered from the faces the
        // hemisphere rays hit; receiver albedo from the per-block-type terrain atlas palette.
        public const int GiVolumeSize = 128;          // cells per axis (128 m)
        public const int GiSegment = 16;              // window origin snap = one game segment
        public const int GiTraceDivisor = 2;          // half-resolution trace (0.3.9; = GiResolutionCode[GiResolutionHalf])
        // 0.3.10 GI resolution (trace + sun trace extent relative to the camera). The divisor travels to the
        // kernels and the composite as one exact ratio code num | den << 16 (PhoenixCommon.hlsl PhxGiRatio):
        // trace texel q represents camera pixel floor(q x num / den). Code 2 is the 0.3.9 half resolution.
        public const int GiResolutionHalf = 0, GiResolutionThreeQuarter = 1, GiResolutionFull = 2;
        public static readonly int[] GiResolutionPercent = { 50, 75, 100 };
        public static readonly int[] GiResolutionCode = { 2, 4 | (3 << 16), 1 | (1 << 16) };
        public static int GiRatioNum(int code) => System.Math.Max(code & 0xFFFF, 1);
        public static int GiRatioDen(int code) => System.Math.Max(code >> 16, 1);
        public static int GiResolutionMode(int percent) => System.Array.IndexOf(GiResolutionPercent, percent);
        // 0.3.10 gather ray levels (GI Quality). 8 stays the default until live measurements justify more.
        public static readonly int[] GiRayLevels = { 8, 12, 24, 48, 64, 128 };
        public const int GiRaysDefault = 8, GiMaxRays = 128;      // PhoenixGI.hlsl PHX_GI_MAX_RAYS
        // Nearest supported level for a stored value (0.3.9 configurations also allowed 4).
        public static int GiRayLevel(int rays)
        {
            int best = 0;
            for (int i = 1; i < GiRayLevels.Length; i++)
                if (System.Math.Abs(GiRayLevels[i] - rays) < System.Math.Abs(GiRayLevels[best] - rays)) best = i;
            return best;
        }
        public const int GiPaletteFaces = 3;          // top, side, bottom
        public const int GiMaxCubeTypes = 65536;      // ushort cube type
        public const int GiFaceDirections = 6;        // +x, -x, +y, -y, +z, -z
        public const int GiMaxLights = 64, GiLightStride = 4; // float4 per light in _PhxGiLights (0.3.9: 64 = the game's Default PointLightPool budget, was 32)
        // 0.3.8 storage scale: face caches (RGB9E5, max 65408) and the trace (FP16, max 65504) hold
        // irradiance x GiStoreScale. The native sun can reach Lerp(32000, 128000) x IntensityScalar 1000
        // x lightDimmer 0.01 = 1.28e6 lux (SunControl, decompiled); unscaled that saturates both formats.
        // Range with the scale: 8.37e6 lux; smallest step 7.6e-6 lux.
        public const float GiStoreScale = 1f / 128f;
        // 0.3.8 sky factor of a sun ray that leaves the window, the game's own depth rule
        // (SurvivalAtmospherics.UpdateDepth with DepthAt(y) = y - GiWorldYOffset - 16):
        //   factor = clamp((y - GiWorldYOffset - 32) / UndergroundTransitionRange + 2, 0, 1)
        // evaluated at the world height where the ray leaves the window instead of the player's height.
        public const long GiWorldYOffset = 4611686017890516992L;
        public static float GiSkyFactor(long worldY, float transitionRange)
        {
            float v = (worldY - GiWorldYOffset - 32) / System.Math.Max(transitionRange, 1e-3f) + 2f;
            return v < 0f ? 0f : v > 1f ? 1f : v;
        }
        public const float GiGatherTau = 0.12f;       // s, time constant of the indirect accumulation
        public const float GiMaxTraceCells = 32f;     // gather ray length
        // Metres from the camera. The camera is at most 80 cells from the window's minimum corner, so at
        // least 48 cells remain on every side; the fade ends 4 cells inside that.
        public const float GiFadeStart = 32f, GiFadeEnd = 44f;
        public const float GiIntensity = 1f;          // physically based: L = albedo * cosine-weighted radiance (default)
        public const double GiTypesRefreshSeconds = 0.08;
        public const int GiSegmentsPerFrame = 64;     // CPU block copy budget per Update
        public const string GiProfilerSample = "PhoenixUltraGI.GI";
        // GPU stage counters (_PhxGiStats, 18 uint, PhoenixGI.hlsl), zeroed every GI frame and read back
        // asynchronously every GiStatsEveryFrames GI frames. Words 4 and 5 are unused.
        public const int GiStatCount = 18;
        public const int GiStatSaturated = 4, GiStatSunFaces = 5;              // 0.3.8 direct: faces near the storage limit, sun-lit faces
        public const int GiStatStamp = 0;                                     // trace: frame index + 1
        public const int GiStatFaces = 1, GiStatLightPairs = 2, GiStatShadowed = 3; // direct, per receiving face
        public const int GiStatLit = 9, GiStatEdMax = 10;                     // direct: lit faces, max luma x GiStatEnergyScale
        public const int GiStatEiMax = 6, GiStatOccluders = 7, GiStatGathered = 8; // gather
        public const int GiStatRayHits = 15, GiStatAnyLit = 16, GiStatNewLit = 17;  // gather: ray hits, lit faces, indirect only
        public const int GiStatReceivers = 11, GiStatNonZero = 12, GiStatLumaSum = 13, GiStatTraceMax = 14; // trace, per pixel
        // 0.3.8: max lanes of E_d / E_i store min(luma, GiStatEnergyCap) x GiStatEnergyScale (lux).
        public const float GiStatLumaSumScale = 65536f, GiStatMaxScale = 1048576f, GiStatEnergyScale = 1024f, GiStatEnergyCap = 4.0e6f;
        public const int GiStatsEveryFrames = 15;
        public const double GiConfirmSeconds = 1.0; // ACTIVE needs a GPU-confirmed frame this recent
        public static uint GiStatStampOf(int frameIndex) => (uint)(frameIndex & 0xFFFF) + 1u;
        // ---- 0.6.5 validated development settings (backend ranges; the panel only requests values) ----
        // Intensity 1.0 is the physically based composite. Values above 1.0 are a DIAGNOSTIC gain for
        // locating the contribution on screen, never a quality setting.
        public const float GiIntensityMin = 0f, GiIntensityMax = 8f, GiIntensityStep = 0.1f;
        // Trace distance (gather ray length in cells). The window keeps at least 48 cells around the camera.
        public const float GiTraceCellsMin = 4f, GiTraceCellsMax = 32f, GiTraceCellsStep = 2f;
        // View modes (_PhxGiView.w): 0 normal additive composite (pass 4), 1 incident indirect irradiance / pi,
        // 2 everything GI adds (identical to the Normal additive term), 3 incident direct irradiance / pi of
        // the GI light model (all lights, room-independent sun), 4 receiver albedo (HDRP GBuffer0 or palette).
        // 1..5 use pass 5, replacing the colour. 0.3.12: 5 surface smoothness (1 - HDRP perceptual roughness of the
        // normal buffer, every non-sky pixel): locates the native specular highlights; GI plays no part in it.
        // Views 1..5 are diagnostics only: never persisted, offered in the Diagnostics category.
        public const int GiViewNormal = 0, GiViewIndirect = 1, GiViewContribution = 2, GiViewDirect = 3, GiViewAlbedo = 4, GiViewSmoothness = 5;
        public const int GiViewLast = GiViewSmoothness;
        public static readonly string[] GiViewNames = { "Normal rendering", "Indirect lighting only", "Final GI contribution", "Direct lighting (GI light model)", "Receiver albedo", "Surface smoothness" };
        public static readonly string[] GiViewShort = { "Normal", "Indirect", "Delta", "Direct", "Albedo", "Smooth" };
        // ---- 0.3.12 GI Softness and GI Stability (percent 0..100, persisted; 0 = the 0.3.11 result) ----
        // Softness: sigma of the coplanar face-space Gaussian of PhxGiSmooth (5 x 5 patch, connectivity-cut), in
        // cells: GiSoftSigmaMax x percent / 100. Below GiSoftSigmaMin the filter is skipped (the trace reads E_i).
        // It filters only the irradiance the trace interpolates; albedo multiplies afterwards per pixel.
        public const int GiSoftnessDefault = 50, GiStabilityDefault = 50;
        public const float GiSoftSigmaMax = 1.25f, GiSoftSigmaMin = 0.2f;
        public static float GiSoftSigma(int percent)
        {
            float s = GiSoftSigmaMax * System.Math.Max(0, System.Math.Min(100, percent)) / 100f;
            return s < GiSoftSigmaMin ? 0f : s;
        }
        // Stability (0.3.13): the display alpha of PhxGiSmooth's temporal mean of the displayed field, time
        // constant GiGatherTau x GiStableTauScale x percent / 100 on top of the unchanged 0.3.11 gather (so the
        // total lag, GiGatherTau x (1 + GiStableTauScale x percent / 100), is the 0.3.12 one), dithered RGB9E5,
        // for every face outside the change spheres (_PhxGiChange, GiChangeTracker); inside them the display
        // follows E_i at once for GiStableBoostSeconds after a light appeared, disappeared, moved, dimmed or was
        // recoloured, the sun changed or blocks were edited. Light transport never sees it (0.3.12 slowed every
        // bounce stage). Returns 0 (off) for 0 % or when the alpha would be 1 (no averaging).
        public const float GiStableTauScale = 7f, GiStableAlphaFloor = 0.01f;
        public const int GiChangeSpheres = 8;                 // PHX_GI_CHANGE_SPHERES, _PhxGiChange[8]
        public const float GiStableBoostSeconds = 0.6f;       // 5 x GiGatherTau: a change settles at the 0.3.11 rate
        public const float GiChangeMove = 0.1f;               // m a light must move to count as changed
        public const float GiChangeColour = 0.02f;            // relative colour / intensity / range change
        public const float GiChangeAngleCos = 0.99985f;       // cos 1 degree: spot direction change
        // Directional lights (the sun): its slow day-cycle drift (about 0.24 degree / s and 2 % / 10 s in the
        // 0.3.11 owner log) is followed by the stable rate itself (lag ~0.5 s); only a jump re-opens the window.
        public const float GiChangeSunAngleCos = 0.99619f;    // cos 5 degrees
        public const float GiChangeSunColour = 0.10f;
        public const float GiChangeGlobal = 1.0e6f;           // sphere radius that covers the whole window
        public static float GiBaseAlpha(double gapSeconds)
        {
            double g = System.Math.Max(0.002, System.Math.Min(0.25, gapSeconds));
            return (float)System.Math.Max(0.02, System.Math.Min(1.0, 1.0 - System.Math.Exp(-g / GiGatherTau)));
        }
        public static float GiStableAlpha(double gapSeconds, int percent)
        {
            if (percent <= 0) return 0f;
            double g = System.Math.Max(0.002, System.Math.Min(0.25, gapSeconds));
            double tau = GiGatherTau * GiStableTauScale * System.Math.Min(100, percent) / 100.0;
            float a = (float)System.Math.Max(GiStableAlphaFloor, System.Math.Min(1.0, 1.0 - System.Math.Exp(-g / tau)));
            return a < 1f ? a : 0f;
        }
        // _PhxGiAlbedoMode.x: 0 palette receiver albedo, 1 HDRP GBuffer0 diffuse colour (deferred only).
        public const int GiAlbedoPalette = 0, GiAlbedoGBuffer = 1;

        // ---- 0.6.5 composite measurement (PhxGiCompare, _PhxGiCompare raw buffer of GiCmpCount uint) ----
        // Region of interest: the centred 1/8 x 1/8 of the camera (480 x 270 at 4K). Its colour is copied
        // immediately before and immediately after the composite draw (ROI array slices 0 and 1) in the
        // same frame. A second dispatch classifies the whole frame on a stride-8 grid (no colour delta).
        public const int GiRoiDivisor = 8, GiCmpFullStride = 8;
        public static int GiRoiExtent(int cameraExtent) => System.Math.Max(1, cameraExtent / GiRoiDivisor);
        public const int GiCmpCount = 64;
        public const int GiCmpStamp = 0, GiCmpExposure = 1, GiCmpMode = 2, GiCmpIntensity = 3;
        public const int GiCmpRoi = 4, GiCmpFull = 20, GiCmpLanes = 16;
        // Lanes per region (offset GiCmpRoi or GiCmpFull):
        public const int GiCmpPixels = 0, GiCmpSky = 1, GiCmpNoFace = 2, GiCmpOutside = 3, GiCmpNotReceiver = 4,
            GiCmpNoTrace = 5, GiCmpZero = 6, GiCmpLit = 7, GiCmpBeforeLuma = 8, GiCmpPredicted = 9, GiCmpMeasured = 10,
            GiCmpMismatch = 11, GiCmpAlbedo = 12, GiCmpIrradiance = 13, GiCmpFade = 14, GiCmpDarkened = 15;
        public const int GiCmpMaxDelta = 36, GiCmpMaxPredicted = 37;
        // ROI words, all x GiCmpScale over accepted pixels: 38-40 before rgb, 41-43 after rgb, 44-46 albedo
        // used, 47-49 irradiance (x 1048576); 0.3.8: 50-52 HDRP GBuffer0 rgb, 53-55 palette rgb, 56 GBuffer
        // pixels (count), 57 sun term luma, 58 sun-lit pixels (count), 59 sum of the sun factor.
        public const int GiCmpBaseRgb = 50, GiCmpPaletteRgb = 53, GiCmpBasePixels = 56, GiCmpSunLuma = 57, GiCmpSunPixels = 58, GiCmpSunFactor = 59;
        // 0.3.10 light-model consistency (ROI, accepted pixels where the GI light model has direct light):
        // 60 native pixel luma before the composite (x GiCmpLumaScale), 61 model direct luma albedo x E_d / pi x
        // exposure without the natively suppressed sun share (x GiCmpLumaScale), 62 pixels whose model direct
        // term exceeds the whole native pixel by more than 5 %, 63 pixels counted. Compare binds the direct
        // cache as _PhxGiFaceEi for this.
        public const int GiCmpNativeLuma = 60, GiCmpModelDirect = 61, GiCmpModelOver = 62, GiCmpModelPixels = 63;
        // ---- 0.3.8 HDRP albedo probe (PhxGiAlbedoProbe, structured uint buffer) ------------------------
        // Every GiProbeStride-th camera pixel classified as a receiving block face adds its GBuffer0 rgb
        // (HDRP diffuse colour: baseColor x (1 - metallic), Lit.hlsl EncodeIntoGBuffer, standard feature)
        // to its palette entry: word GiProbeHeader + entry x 4 + {0 count, 1 r, 2 g, 3 b}, rgb x GiProbeScale.
        // Header: 0 stamp, 1 samples, 2 accepted, 3 out of range (> 1 or not finite).
        public const int GiProbeStride = 8, GiProbeHeader = 4, GiProbeEvery = 120;
        public const float GiProbeScale = 1024f;
        public static int GiProbeWords(int cubeTypes) => GiProbeHeader + cubeTypes * GiPaletteFaces * 4;
        public const float GiCmpScale = 4096f, GiCmpLumaScale = 256f; // fixed point of the sums (per-pixel caps 4.0 and 64.0)
        public static readonly string[] GiCmpReasons = { "sky", "not a block face", "outside window", "not a receiver", "no trace sample", "accepted zero", "accepted lit" };
        // Palette flags (alpha of each palette entry).
        public const int GiFlagOccluder = 1, GiFlagReceiver = 2;

        // Window origin (world cube coordinates) for a camera cube coordinate: segment aligned, camera
        // between 64 and 80 cells from the minimum corner on every axis.
        public static long GiWindowOrigin(long cameraCube) => ((cameraCube - GiVolumeSize / 2) >> 4) << 4;
        // Toroidal storage offset of a window origin (non-negative modulo).
        public static int GiWrap(long origin) => (int)(((origin % GiVolumeSize) + GiVolumeSize) % GiVolumeSize);
        public static int GiStorageIndex(int windowCell, int wrap) => (windowCell + wrap) % GiVolumeSize;
        // Window-linear index used by the block-type buffer (x fastest).
        public static int GiLinear(int x, int y, int z) => x + GiVolumeSize * (y + GiVolumeSize * z);
        // Trace target extent for a camera extent (ceil division: texel q represents pixel q * divisor).
        public static int GiTraceExtent(int cameraExtent) => GiTraceExtent(cameraExtent, GiResolutionHalf);
        // 0.3.10: ceil(extent x den / num), so every camera pixel has a texel at or before it.
        public static int GiTraceExtent(int cameraExtent, int mode)
        {
            int code = GiResolutionCode[mode < 0 || mode >= GiResolutionCode.Length ? GiResolutionHalf : mode];
            long num = GiRatioNum(code), den = GiRatioDen(code);
            return (int)(((long)cameraExtent * den + num - 1) / num);
        }
        // Bytes of every GPU resource the prototype owns (allocation is refused above the budget).
        // 0.3.10: 256 MiB (was 192) so the full-resolution trace fits at 4K (190.3 MiB with 65535 types).
        // 0.3.12: + 48 MiB softened face cache (238.3 MiB at 4K 100 %).
        public const long GiMemoryBudgetBytes = 256L << 20;
        public static long GiOwnedBytes(int width, int height, int cubeTypes) => GiOwnedBytes(width, height, cubeTypes, GiResolutionHalf);
        public static long GiOwnedBytes(int width, int height, int cubeTypes, int mode)
        {
            long n3 = (long)GiVolumeSize * GiVolumeSize * GiVolumeSize;
            long faces = 3 * n3 * GiFaceDirections * 4;                       // E_d, E_i and 0.3.12 softened E_i, RGB9E5
            long lights = (long)GiMaxLights * GiLightStride * 16;
            long trace = (long)GiTraceExtent(width, mode) * GiTraceExtent(height, mode) * 8;
            long types = n3 / 2 * 4;                                          // two ushort per uint
            long palette = (long)cubeTypes * GiPaletteFaces * 16 * 2 + (long)cubeTypes * 4; // palette + rects, flags
            long stats = GiStatCount * 4;                                     // GPU stage counters (0.6.4)
            long compare = (long)GiRoiExtent(width) * GiRoiExtent(height) * 2 * 8 + GiCmpCount * 4; // 0.6.5 ROI before/after + counters
            long sun = (long)GiTraceExtent(width, mode) * GiTraceExtent(height, mode) * 2;  // 0.3.8 sun factor trace, R16F
            long probe = (long)GiProbeWords(cubeTypes) * 4;                     // 0.3.8 albedo probe
            return faces + lights + trace + types + palette + stats + compare + sun + probe;
        }
        // Terrain atlas tile rect in pixels, mirroring the game's TerrainUVCoord(W, H, 128, 128, 9).
        public const int GiAtlasTile = 128, GiAtlasBleed = 9;
        public static int[] GiAtlasSprite(int atlasWidth, int atlasHeight, int index)
        {
            int pitch = GiAtlasTile + 2 * GiAtlasBleed;
            int across = atlasWidth / pitch, down = atlasHeight / pitch, max = across * down;
            if (index > max) index = max - 1;
            if (index < 0 || across <= 0) return null;
            return new[] { (index % across) * pitch + GiAtlasBleed, (index / across) * pitch + GiAtlasBleed, GiAtlasTile, GiAtlasTile };
        }
        // Texture uv rect (x, y, w, h) of a tile. TerrainUVCoord counts rows from the TOP of the atlas
        // image, Unity uv from the bottom: tile row r occupies v in [(H - y - 128) / H, (H - y) / H].
        // 0.3.4-0.3.6 used y / H directly and averaged the mirrored row (row 0 = an unused blue strip;
        // measured from the game's own TB_diffuse: snow (0.00, 0.11, 1.00) instead of (0.78, 0.87, 0.92)).
        public static float[] GiAtlasUv(int atlasWidth, int atlasHeight, int index)
        {
            var r = GiAtlasSprite(atlasWidth, atlasHeight, index);
            if (r == null) return null;
            return new[] { r[0] / (float)atlasWidth, (atlasHeight - r[1] - r[3]) / (float)atlasHeight, r[2] / (float)atlasWidth, r[3] / (float)atlasHeight };
        }

        public const int StatsEntries = 16;

        // Fill pattern used by PhxFill3D / PhxFillArray: channel = (coord & 15) / 16, alpha = 1.
        // Returns the expected PhxChecksum3D sums (R, G, B, A) for a w*h*d volume.
        public static ulong[] Expected3DChecksum(int w, int h, int d)
        {
            ulong r = 0, g = 0, b = 0;
            for (int z = 0; z < d; z++)
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        r += (ulong)(x & 15);
                        g += (ulong)(y & 15);
                        b += (ulong)(z & 15);
                    }
            ulong a = (ulong)w * (ulong)h * (ulong)d * 16UL;
            return new[] { r, g, b, a };
        }

        // Expected PhxChecksumArray sum for one w*h slice filled by PhxFillArray at slice s.
        public static ulong ExpectedArrayChecksum(int w, int h, int slice)
        {
            ulong sum = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    sum += (ulong)(x & 15) + (ulong)(y & 15) + (ulong)(slice & 15) + 16UL;
            return sum;
        }
    }
}
