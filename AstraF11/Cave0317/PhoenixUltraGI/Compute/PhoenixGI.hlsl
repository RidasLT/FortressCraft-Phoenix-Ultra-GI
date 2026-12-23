// Phoenix Ultra GI kernels, 0.3.8 world-space light transport. Contract 0.3.13-gi.
// 0.3.13: light transport (PhxGiGather) is the 0.3.11 arithmetic again for every setting. GI Stability moved
//   to the display pass: PhxGiSmooth keeps a temporal mean of the displayed field (_PhxGiFaceOut) with the
//   display alpha _PhxGiTune.y, so it smooths flicker without slowing any bounce or changing the steady
//   state (0.3.12 slowed every bounce stage and its dithered pack flushed faint values to 0). GI Softness
//   is a weighted local linear fit instead of the Gaussian mean (keeps gradients at edges and corners).
// 0.3.12: GI Stability (_PhxGiTune.y, change-aware accumulation of E_i with dithered RGB9E5 history) and
//   GI Softness (_PhxGiTune.z, PhxGiSmooth: coplanar face-space filter of the displayed E_i only). Both
//   parameters 0 = the 0.3.10 / 0.3.11 arithmetic exactly.
// 0.3.10: gather up to 128 rays (PHX_GI_MAX_RAYS); trace at 50 / 75 / 100 % of the camera through an exact
//   divisor code (PhxGiRatio, PhoenixCommon.hlsl); compare words 60-63 measure the GI light model's direct
//   term against the native pixel (light-model consistency, ROI only).
// 0.3.8 changes (diagnostic build after the 0.3.7 live test, docs/GI_0_3_8_ALBEDO_LIGHTING.md):
//   - storage scale: face caches and the trace hold irradiance x 1/128 (native sun up to ~1.28e6 lux);
//   - the sun of the transport is the game's own sun at its unsuppressed intensity (C#); a sun ray that
//     leaves the window counts with the game's depth rule evaluated at the exit height (_PhxGiSky), so
//     the player's room or depth no longer switches the transport sun off, and terrain, walls, doorways
//     and cave entrances decide visibility per face;
//   - per receiver texel the sun factor (cos x sky visibility) for the composite's replacement of the
//     natively suppressed sun share (_PhxGiSunOut);
//   - rectangle area lights (type 3) as a one-sided Lambert emitter at the centre;
//   - PhxGiAlbedoProbe: HDRP GBuffer0 diffuse colour per palette entry (deferred only).
// Included by PhoenixCapability.compute, which declares the kernels. Self-contained like the rest
// of the bundle: no Unity, HDRP or Core includes, every input explicit.
//
// Why this replaces the 0.3.4-0.3.6 transport (owner live test 2026-12-23, see STATUS.md):
//   - 0.3.6 seeded light only from the camera colour of the block faces on screen. The field held
//     19..191 lit cells; anything off screen or never seen carried no light, and no light source was
//     ever injected. The camera-observed path is removed.
//   - The palette sampled the terrain atlas with mirrored rows (tile 0 read the unused blue strip at
//     the bottom of TB_diffuse). Fixed in C# (Palette.Rect); the GPU palette kernel is unchanged.
//
// Data model (PhoenixShaderContract.Gi*):
//   window   N^3 cells of one block (1 m), origin snapped to game segments; C# uploads the block types
//            of the window (_PhxGiTypes, two ushort per uint, window-linear x fastest).
//   palette  3 float4 per cube type (top, side, bottom): rgb = mean linear albedo of the atlas tile,
//            a = flags (1 occluder, 2 receiver). Built once on the GPU from the game atlas.
//   faces    one entry per (air cell, direction k): the block face of the occluder at air + dir(k),
//            seen from that air cell. k: 0 +x, 1 -x, 2 +y, 3 -y, 4 +z, 5 -z; the face normal is
//            -dir(k). Storage is toroidal and world keyed: index = storage(air) * 6 + k, so a window
//            scroll keeps the history of every cell that stays inside.
//            _PhxGiFaceEd  direct irradiance E_d (lux, de-exposed, RGB9E5), rewritten every GI frame
//                          from the game's own lights with voxel shadow rays;
//            _PhxGiFaceEi  indirect irradiance E_i (RGB9E5), temporally accumulated gather.
//            Outgoing radiance of a face (Lambert, as HDRP): L = albedo / pi * (E_d + E_i).
//   lights   _PhxGiLights, 4 float4 per light, built by C# from the game's UnityEngine.Light
//            components with HDRP's own conventions (HDGpuLightsBuilder, Unity 6000.2.7f2 / HDRP 17.2):
//            [0] xyz position in window cells (directional: unit vector towards the light), w type
//                (0 point, 1 spot, 2 directional, 3 rectangle: I = L x width x height, one-sided)
//            [1] rgb = VisibleLight.finalColor x lightDimmer (x pi for lights without HD data), w range
//            [2] xyz spot forward, w angleScale
//            [3] x angleOffset, y rangeAttenuationScale, z rangeAttenuationBias
//
// Transport (all bounces converge over frames, no light invented):
//   PhxGiDirect  E_d of every receiving face: sum over lights of colour x cos x HDRP punctual
//                attenuation x a voxel shadow ray (DDA through the block data; occluders and missing
//                segments block; a sun ray must leave the window through air).
//   PhxGiGather  E_i of every receiving face: cosine-weighted hemisphere rays through the block data;
//                each ray returns the outgoing radiance L of the first face it hits (0 on a miss), so
//                E_i = pi * mean(L). Blended with the previous E_i (alpha from C#). Multiple bounces
//                arise because L includes the hit face's own E_i. Gather reads other faces' E_i while
//                it writes its own; each word is written whole, so a neighbour reads either value.
//   PhxGiTrace   per receiver texel (0.3.10: 50 / 75 / 100 % resolution), the receiving face's E_i / pi, bilinearly
//                interpolated over the coplanar neighbour faces (no rays: no per-pixel noise). The
//                composite (PhoenixMarker.hlsl, unchanged) adds albedo x E_i / pi x exposure x gain.
//   Nothing reads the camera colour, so on-screen and off-screen geometry are treated alike.

#ifndef PHOENIX_GI_INCLUDED
#define PHOENIX_GI_INCLUDED

#define PHX_GI_N 128u
#define PHX_GI_FLAG_OCCLUDER 1u
#define PHX_GI_FLAG_RECEIVER 2u
#define PHX_GI_MAX_LIGHTS 64u // PhoenixShaderContract.GiMaxLights (0.3.9)
#define PHX_GI_MAX_RAYS 128u  // PhoenixShaderContract.GiMaxRays (0.3.10, was 16)
#define PHX_GI_PI 3.14159265

cbuffer PhoenixGIParams
{
    float4x4 _PhxGiInvViewProj;  // HDCamera.mainViewConstants.invViewProjMatrix (camera-relative)
    float4 _PhxGiCamera;         // xyz camera world position, w = 1 if camera-relative rendering
    float4 _PhxGiOrigin;         // xyz Unity world position of window cell (0,0,0), w = cell size (m)
    int4   _PhxGiWrap;           // xyz toroidal storage offset of the window origin, w = N
    int4   _PhxGiShift;          // xyz current origin - previous origin (cells), w = previous valid
    float4 _PhxGiFrame;          // x ndcYSign, y reversed Z, z frame index, w atlas needs linearize
    uint4  _PhxGiExtent;         // xy full-res extent, zw trace extent
    float4 _PhxGiTune;           // x gather blend alpha, y 0.3.13 display (Stability) alpha (0 off), z softness sigma (cells, 0 off), w gather ray length (cells)
    uint4  _PhxGiCount;          // x palette entries (types * 3), y trace divisor code (0.3.10: PhxGiRatio), z rays, w lights
    uint4  _PhxGiCmpRect;        // compare: xy first sampled pixel, zw sample grid size
    uint4  _PhxGiCmpMode;        // x stride px, y region base (GiCmpRoi / GiCmpFull), z 1 = ROI colour delta, w view mode
    float4 _PhxGiCmpView;        // x fade start m, y fade end m, z intensity, w unused
    float4 _PhxGiSky;            // 0.3.8: sky factor = saturate((exitY + x) * y + z) if w > 0.5 (else 1)
    float4 _PhxGiSunDir;         // 0.3.8: xyz unit vector towards the sun, w > 0.5: per-texel sun factor wanted
    float4 _PhxGiSunMissing;     // 0.3.8: compare: rgb sun colour (lux) x suppressed fraction, w albedo mode
    float4 _PhxGiChange[8];      // 0.3.12: GI Stability change spheres, xyz window cell coordinates, w radius (cells, 0 unused)
};

Texture2DArray<float>      _PhxGiDepth;     // camera depth plane, slice 0
Texture2DArray<float4>     _PhxGiNormal;    // camera normal buffer, slice 0
// _ExposureTexture (HDRP global, x = multiplier) is declared by PhoenixCapability.compute.
StructuredBuffer<uint>     _PhxGiTypes;
StructuredBuffer<float4>   _PhxGiPaletteRO;
StructuredBuffer<float4>   _PhxGiRects;     // per palette entry: uv x, y, w, h (w <= 0: none)
StructuredBuffer<uint>     _PhxGiTypeFlags; // per cube type
RWStructuredBuffer<float4> _PhxGiPalette;
Texture2D<float4>          _PhxGiAtlas;
StructuredBuffer<float4>   _PhxGiLights;    // 4 float4 per light (see header)
RWStructuredBuffer<uint>   _PhxGiFaceEd;    // N^3 x 6 RGB9E5, storage order
RWStructuredBuffer<uint>   _PhxGiFaceEi;    // N^3 x 6 RGB9E5, storage order
RWStructuredBuffer<uint>   _PhxGiFaceOut;   // PhxGiSmooth output (0.3.13: softened and temporally averaged E_i, for the trace only), N^3 x 6 RGB9E5
RWTexture2D<float4>        _PhxGiTraceOut;
Texture2D<float4>          _PhxGiTraceIn;   // compare: the trace this frame's composite reads
Texture2DArray<float4>     _PhxGiRoi;       // compare: ROI colour, slice 0 before, slice 1 after the composite
RWByteAddressBuffer        _PhxGiCompare;   // compare counters (PhoenixShaderContract.GiCmp*)
// Stage counters (18 uint, zeroed by C# at the start of every GI frame, read back asynchronously).
RWByteAddressBuffer        _PhxGiStats;
RWTexture2D<float>         _PhxGiSunOut;    // 0.3.8: per trace texel sun factor
Texture2D<float>           _PhxGiSunIn;     // 0.3.8: compare: the sun factor this frame's composite reads
Texture2DArray<float4>     _PhxGiBase;      // 0.3.8: HDRP GBuffer0 (sssBuffer), slice 0, sRGB decoded on load
// 0.3.8: albedo probe (PhoenixShaderContract.GiProbe*). Structured, not raw: Unity's Vulkan translation
// (HLSLcc) rejected this kernel's raw-buffer atomics (glslang "'value' : unknown swizzle selection").
RWStructuredBuffer<uint>   _PhxGiProbe;
SamplerState phx_linear_clamp_sampler;

uint PhxGiStorageLinear(uint3 s) { return s.x + PHX_GI_N * (s.y + PHX_GI_N * s.z); }
// Window cells and wrap are both in [0, N) and N is a power of two, so masking is exact.
uint3 PhxGiStorage(int3 window) { return (uint3(window) + uint3(_PhxGiWrap.xyz)) & (PHX_GI_N - 1u); }
bool PhxGiInWindow(int3 c) { return all(c >= 0) && all(c < int(PHX_GI_N)); }

uint PhxGiType(int3 window)
{
    uint i = uint(window.x) + PHX_GI_N * (uint(window.y) + PHX_GI_N * uint(window.z));
    uint pair = _PhxGiTypes[i >> 1];
    return (i & 1u) != 0u ? (pair >> 16) : (pair & 0xFFFFu);
}

uint PhxGiFlags(uint type, uint paletteEntries)
{
    uint e = type * 3u;
    return e + 2u < paletteEntries ? uint(_PhxGiPaletteRO[e].a + 0.5) : 0u;
}

bool PhxGiOccluder(int3 w) { return (PhxGiFlags(PhxGiType(w), _PhxGiCount.x) & PHX_GI_FLAG_OCCLUDER) != 0u; }
// Air for transport: block data present (type 0 = unknown segment) and not an occluder.
bool PhxGiAir(int3 w) { uint t = PhxGiType(w); return t != 0u && (PhxGiFlags(t, _PhxGiCount.x) & PHX_GI_FLAG_OCCLUDER) == 0u; }

// Camera-relative position of a full-res pixel, then Unity world and window cell coordinates.
float3 PhxGiWorld(uint2 p, float d)
{
    float3 rel = PhxPositionFromPixel(float2(p) + 0.5, float2(_PhxGiExtent.xy), d, _PhxGiInvViewProj, _PhxGiFrame.x);
    return _PhxGiCamera.w > 0.5 ? rel + _PhxGiCamera.xyz : rel;
}
float3 PhxGiCell(float3 world) { return (world - _PhxGiOrigin.xyz) / _PhxGiOrigin.w; }

float PhxGiHash(uint3 q, uint salt)
{
    uint h = q.x * 73856093u ^ q.y * 19349663u ^ q.z * 83492791u ^ salt * 2654435761u;
    h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
    return float(h & 0xFFFFu) / 65536.0;
}

// ---- Shared exponent RGB9E5 (D3D10 rules), non-negative, max 65408 ------------------------------
uint PhxPackRGB9E5(float3 rgb)
{
    rgb = PhxFinite3(rgb) ? clamp(rgb, 0.0, 65408.0) : float3(0.0, 0.0, 0.0);
    float m = max(rgb.r, max(rgb.g, rgb.b));
    if (m < 5.9604645e-8) return 0u;                       // 2^-24: below the smallest step
    int e = max(-16, int(floor(log2(m)))) + 16;             // biased shared exponent, 15 + 1
    float scale = exp2(float(e - 24));                      // 2^(e - 15 - 9)
    if (uint(floor(m / scale + 0.5)) == 512u) { e += 1; scale *= 2.0; }
    uint3 q = min(uint3(floor(rgb / scale + 0.5)), uint3(511u, 511u, 511u));
    return q.r | (q.g << 9) | (q.b << 18) | (uint(e) << 27);
}
float3 PhxUnpackRGB9E5(uint v)
{
    float scale = exp2(float(int(v >> 27) - 24));
    return float3(float(v & 511u), float((v >> 9) & 511u), float((v >> 18) & 511u)) * scale;
}

// Face cache values in lux; storage x PHX_GI_STORE_SCALE (PhoenixCommon.hlsl).
uint PhxGiPackE(float3 e) { return PhxPackRGB9E5(e * PHX_GI_STORE_SCALE); }
// 0.3.12: the same encoding with stochastic rounding (u in [0, 1) per channel): the expected stored value
// equals the input, so a slow accumulation (alpha < 0.05) no longer stalls a faint channel on the shared
// exponent's quantum (0.3.10 report: +15 % drift at alpha 0.02). Used only by the GI Stability path.
uint PhxPackRGB9E5Dither(float3 rgb, float3 u)
{
    rgb = PhxFinite3(rgb) ? clamp(rgb, 0.0, 65408.0) : float3(0.0, 0.0, 0.0);
    float m = max(rgb.r, max(rgb.g, rgb.b));
    // 0.3.13: only exact 0 returns 0. 0.3.12 flushed m < 2^-24 (the smallest quantum) to 0 before the
    // dither, so a slow mean starting from 0 never left 0 in faint far tails (tunnel and shaft ends).
    if (m <= 0.0) return 0u;
    int e = max(-16, int(floor(log2(m)))) + 16;
    float scale = exp2(float(e - 24));
    if (uint(floor(m / scale + 0.5)) == 512u) { e += 1; scale *= 2.0; }
    uint3 q = min(uint3(floor(rgb / scale + saturate(u))), uint3(511u, 511u, 511u));
    return q.r | (q.g << 9) | (q.b << 18) | (uint(e) << 27);
}
uint PhxGiPackEDither(float3 e, float3 u) { return PhxPackRGB9E5Dither(e * PHX_GI_STORE_SCALE, u); }
float3 PhxGiUnpackE(uint v) { return PhxUnpackRGB9E5(v) * PHX_GI_LOAD_SCALE; }

// ---- Face helpers ------------------------------------------------------------------------------
int3 PhxGiDir(uint k) { int s = (k & 1u) != 0u ? -1 : 1; return int3(k < 2u ? s : 0, (k >> 1) == 1u ? s : 0, k >= 4u ? s : 0); }
// Palette face of the occluder at air + dir(k): its face normal is -dir(k).
uint PhxGiPaletteFaceK(uint k) { return k == 3u ? 0u : (k == 2u ? 2u : 1u); }
uint PhxGiFaceIndex(int3 air, uint k) { return PhxGiStorageLinear(PhxGiStorage(air)) * 6u + k; }

// Albedo of a receiving face (alpha = 1), or alpha 0 when the face does not exist or does not receive.
float4 PhxGiFaceAlbedo(int3 air, uint k)
{
    int3 solid = air + PhxGiDir(k);
    if (!PhxGiInWindow(solid)) return float4(0.0, 0.0, 0.0, 0.0);
    uint e = PhxGiType(solid) * 3u + PhxGiPaletteFaceK(k);
    if (e >= _PhxGiCount.x) return float4(0.0, 0.0, 0.0, 0.0);
    float4 m = _PhxGiPaletteRO[e];
    uint f = uint(m.a + 0.5);
    bool ok = (f & PHX_GI_FLAG_OCCLUDER) != 0u && (f & PHX_GI_FLAG_RECEIVER) != 0u;
    return ok ? float4(saturate(m.rgb), 1.0) : float4(0.0, 0.0, 0.0, 0.0);
}

// Outgoing radiance of an existing face (Lambert): albedo / pi * (E_d + E_i). E_d is always this
// frame's (PhxGiDirect runs first). E_i counts only if the cell was inside the previous window:
// after a window shift the storage of newly entered cells still holds another world cell's E_i.
float3 PhxGiFaceRadiance(int3 air, uint k)
{
    float4 a = PhxGiFaceAlbedo(air, k);
    if (a.a < 0.5) return float3(0.0, 0.0, 0.0);
    uint i = PhxGiFaceIndex(air, k);
    bool known = _PhxGiShift.w > 0 && PhxGiInWindow(air + _PhxGiShift.xyz);
    float3 ei = known ? PhxGiUnpackE(_PhxGiFaceEi[i]) : float3(0.0, 0.0, 0.0);
    return a.rgb * (1.0 / PHX_GI_PI) * (PhxGiUnpackE(_PhxGiFaceEd[i]) + ei);
}

// ---- Voxel DDA (Amanatides-Woo over the window cells) -------------------------------------------
// From point o inside cell 'cell' along unit dir. kind: 0 reached maxT or the target cell (free),
// 1 hit an occluder (prev = last air cell, k = direction of the step into the occluder),
// 2 left the window through air (0.3.8: prev = the first cell outside the window), 3 entered missing block
// data (type 0), 4 step budget exhausted.
struct PhxGiWalk { uint kind; int3 prev; uint k; };

PhxGiWalk PhxGiMarch(float3 o, float3 dir, int3 cell, float maxT, int3 target, uint maxSteps)
{
    PhxGiWalk r;
    r.kind = 0u; r.prev = cell; r.k = 0u;
    int3 st = int3(dir.x > 0.0 ? 1 : (dir.x < 0.0 ? -1 : 0), dir.y > 0.0 ? 1 : (dir.y < 0.0 ? -1 : 0), dir.z > 0.0 ? 1 : (dir.z < 0.0 ? -1 : 0));
    float3 ad = abs(dir);
    float3 delta = float3(ad.x > 1e-7 ? 1.0 / ad.x : 1e30, ad.y > 1e-7 ? 1.0 / ad.y : 1e30, ad.z > 1e-7 ? 1.0 / ad.z : 1e30);
    float3 cf = float3(cell);
    float3 next = float3(
        st.x > 0 ? (cf.x + 1.0 - o.x) * delta.x : (st.x < 0 ? (o.x - cf.x) * delta.x : 1e30),
        st.y > 0 ? (cf.y + 1.0 - o.y) * delta.y : (st.y < 0 ? (o.y - cf.y) * delta.y : 1e30),
        st.z > 0 ? (cf.z + 1.0 - o.z) * delta.z : (st.z < 0 ? (o.z - cf.z) * delta.z : 1e30));
    [loop] for (uint i = 0u; i < maxSteps; i++)
    {
        float t;
        uint k;
        if (next.x <= next.y && next.x <= next.z) { t = next.x; next.x += delta.x; cell.x += st.x; k = st.x > 0 ? 0u : 1u; }
        else if (next.y <= next.z)                { t = next.y; next.y += delta.y; cell.y += st.y; k = st.y > 0 ? 2u : 3u; }
        else                                      { t = next.z; next.z += delta.z; cell.z += st.z; k = st.z > 0 ? 4u : 5u; }
        if (t >= maxT) { r.kind = 0u; return r; }
        if (all(cell == target)) { r.kind = 0u; return r; }
        if (!PhxGiInWindow(cell)) { r.kind = 2u; r.prev = cell; return r; }
        uint type = PhxGiType(cell);
        if (type == 0u) { r.kind = 3u; return r; }
        if ((PhxGiFlags(type, _PhxGiCount.x) & PHX_GI_FLAG_OCCLUDER) != 0u) { r.kind = 1u; r.k = k; return r; }
        r.prev = cell;
    }
    r.kind = 4u; // step budget exhausted: unknown, never free and never the sky
    return r;
}

// Point on the face of (air, k), just inside the air cell; tangential position uv in [0, 1]^2.
float3 PhxGiFacePoint(int3 air, uint k, float2 uv)
{
    int3 d = PhxGiDir(k);
    float3 p = float3(air);
    float3 ad = abs(float3(d));
    // Along the face axis: 0.001 inside the air cell from the shared boundary.
    float along = (d.x + d.y + d.z) > 0 ? 0.999 : 0.001;
    // Tangential axes in a fixed order (x, y, z without the face axis).
    float3 tang = k < 2u ? float3(0.0, uv.x, uv.y) : (k < 4u ? float3(uv.x, 0.0, uv.y) : float3(uv.x, uv.y, 0.0));
    return p + ad * along + tang * (1.0 - ad);
}

// ---- 0.3.8 sky visibility of the sun ---------------------------------------------------------------
// A sun ray is free only if it leaves the window through air. The game decides how much sky light a
// height receives with its own depth rule (SurvivalAtmospherics.UpdateDepth: 1 at the surface, 0 below
// 16 + UndergroundTransitionRange blocks of depth); 0.3.8 applies that rule at the height where the ray
// leaves the window, not at the player's height, and never the player's room flag. _PhxGiSky.w = 0
// (offline harness default) keeps the 0.3.7 rule: any exit is sky.
float PhxGiSkyFactor(int3 exitCell)
{
    return _PhxGiSky.w > 0.5 ? saturate((float(exitCell.y) + _PhxGiSky.x) * _PhxGiSky.y + _PhxGiSky.z) : 1.0;
}
float PhxGiSunVisibility(float3 o, float3 towardSun, int3 cell)
{
    PhxGiWalk w = PhxGiMarch(o, towardSun, cell, 1e30, int3(-100000, -100000, -100000), 3u * PHX_GI_N);
    return w.kind == 2u ? PhxGiSkyFactor(w.prev) : 0.0;
}

// ---- Stage counters (PhoenixShaderContract.GiStat*) ---------------------------------------------
#define PHX_GI_STAT_STAMP 0u
#define PHX_GI_STAT_LANES 8u
groupshared uint phxGiGroupStats[PHX_GI_STAT_LANES];

void PhxGiStatsBegin(uint gi)
{
    if (gi < PHX_GI_STAT_LANES) phxGiGroupStats[gi] = 0u;
    GroupMemoryBarrierWithGroupSync();
}
// lanes[i] goes to stat word slot[i]; a lane in maxLane uses InterlockedMax.
void PhxGiStatsEnd(uint gi, uint count, uint4 slotsA, uint4 slotsB, uint maxLane)
{
    GroupMemoryBarrierWithGroupSync();
    if (gi < count)
    {
        uint v = phxGiGroupStats[gi];
        uint slot = gi < 4u ? slotsA[gi] : slotsB[gi - 4u];
        if (v != 0u)
        {
            uint before;
            if (gi == maxLane) _PhxGiStats.InterlockedMax(slot * 4u, v, before);
            else _PhxGiStats.InterlockedAdd(slot * 4u, v, before);
        }
    }
}
void PhxGiCount(uint lane, uint v) { if (v != 0u) InterlockedAdd(phxGiGroupStats[lane], v); }
void PhxGiCountMax(uint lane, uint v) { if (v != 0u) InterlockedMax(phxGiGroupStats[lane], v); }

// ---- Clear: both face caches of one cell (6 words each) ------------------------------------------
[numthreads(4, 4, 4)]
void PhxGiClear(uint3 id : SV_DispatchThreadID)
{
    if (any(id >= PHX_GI_N)) return;
    uint base = PhxGiStorageLinear(id) * 6u;
    [unroll] for (uint k = 0u; k < 6u; ++k) { _PhxGiFaceEd[base + k] = 0u; _PhxGiFaceEi[base + k] = 0u; }
}

// ---- Palette: mean linear albedo of each atlas tile (8 x 8 bilinear samples) ---------------
[numthreads(64, 1, 1)]
void PhxGiPalette(uint3 id : SV_DispatchThreadID)
{
    uint e = id.x;
    if (e >= _PhxGiCount.x) return;
    float4 r = _PhxGiRects[e];
    float flags = float(_PhxGiTypeFlags[e / 3u]);
    float3 sum = float3(0.0, 0.0, 0.0);
    if (r.z > 0.0 && r.w > 0.0)
    {
        [loop] for (uint j = 0u; j < 64u; j++)
        {
            float2 f = (float2(j & 7u, j >> 3) + 0.5) / 8.0;
            sum += _PhxGiAtlas.SampleLevel(phx_linear_clamp_sampler, r.xy + f * r.zw, 0.0).rgb;
        }
        sum /= 64.0;
        if (_PhxGiFrame.w > 0.5) sum = pow(max(sum, 0.0), 2.2); // atlas stored without sRGB decode
    }
    else flags = float(uint(flags) & PHX_GI_FLAG_OCCLUDER); // no tile: still occludes, never receives
    sum = PhxFinite3(sum) ? saturate(sum) : float3(0.0, 0.0, 0.0);
    _PhxGiPalette[e] = float4(sum, flags);
}

// ---- Direct: E_d of every receiving face from the game's lights ----------------------------------
// HDRP 17 punctual attenuation (CommonLighting.hlsl): (min(1/d, 100) * window)^2 with
// window = saturate(bias - (d^2 * scale)^2); spot: saturate(cos * angleScale + angleOffset)^2.
// 0.3.8 rectangle (type 3): C# packs I = L (nits) x width x height; one-sided Lambert emission
// saturate(dot(forward, -L)); far-field approximation of HDRP's LTC integration (exact for d >> size).
float3 PhxGiLightAt(int3 air, uint k, float3 p, uint i, out uint tested, out uint shadowed)
{
    tested = 0u; shadowed = 0u;
    float4 l0 = _PhxGiLights[i * 4u + 0u];
    float4 l1 = _PhxGiLights[i * 4u + 1u];
    float4 l2 = _PhxGiLights[i * 4u + 2u];
    float4 l3 = _PhxGiLights[i * 4u + 3u];
    float3 n = -float3(PhxGiDir(k));
    uint type = uint(l0.w + 0.5);
    float3 L = float3(0.0, 1.0, 0.0);
    float dist = 1e30, atten = 0.0;
    int3 target = int3(-100000, -100000, -100000);
    if (type == 2u)
    {
        L = l0.xyz;
        dist = 1e30;
        atten = 1.0;
    }
    else
    {
        float3 v = l0.xyz - p;
        float d2 = max(dot(v, v), 1e-8);
        if (d2 >= l1.w * l1.w) return float3(0.0, 0.0, 0.0);
        dist = sqrt(d2);
        L = v / dist;
        float window = saturate(l3.z - (d2 * l3.y) * (d2 * l3.y));
        float a = min(1.0 / dist, 100.0) * window;
        atten = a * a;
        if (type == 1u)
        {
            float s = saturate(dot(-L, l2.xyz) * l2.w + l3.x);
            atten *= s * s;
        }
        atten *= type == 3u ? saturate(dot(-L, l2.xyz)) : 1.0; // rectangle: one-sided emission
        target = int3(floor(l0.xyz));
    }
    float cosn = dot(n, L);
    if (cosn <= 0.0 || atten <= 0.0) return float3(0.0, 0.0, 0.0);
    tested = 1u;
    // Shadow ray: free only if it reaches the light (or, for the sun, leaves the window towards the sky)
    // through air.
    // Directional: the sky factor of the exit height (atten = 1); punctual: 1 if the target is reached.
    float vis;
    if (type == 2u) vis = PhxGiSunVisibility(p, L, air);
    else
    {
        PhxGiWalk w = PhxGiMarch(p, L, air, dist, target, 2u * PHX_GI_N);
        vis = w.kind == 0u ? 1.0 : 0.0;
    }
    shadowed = vis > 0.0 ? 0u : 1u;
    return l1.rgb * (cosn * atten * vis);
}

// ---- 0.3.9 near-field injection ------------------------------------------------------------------
// E_d of a face is the MEAN irradiance over its 1 m2, which is what its bounce emits, not the value at its
// centre. For a punctual light at height h above the face centre the centre value I / h2 overstates the
// mean I x Omega / A by 1.24x at 1 m, 2.4x at 0.4 m and 6x at 0.2 m (Omega = solid angle of the face seen
// from the light). 0.3.8 therefore turned lights close to blocks (the 0.5 m red light of the flying robot,
// torches on walls) into hot 1 m2 faces whose bounce spread as round patches. Near a point or spot light
// the face is split into 8 x 8 cells uniform in the angle seen from the light: exact solid angle each
// (corner function atan(x y / (h sqrt(x2 + y2 + h2)))), HDRP window2 x spot2 averaged over 2 x 2 angular
// points of the cell, one shadow ray per face quadrant. 2..3 m from the face centre it blends smoothly into the 0.3.8 centre value
// (relative difference < 6 %), so far faces are unchanged and no ring appears at the switch distance.
#define PHX_GI_NEAR_BEGIN 2.0
#define PHX_GI_NEAR_END 3.0
#define PHX_GI_NEAR_CELLS 8u
float PhxGiRectCorner(float x, float y, float h) { return atan(x * y / (h * sqrt(x * x + y * y + h * h))); }

// HDRP punctual attenuation without the inverse square: window2 x spot2 towards q (0 beyond the range).
float PhxGiShape(float4 l0, float4 l1, float4 l2, float4 l3, uint type, float3 q)
{
    float3 v = l0.xyz - q;
    float d2 = max(dot(v, v), 1e-8);
    float window = saturate(l3.z - (d2 * l3.y) * (d2 * l3.y));
    float w = d2 < l1.w * l1.w ? window * window : 0.0; // single exit (Vulkan HLSLcc flags early returns)
    if (type == 1u)
    {
        float s = saturate(dot(-v * rsqrt(d2), l2.xyz) * l2.w + l3.x);
        w *= s * s;
    }
    return w;
}

float3 PhxGiLightNear(int3 air, uint k, uint i, out uint tested, out uint shadowed)
{
    tested = 0u; shadowed = 0u;
    float4 l0 = _PhxGiLights[i * 4u + 0u];
    float4 l1 = _PhxGiLights[i * 4u + 1u];
    float4 l2 = _PhxGiLights[i * 4u + 2u];
    float4 l3 = _PhxGiLights[i * 4u + 3u];
    uint type = uint(l0.w + 0.5);
    float3 n = -float3(PhxGiDir(k));
    float3 p0 = PhxGiFacePoint(air, k, float2(0.0, 0.0));
    float3 ta = k < 2u ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0);
    float3 tb = k < 4u ? float3(0.0, 0.0, 1.0) : float3(0.0, 1.0, 0.0);
    float3 rel = l0.xyz - p0;
    float h = dot(rel, n);
    float3 result = float3(0.0, 0.0, 0.0);
    if (h > 1e-4) // else the light is in or behind the face plane
    {
        float lu = dot(rel, ta), lv = dot(rel, tb);
        int3 target = int3(floor(l0.xyz));
        // Cell edges uniform in the angle atan(x / h) seen from the light (gnomonic grid): small cells under a
        // close light, where window and spot cone vary on the scale of h; near uniform for a distant light.
        float ax0 = atan(-lu / h), ax1 = atan((1.0 - lu) / h), ay0 = atan(-lv / h), ay1 = atan((1.0 - lv) / h);
        float da = (ax1 - ax0) / PHX_GI_NEAR_CELLS, db = (ay1 - ay0) / PHX_GI_NEAR_CELLS;
        // One cell per iteration with its own four corners (no per-row arrays: keeps the kernel's register
        // count, and so the occupancy of every face's sun march, close to 0.3.8).
        float4 part = float4(0.0, 0.0, 0.0, 0.0);
        [loop] for (uint cell = 0u; cell < PHX_GI_NEAR_CELLS * PHX_GI_NEAR_CELLS; cell++)
        {
            float ca = ax0 + da * float(cell % PHX_GI_NEAR_CELLS), cb = ay0 + db * float(cell / PHX_GI_NEAR_CELLS);
            float x0 = h * tan(ca), x1 = h * tan(ca + da), y0 = h * tan(cb), y1 = h * tan(cb + db);
            float omega = PhxGiRectCorner(x1, y1, h) - PhxGiRectCorner(x0, y1, h) - PhxGiRectCorner(x1, y0, h) + PhxGiRectCorner(x0, y0, h);
            // Window and spot at 2 x 2 angular points of the cell (quarter angles), averaged.
            float xa = h * tan(ca + 0.25 * da), xb = h * tan(ca + 0.75 * da), ya = h * tan(cb + 0.25 * db), yb = h * tan(cb + 0.75 * db);
            float shape = PhxGiShape(l0, l1, l2, l3, type, PhxGiFacePoint(air, k, saturate(float2(lu + xa, lv + ya))))
                        + PhxGiShape(l0, l1, l2, l3, type, PhxGiFacePoint(air, k, saturate(float2(lu + xb, lv + ya))))
                        + PhxGiShape(l0, l1, l2, l3, type, PhxGiFacePoint(air, k, saturate(float2(lu + xa, lv + yb))))
                        + PhxGiShape(l0, l1, l2, l3, type, PhxGiFacePoint(air, k, saturate(float2(lu + xb, lv + yb))));
            float2 uv = saturate(float2(lu + h * tan(ca + 0.5 * da), lv + h * tan(cb + 0.5 * db)));
            uint q = (uv.x >= 0.5 ? 1u : 0u) + (uv.y >= 0.5 ? 2u : 0u);
            part += float4(q == 0u, q == 1u, q == 2u, q == 3u) * (max(omega, 0.0) * 0.25 * shape);
        }
        float lit = 0.0, open = 0.0;
        [loop] for (uint q = 0u; q < 4u; q++)
        {
            float pq4 = q == 0u ? part.x : (q == 1u ? part.y : (q == 2u ? part.z : part.w));
            if (!(pq4 > 0.0)) continue;
            float3 pq = PhxGiFacePoint(air, k, float2(q & 1u, q >> 1) * 0.5 + 0.25);
            float3 v = l0.xyz - pq;
            float dq = max(length(v), 1e-4);
            PhxGiWalk w = PhxGiMarch(pq, v / dq, air, dq, target, 2u * PHX_GI_N);
            open += pq4;
            if (w.kind == 0u) lit += pq4;
        }
        tested = open > 0.0 ? 1u : 0u;
        shadowed = open > 0.0 && !(lit > 0.0) ? 1u : 0u;
        result = l1.rgb * lit; // I x sum(Omega x window2 x spot2 x visibility) / A, A = 1 m2
    }
    return result;
}

// E_d contribution of light i to face (air, k); p = face centre.
float3 PhxGiLightFace(int3 air, uint k, float3 p, uint i, out uint tested, out uint shadowed)
{
    float4 l0 = _PhxGiLights[i * 4u + 0u];
    uint type = uint(l0.w + 0.5);
    float wn = 0.0;
    if (type <= 1u)
    {
        float dc = length(l0.xyz - p);
        // Entire face beyond the range (centre to corner <= 0.7072): nothing to integrate.
        wn = dc - 0.7072 >= _PhxGiLights[i * 4u + 1u].w ? 0.0 : 1.0 - smoothstep(PHX_GI_NEAR_BEGIN, PHX_GI_NEAR_END, dc);
    }
    uint t0 = 0u, s0 = 0u, t1 = 0u, s1 = 0u;
    float3 e = float3(0.0, 0.0, 0.0);
    if (wn < 1.0) e += (1.0 - wn) * PhxGiLightAt(air, k, p, i, t0, s0);
    if (wn > 0.0) e += wn * PhxGiLightNear(air, k, i, t1, s1);
    tested = max(t0, t1);
    shadowed = tested != 0u && !(PhxLuma(e) > 0.0) ? 1u : 0u;
    return e;
}

[numthreads(4, 4, 4)]
void PhxGiDirect(uint3 id : SV_DispatchThreadID, uint gi : SV_GroupIndex)
{
    PhxGiStatsBegin(gi);
    if (all(id < PHX_GI_N))
    {
        int3 air = int3(id);
        bool open = PhxGiAir(air);
        uint lights = min(_PhxGiCount.w, PHX_GI_MAX_LIGHTS);
        [loop] for (uint k = 0u; k < 6u; k++)
        {
            float3 e = float3(0.0, 0.0, 0.0);
            if (open && PhxGiFaceAlbedo(air, k).a > 0.5)
            {
                float3 p = PhxGiFacePoint(air, k, float2(0.5, 0.5));
                uint pairs = 0u, blocked = 0u, sun = 0u;
                [loop] for (uint i = 0u; i < lights; i++)
                {
                    uint t, s;
                    float3 c = PhxGiLightFace(air, k, p, i, t, s);
                    e += c;
                    pairs += t; blocked += s;
                    if (uint(_PhxGiLights[i * 4u].w + 0.5) == 2u && PhxLuma(c) > 0.0) sun = 1u;
                }
                PhxGiCount(0u, 1u);            // receiving faces
                PhxGiCount(1u, pairs);         // light-face pairs facing and in range
                PhxGiCount(2u, blocked);       // of which shadowed by blocks
                PhxGiCount(3u, PhxLuma(e) > 1e-7 ? 1u : 0u); // directly lit faces
                PhxGiCountMax(4u, uint(min(PhxLuma(e), 4.0e6) * 1024.0));
                PhxGiCount(5u, max(e.r, max(e.g, e.b)) * PHX_GI_STORE_SCALE > 32704.0 ? 1u : 0u); // half the RGB9E5 range
                PhxGiCount(6u, sun);           // faces lit by the sun
            }
            _PhxGiFaceEd[PhxGiFaceIndex(air, k)] = PhxGiPackE(e);
        }
    }
    PhxGiStatsEnd(gi, 7u, uint4(1u, 2u, 3u, 9u), uint4(10u, 4u, 5u, 0u), 4u);
}

// ---- Gather: E_i of every receiving face from the faces its hemisphere rays hit -------------------
// Stable stratified cosine-weighted directions (golden-angle spiral, lifted), rotated per frame and
// face; ray origins jittered over the face area. Miss (window edge, missing data, ray length) = 0.
float3 PhxGiGatherFace(int3 air, uint k, uint rays, float maxT, out uint hits)
{
    hits = 0u;
    float3 n = -float3(PhxGiDir(k));
    float3 up = abs(n.y) < 0.999 ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0);
    float3 t = normalize(cross(up, n));
    float3 b = cross(n, t);
    uint frame = uint(_PhxGiFrame.z);
    float rot = 6.2831853 * PhxGiHash(uint3(air) + uint3(k * 7u, 0u, 0u), frame);
    float3 sum = float3(0.0, 0.0, 0.0);
    [loop] for (uint r = 0u; r < rays; r++)
    {
        float u = (float(r) + PhxGiHash(uint3(air), frame * 31u + r * 7u + k)) / float(rays);
        float rad = sqrt(u);
        float phi = rot + 2.39996323 * float(r);
        float3 dir = normalize(t * (rad * cos(phi)) + b * (rad * sin(phi)) + n * sqrt(max(1.0 - u, 0.0)));
        float2 jitter = float2(PhxGiHash(uint3(air) + uint3(r, k, 1u), frame), PhxGiHash(uint3(air) + uint3(k, r, 2u), frame));
        float3 o = PhxGiFacePoint(air, k, 0.02 + 0.96 * jitter);
        PhxGiWalk w = PhxGiMarch(o, dir, air, maxT, int3(-100000, -100000, -100000), 4u * PHX_GI_N);
        if (w.kind == 1u)
        {
            hits++;
            sum += PhxGiFaceRadiance(w.prev, w.k);
        }
    }
    return rays == 0u ? float3(0.0, 0.0, 0.0) : sum * (PHX_GI_PI / float(rays));
}

// ---- GI Stability change spheres (0.3.12, used by the 0.3.13 display mean in PhxGiSmooth) ----------
// A displayed face follows E_i at once (display alpha 1) while its cell lies inside one of the change
// spheres C# sets for GiStableBoostSeconds after a light appeared, disappeared, moved, dimmed or was
// recoloured, the sun changed or blocks were edited (GiChangeTracker; radius = light range + trace
// distance, or the whole window). The choice never depends on the noisy estimate itself, so the running
// mean stays unbiased; inside a sphere light changes show as fast as in 0.3.11.
#define PHX_GI_CHANGE_SPHERES 8u
bool PhxGiNearChange(float3 p)
{
    bool hit = false;
    [unroll] for (uint i = 0u; i < PHX_GI_CHANGE_SPHERES; i++)
    {
        float4 s = _PhxGiChange[i];
        float3 d = p - s.xyz;
        hit = hit || (s.w > 0.0 && dot(d, d) < s.w * s.w);
    }
    return hit;
}

[numthreads(4, 4, 4)]
void PhxGiGather(uint3 id : SV_DispatchThreadID, uint gi : SV_GroupIndex)
{
    PhxGiStatsBegin(gi);
    if (all(id < PHX_GI_N))
    {
        int3 air = int3(id);
        bool open = PhxGiAir(air);
        if (!open && PhxGiOccluder(air)) PhxGiCount(0u, 1u);
        // History of this world cell is valid if the cell was inside the previous window too.
        int3 previous = air + _PhxGiShift.xyz;
        bool history = _PhxGiShift.w > 0 && PhxGiInWindow(previous);
        uint rays = clamp(_PhxGiCount.z, 1u, PHX_GI_MAX_RAYS);
        float maxT = clamp(_PhxGiTune.w, 1.0, 48.0);
        float alpha = saturate(_PhxGiTune.x);
        // 0.3.13: the 0.3.11 accumulation for every GI Stability setting (Stability is a display mean now).
        [loop] for (uint k = 0u; k < 6u; k++)
        {
            uint idx = PhxGiFaceIndex(air, k);
            float3 ei = float3(0.0, 0.0, 0.0);
            if (open && PhxGiFaceAlbedo(air, k).a > 0.5)
            {
                uint hits;
                float3 fresh = PhxGiGatherFace(air, k, rays, maxT, hits);
                float3 old = history ? PhxGiUnpackE(_PhxGiFaceEi[idx]) : fresh;
                ei = lerp(old, fresh, alpha);
                float3 ed = PhxGiUnpackE(_PhxGiFaceEd[idx]);
                bool direct = PhxLuma(ed) > 1e-7;
                bool indirect = PhxLuma(ei) > 1e-7;
                PhxGiCount(1u, 1u);
                PhxGiCount(2u, direct || indirect ? 1u : 0u);
                PhxGiCount(3u, !direct && indirect ? 1u : 0u);
                PhxGiCount(4u, hits);
                PhxGiCountMax(5u, uint(min(PhxLuma(ei), 4.0e6) * 1024.0));
            }
            _PhxGiFaceEi[idx] = PhxGiPackE(ei);
        }
    }
    PhxGiStatsEnd(gi, 6u, uint4(7u, 8u, 16u, 17u), uint4(15u, 6u, 0u, 0u), 5u);
}

// ---- Trace: per receiver texel, the face's E_i / pi, reconstructed over coplanar neighbour faces ----
// 0.3.9: uniform cubic B-spline over the 4 x 4 coplanar faces around the pixel (was bilinear over 2 x 2).
// Bilinear passes a face's gather noise through unfiltered at its centre and smooths only at its corners,
// so noise and single hot faces showed as face-sized blobs and diamonds; the B-spline weighs every
// position alike (C2, partition of unity, reproduces linear gradients exactly, kernel sd 0.58 m vs
// 0.41 m). A face counts only if it exists, receives and is 4-connected to the pixel's own face through
// counted faces inside the 4 x 4 patch, so a wall between two coplanar floors cuts the filter (no leak).
float PhxGiBSpline(float t, uint i)
{
    float s = 1.0 - t;
    return i == 0u ? s * s * s / 6.0
         : (i == 1u ? (3.0 * t * t * t - 6.0 * t * t + 4.0) / 6.0
         : (i == 2u ? (-3.0 * t * t * t + 3.0 * t * t + 3.0 * t + 1.0) / 6.0 : t * t * t / 6.0));
}
uint PhxGiGrow4(uint m) { return (m | ((m << 1) & 0xEEEEu) | ((m >> 1) & 0x7777u) | (m << 4) | (m >> 4)) & 0xFFFFu; }

float3 PhxGiFaceIrradiance(float3 c, int3 air, uint k, out float wsum)
{
    int3 d = PhxGiDir(k);
    int3 ta = k < 2u ? int3(0, 1, 0) : int3(1, 0, 0);
    int3 tb = k < 4u ? int3(0, 0, 1) : int3(0, 1, 0);
    float fa = clamp(dot(c - (float3(air) + 0.5), float3(ta)), -0.5, 0.5);
    float fb = clamp(dot(c - (float3(air) + 0.5), float3(tb)), -0.5, 0.5);
    // Patch faces ba - 1 .. ba + 2 (relative to the pixel's face); the pixel lies between ba and ba + 1.
    int ba = fa >= 0.0 ? 0 : -1, bb = fb >= 0.0 ? 0 : -1;
    float ua = fa - float(ba), ub = fb - float(bb);
    uint valid = 0u;
    [unroll] for (uint j = 0u; j < 16u; j++)
    {
        int3 a = air + ta * (ba - 1 + int(j & 3u)) + tb * (bb - 1 + int(j >> 2));
        bool ok = PhxGiInWindow(a) && PhxGiInWindow(a + d) && PhxGiAir(a) && PhxGiFaceAlbedo(a, k).a >= 0.5;
        valid |= ok ? (1u << j) : 0u;
    }
    uint reach = valid & (1u << (uint(1 - bb) * 4u + uint(1 - ba)));
    [unroll] for (uint it = 0u; it < 6u; it++) reach = PhxGiGrow4(reach) & valid;
    float3 sum = float3(0.0, 0.0, 0.0);
    wsum = 0.0;
    [unroll] for (uint q = 0u; q < 16u; q++)
    {
        if ((reach & (1u << q)) == 0u) continue;
        int3 a = air + ta * (ba - 1 + int(q & 3u)) + tb * (bb - 1 + int(q >> 2));
        float w = PhxGiBSpline(ua, q & 3u) * PhxGiBSpline(ub, q >> 2);
        uint idx = PhxGiFaceIndex(a, k);
        sum += w * PhxGiUnpackE(_PhxGiFaceEi[idx]); // E_d in the Direct view (C# binds FaceEd here)
        wsum += w;
    }
    return wsum > 1e-6 ? sum / wsum : float3(0.0, 0.0, 0.0);
}

uint PhxGiDirOf(float3 face) { return face.x > 0.5 ? 1u : (face.x < -0.5 ? 0u : (face.y > 0.5 ? 3u : (face.y < -0.5 ? 2u : (face.z > 0.5 ? 5u : 4u)))); }

uint PhxGiTraceOne(uint3 id, out float luma)
{
    luma = 0.0;
    if (!PhxInside(id.xy, _PhxGiExtent.zw)) return 0u;
    uint traced = 0u;
    uint2 p = min(PhxGiTracePixel(id.xy, _PhxGiCount.y), _PhxGiExtent.xy - 1u); // 0.3.10: 50 / 75 / 100 % trace
    float4 o = float4(0.0, 0.0, 0.0, 0.0);
    float sunFactor = 0.0;
    float d = PhxLoadArray1(_PhxGiDepth, p, PHX_MONO_SLICE);
    if (!PhxIsSky(d, _PhxGiFrame.y))
    {
        float3 world = PhxGiWorld(p, d);
        float3 n = PhxDecodeNormalBuffer(PhxLoadArray4(_PhxGiNormal, p, PHX_MONO_SLICE));
        float3 c = PhxGiCell(world);
        float3 view = world - _PhxGiCamera.xyz;
        // The classification the composite runs (PhxGiClassifyFace), so a texel is traced
        // exactly when the composite can use it.
        PhxGiFaceHit h;
        bool onFace = PhxGiClassifyFace(c, n, view, length(view) / _PhxGiOrigin.w, _PhxGiTypes, _PhxGiPaletteRO, PHX_GI_N, _PhxGiCount.x, h);
        if (onFace)
        {
            uint k = PhxGiDirOf(h.face); // the occluder lies at shell - face = shell + dir(k)
            if (PhxGiFaceAlbedo(h.shell, k).a > 0.5)
            {
                float wsum;
                float3 e = PhxGiFaceIrradiance(c, h.shell, k, wsum);
                o = float4(e * (PHX_GI_STORE_SCALE / PHX_GI_PI), PhxGiFaceCode(h.face));
                traced = 1u;
                luma = PhxLuma(e * (1.0 / PHX_GI_PI));
                // 0.3.8: sun factor of this texel's own position (block-sharp voxel shadow): cosine with
                // the geometric face normal x sky visibility of a ray from just in front of the face.
                if (_PhxGiSunDir.w > 0.5)
                {
                    float cosn = dot(h.face, _PhxGiSunDir.xyz);
                    if (cosn > 0.0) sunFactor = cosn * PhxGiSunVisibility(c + h.face * 0.002, _PhxGiSunDir.xyz, h.shell);
                }
            }
        }
    }
    _PhxGiTraceOut[id.xy] = o;
    _PhxGiSunOut[id.xy] = sunFactor;
    return traced;
}

[numthreads(8, 8, 1)]
void PhxGiTrace(uint3 id : SV_DispatchThreadID, uint gi : SV_GroupIndex)
{
    PhxGiStatsBegin(gi);
    float luma;
    uint traced = PhxGiTraceOne(id, luma);
    bool lit = traced != 0u && luma > 1e-7;
    PhxGiCount(0u, traced);
    PhxGiCount(1u, lit ? 1u : 0u);
    PhxGiCount(2u, lit ? uint(min(luma * 65536.0 + 0.5, 2047.0)) : 0u); // 1920x1080 x 2047 < 2^32
    PhxGiCountMax(3u, lit ? uint(min(luma, 4095.0) * 1048576.0) : 0u);
    PhxGiStatsEnd(gi, 4u, uint4(11u, 12u, 13u, 14u), uint4(0u, 0u, 0u, 0u), 3u);
    // The trace is the last kernel of the chain: its stamp proves this frame's work executed.
    if (all(id == 0u))
        _PhxGiStats.Store(PHX_GI_STAT_STAMP * 4u, (uint(_PhxGiFrame.z) & 0xFFFFu) + 1u);
}

// ---- GI Softness and GI Stability: display filter of the indirect field (0.3.12, 0.3.13) ------------
// 0.3.13: runs when either filter is on. Spatial (Softness, sigma _PhxGiTune.z > 0): the local linear fit
// below, else the face's own E_i. Temporal (Stability, display alpha _PhxGiTune.y in (0, 1)): an
// exponential mean of that value in _PhxGiFaceOut itself, with dithered RGB9E5 (unbiased), only where
// the face's history is valid (C# passes y = 0 when _PhxGiFaceOut did not hold last frame's display) and
// outside the change spheres. A mean of a stationary field equals the field: steady-state energy and
// light falloff are those of E_i; only frame-to-frame fluctuation is reduced.
// Per receiving face, a normalised Gaussian mean (sigma = _PhxGiTune.z cells) of E_i over the coplanar
// faces of the 5 x 5 patch around it that are 4-connected to it through receiving faces: the trace's own
// rule, so a wall between two coplanar floors still cuts the filter and no light passes a solid block.
// C# binds the result (_PhxGiFaceOut) as the trace's _PhxGiFaceEi. Nothing else reads it: light transport,
// E_d, the gather history and the Direct view are unchanged, and the receiver albedo multiplies per pixel
// afterwards, so the irradiance distribution is smoothed and texture detail is not.
uint PhxGiGrow5(uint m)
{
    // 5 x 5 patch, bit = row * 5 + column; a column step must not wrap into the next row.
    return (m | ((m << 1) & 0x1EF7BDEu) | ((m >> 1) & 0x0F7BDEFu) | (m << 5) | (m >> 5)) & 0x1FFFFFFu;
}

// 0.3.13: intercept a of the weighted least-squares plane through the patch (3 x 3 normal equations,
// Cramer's rule on the first column of the inverse). A small ridge (1e-4 of the weight) keeps a patch of
// one row or one column solvable; a singular system falls back to the weighted mean. The result is
// clamped to the patch's own range, so the fit never extrapolates noise into an overshoot or below 0.
float3 PhxGiLocalLinear(float s0, float su, float sv, float suu, float suv, float svv, float3 y0, float3 yu, float3 yv, float3 lo, float3 hi)
{
    float ridge = 1e-4 * s0;
    float uu = suu + ridge, vv = svv + ridge;
    float c00 = uu * vv - suv * suv;
    float c01 = -(su * vv - suv * sv);
    float c02 = su * suv - uu * sv;
    float det = s0 * c00 + su * c01 + sv * c02;
    float3 a = det > 1e-6 * s0 * s0 * s0 ? (c00 * y0 + c01 * yu + c02 * yv) / det : y0 / max(s0, 1e-6);
    return clamp(a, lo, hi);
}

[numthreads(4, 4, 4)]
void PhxGiSmooth(uint3 id : SV_DispatchThreadID)
{
    if (any(id >= PHX_GI_N)) return;
    int3 air = int3(id);
    bool open = PhxGiAir(air);
    bool spatial = _PhxGiTune.z > 0.0;
    float sigma = max(_PhxGiTune.z, 0.05);
    float falloff = 0.5 / (sigma * sigma);
    float alphaD = saturate(_PhxGiTune.y);
    bool history = _PhxGiShift.w > 0 && PhxGiInWindow(air + _PhxGiShift.xyz);
    bool temporal = alphaD > 0.0 && alphaD < 1.0 && history && !PhxGiNearChange(float3(air) + 0.5);
    uint frame = uint(_PhxGiFrame.z);
    [loop] for (uint k = 0u; k < 6u; k++)
    {
        uint idx = PhxGiFaceIndex(air, k);
        uint packed = 0u;
        if (open && PhxGiFaceAlbedo(air, k).a > 0.5)
        {
          float3 shown = PhxGiUnpackE(_PhxGiFaceEi[idx]);
          [branch] if (spatial)
          {
            int3 d = PhxGiDir(k);
            int3 ta = k < 2u ? int3(0, 1, 0) : int3(1, 0, 0);
            int3 tb = k < 4u ? int3(0, 0, 1) : int3(0, 1, 0);
            uint valid = 0u;
            [unroll] for (uint j = 0u; j < 25u; j++)
            {
                int3 a = air + ta * (int(j % 5u) - 2) + tb * (int(j / 5u) - 2);
                bool ok = PhxGiInWindow(a) && PhxGiInWindow(a + d) && PhxGiAir(a) && PhxGiFaceAlbedo(a, k).a >= 0.5;
                valid |= ok ? (1u << j) : 0u;
            }
            uint reach = valid & (1u << 12u);
            [unroll] for (uint it = 0u; it < 8u; it++) reach = PhxGiGrow5(reach) & valid;
            // 0.3.13: weighted local linear fit E ~ a + b u + c v (Gaussian weights), evaluated at the face
            // itself (a). A symmetric patch gives exactly the 0.3.12 Gaussian mean; at a wall edge, a corner
            // or a cut patch the fit keeps the light gradient instead of pulling the face towards the
            // one-sided neighbours (0.3.12 flattened bright corners and narrow shafts: owner report).
            float s0 = 0.0, su = 0.0, sv = 0.0, suu = 0.0, suv = 0.0, svv = 0.0;
            float3 y0 = float3(0.0, 0.0, 0.0), yu = float3(0.0, 0.0, 0.0), yv = float3(0.0, 0.0, 0.0);
            float3 lo = float3(1e30, 1e30, 1e30), hi = float3(0.0, 0.0, 0.0);
            [unroll] for (uint q = 0u; q < 25u; q++)
            {
                if ((reach & (1u << q)) == 0u) continue;
                int da = int(q % 5u) - 2, db = int(q / 5u) - 2;
                float u = float(da), v = float(db);
                float w = exp(-float(da * da + db * db) * falloff);
                float3 e = PhxGiUnpackE(_PhxGiFaceEi[PhxGiFaceIndex(air + ta * da + tb * db, k)]);
                s0 += w; su += w * u; sv += w * v; suu += w * u * u; suv += w * u * v; svv += w * v * v;
                y0 += w * e; yu += (w * u) * e; yv += (w * v) * e;
                lo = min(lo, e); hi = max(hi, e);
            }
            shown = PhxGiLocalLinear(s0, su, sv, suu, suv, svv, y0, yu, yv, lo, hi); // the face itself is always counted (weight 1)
          }
          if (temporal)
          {
            float3 es = lerp(PhxGiUnpackE(_PhxGiFaceOut[idx]), shown, alphaD);
            float h = PhxGiHash(uint3(air) + uint3(k * 3u, 5u, 11u), frame * 13u + 3u);
            packed = PhxGiPackEDither(es, frac(h + float3(0.0, 0.6180340, 0.2360680)));
          }
          else packed = PhxGiPackE(shown);
        }
        _PhxGiFaceOut[idx] = packed;
    }
}

// ---- Compare (0.6.5): same-frame composite measurement ------------------------------------
// Classifies camera pixels with PhxGiCompositeEval, the function the composite fragment runs, and
// predicts the colour it writes. Dispatched twice after the composite draw on measurement frames:
//   ROI  (region GiCmpRoi, stride 1, delta 1): the centred 1/8 x 1/8 of the camera; _PhxGiRoi slice 0
//        is the camera colour copied immediately before the draw, slice 1 immediately after it, so the
//        measured delta is what the composite actually changed in the target.
//   FULL (region GiCmpFull, stride 8, delta 0): the whole frame on an 8 px grid, classification only.
#define PHX_GI_CMP_LANES 44u // 0.3.10: lanes 40-43 -> words 60-63 (light-model consistency)
groupshared uint phxGiCmpGroup[PHX_GI_CMP_LANES];

void PhxGiCmpAdd(uint lane, uint v) { if (v != 0u) InterlockedAdd(phxGiCmpGroup[lane], v); }
uint PhxGiCmpQ(float v, float cap, float scale) { return uint(clamp(v, 0.0, cap) * scale + 0.5); }

[numthreads(8, 8, 1)]
void PhxGiCompare(uint3 id : SV_DispatchThreadID, uint gi : SV_GroupIndex)
{
    if (gi < PHX_GI_CMP_LANES) phxGiCmpGroup[gi] = 0u;
    GroupMemoryBarrierWithGroupSync();
    uint mode = min(_PhxGiCmpMode.w, 5u); // 0.3.12: view 5 surface smoothness
    bool delta = _PhxGiCmpMode.z != 0u;
    float exposure = _ExposureTexture.Load(int3(0, 0, 0)).x;
    uint2 p = _PhxGiCmpRect.xy + id.xy * max(_PhxGiCmpMode.x, 1u);
    if (all(id.xy < _PhxGiCmpRect.zw) && all(p < _PhxGiExtent.xy))
    {
        PhxGiCompositeIn c;
        c.invViewProj = _PhxGiInvViewProj;
        c.extent = float2(_PhxGiExtent.xy);
        c.ySign = _PhxGiFrame.x;
        c.reversedZ = _PhxGiFrame.y;
        c.camera = _PhxGiCamera;
        c.origin = _PhxGiOrigin;
        c.n = PHX_GI_N;
        c.traceExtent = _PhxGiExtent.zw;
        c.divisor = _PhxGiCount.y;
        c.entries = _PhxGiCount.x;
        c.fade = _PhxGiCmpView.xy;
        c.albedoMode = uint(_PhxGiSunMissing.w + 0.5);
        c.sunMissing = _PhxGiSunMissing.rgb;
        PhxGiCompositeOut r = PhxGiCompositeEval(p, c, _PhxGiDepth, _PhxGiNormal, _PhxGiTraceIn, _PhxGiTypes, _PhxGiPaletteRO, _PhxGiBase, _PhxGiSunIn);
        float3 add = PhxGiCompositeColour(r, mode, exposure, _PhxGiCmpView.z);
        float predicted = PhxLuma(add);
        PhxGiCmpAdd(0u, 1u);
        if (r.reason == PHX_GIC_ACCEPTED)
        {
            PhxGiCmpAdd(predicted > 1e-6 ? 7u : 6u, 1u);
            PhxGiCmpAdd(12u, PhxGiCmpQ(PhxLuma(r.albedo), 4.0, 4096.0));
            PhxGiCmpAdd(13u, PhxGiCmpQ(PhxLuma(r.irradiance), 0.015625, 1048576.0));
            PhxGiCmpAdd(14u, PhxGiCmpQ(r.fade, 4.0, 4096.0));
        }
        else PhxGiCmpAdd(r.reason, 1u);
        PhxGiCmpAdd(9u, PhxGiCmpQ(predicted, 4.0, 4096.0));
        if (delta)
        {
            float3 before = _PhxGiRoi.Load(int4(int2(id.xy), 0, 0)).rgb;
            float3 after = _PhxGiRoi.Load(int4(int2(id.xy), 1, 0)).rgb;
            if (!PhxFinite3(before) || !PhxFinite3(after)) PhxGiCmpAdd(11u, 1u);
            else
            {
                // Same-pixel RGB diagnostics, no writes to the scene or exposure.
                [unroll] for(uint channel=0u;channel<3u;channel++) {
                    PhxGiCmpAdd(18u+channel,PhxGiCmpQ(before[channel],4.0,4096.0));
                    PhxGiCmpAdd(21u+channel,PhxGiCmpQ(after[channel],4.0,4096.0));
                    if (r.reason==PHX_GIC_ACCEPTED) {
                        PhxGiCmpAdd(24u+channel,PhxGiCmpQ(r.albedo[channel],1.0,4096.0));
                        PhxGiCmpAdd(27u+channel,PhxGiCmpQ(r.irradiance[channel],0.015625,1048576.0));
                        // 0.3.8: HDRP GBuffer0 and palette albedo of the same pixels (words 50-55).
                        if (r.baseValid != 0u) PhxGiCmpAdd(30u+channel,PhxGiCmpQ(r.base[channel],1.0,4096.0));
                        PhxGiCmpAdd(33u+channel,PhxGiCmpQ(r.palette[channel],1.0,4096.0));
                    }
                }
                // 0.3.10 light-model consistency (ROI words 60-63). For this dispatch C# binds the direct
                // cache _PhxGiFaceEd as _PhxGiFaceEi, so PhxGiFaceIrradiance returns the GI light model's E_d
                // at the pixel, reconstructed like the Direct view. albedo x E_d / pi x exposure, without the
                // sun share the native renderer suppresses (it is not drawn natively), is the native direct
                // light the GI model assumes at this pixel. The native pixel before the composite holds direct
                // + ambient + specular + emission, so it can only be darker than that model term when the
                // GI light model is brighter than what HDRP actually draws (meshes HDRP shadows and the voxels
                // do not, light layers, cookies, light units).
                if (r.reason==PHX_GIC_ACCEPTED) {
                    float dz = PhxLoadArray1(_PhxGiDepth, p, PHX_MONO_SLICE);
                    float3 wpos = PhxGiWorld(p, dz);
                    float3 wn = PhxDecodeNormalBuffer(PhxLoadArray4(_PhxGiNormal, p, PHX_MONO_SLICE));
                    float3 wc = PhxGiCell(wpos);
                    float3 wv = wpos - _PhxGiCamera.xyz;
                    PhxGiFaceHit wh;
                    if (PhxGiClassifyFace(wc, wn, wv, length(wv) / _PhxGiOrigin.w, _PhxGiTypes, _PhxGiPaletteRO, PHX_GI_N, _PhxGiCount.x, wh)) {
                        float ws;
                        float3 ed = PhxGiFaceIrradiance(wc, wh.shell, PhxGiDirOf(wh.face), ws);
                        float model = PhxLuma(r.albedo * max(ed * (1.0 / PHX_GI_PI) - r.sunIrradiance, 0.0)) * exposure;
                        if (PhxFinite3(ed) && model > 1e-6) {
                            float nat = PhxLuma(before);
                            PhxGiCmpAdd(40u, PhxGiCmpQ(nat, 64.0, 256.0));
                            PhxGiCmpAdd(41u, PhxGiCmpQ(model, 64.0, 256.0));
                            PhxGiCmpAdd(42u, model > 1.05 * nat + 1e-5 ? 1u : 0u);
                            PhxGiCmpAdd(43u, 1u);
                        }
                    }
                }
                if (r.reason==PHX_GIC_ACCEPTED) {
                    PhxGiCmpAdd(36u, r.baseValid);
                    float sunAdd = PhxLuma(r.albedo * r.sunIrradiance) * min(_PhxGiCmpView.z, 1.0) * exposure * r.fade;
                    PhxGiCmpAdd(37u, PhxGiCmpQ(sunAdd, 4.0, 4096.0));
                    PhxGiCmpAdd(38u, r.sunFactor > 1e-4 ? 1u : 0u);
                    PhxGiCmpAdd(39u, PhxGiCmpQ(r.sunFactor, 1.0, 4096.0));
                }
                float lb = PhxLuma(before), la = PhxLuma(after);
                float le = mode == 0u ? PhxLuma(before + add) : predicted;
                float dl = la - lb;
                float tol = 0.002 * max(max(abs(le), abs(lb)), 0.0) + 1e-5; // RGBA16F rounding of the blend result
                PhxGiCmpAdd(8u, PhxGiCmpQ(lb, 64.0, 256.0));
                PhxGiCmpAdd(10u, PhxGiCmpQ(dl, 4.0, 4096.0));
                if (abs(la - le) > tol) PhxGiCmpAdd(11u, 1u);
                if (dl < -tol) PhxGiCmpAdd(15u, 1u);
                InterlockedMax(phxGiCmpGroup[16], PhxGiCmpQ(dl, 4.0, 4096.0));
            }
        }
        InterlockedMax(phxGiCmpGroup[17], PhxGiCmpQ(predicted, 4.0, 4096.0));
    }
    GroupMemoryBarrierWithGroupSync();
    uint base = _PhxGiCmpMode.y;
    uint old;
    if (gi < 16u)
    {
        uint v = phxGiCmpGroup[gi];
        if (v != 0u) _PhxGiCompare.InterlockedAdd((base + gi) * 4u, v, old);
    }
    else if (gi < PHX_GI_CMP_LANES && delta)
    {
        uint v = phxGiCmpGroup[gi];
        if (gi >= 18u) _PhxGiCompare.InterlockedAdd((20u + gi)*4u,v,old);
        else if (v != 0u) _PhxGiCompare.InterlockedMax((20u + gi) * 4u, v, old); // lanes 16, 17 -> words 36, 37
    }
    if (all(id == 0u) && delta)
    {
        _PhxGiCompare.Store(0u, (uint(_PhxGiFrame.z) & 0xFFFFu) + 1u); // same stamp as the trace
        _PhxGiCompare.Store(4u, asuint(exposure));
        _PhxGiCompare.Store(8u, mode);
        _PhxGiCompare.Store(12u, asuint(_PhxGiCmpView.z));
    }
}

// ---- 0.3.8 HDRP albedo probe ---------------------------------------------------------------------
// Every GiProbeStride-th camera pixel (_PhxGiCmpMode.x) that the composite classification accepts as a
// receiving block face adds HDRP's GBuffer0 rgb (the diffuse colour HDRP's deferred lighting multiplies)
// to the counters of its palette entry. C# divides by the count and compares with the palette (atlas
// tile mean). Dispatched only when C# verified deferred rendering and the GBuffer0 format.
// Words: 0 stamp, 1 samples, 2 accepted, 3 out of range; then per entry {count, r, g, b} (x 1024).
groupshared uint phxGiProbeGroup[3];

[numthreads(8, 8, 1)]
void PhxGiAlbedoProbe(uint3 id : SV_DispatchThreadID, uint gi : SV_GroupIndex)
{
    if (gi < 3u) phxGiProbeGroup[gi] = 0u;
    GroupMemoryBarrierWithGroupSync();
    uint2 p = id.xy * max(_PhxGiCmpMode.x, 1u);
    if (all(p < _PhxGiExtent.xy))
    {
        float d = PhxLoadArray1(_PhxGiDepth, p, PHX_MONO_SLICE);
        if (!PhxIsSky(d, _PhxGiFrame.y))
        {
            float3 world = PhxGiWorld(p, d);
            float3 n = PhxDecodeNormalBuffer(PhxLoadArray4(_PhxGiNormal, p, PHX_MONO_SLICE));
            float3 c = PhxGiCell(world);
            float3 view = world - _PhxGiCamera.xyz;
            PhxGiFaceHit h;
            if (PhxGiClassifyFace(c, n, view, length(view) / _PhxGiOrigin.w, _PhxGiTypes, _PhxGiPaletteRO, PHX_GI_N, _PhxGiCount.x, h))
            {
                uint entry = PhxGiType(h.solid) * 3u + PhxGiPaletteFace(h.face);
                if (entry < _PhxGiCount.x && (uint(_PhxGiPaletteRO[entry].a + 0.5) & PHX_GI_FLAG_RECEIVER) != 0u)
                {
                    InterlockedAdd(phxGiProbeGroup[0], 1u);
                    float3 b = _PhxGiBase.Load(int4(int2(p), int(PHX_MONO_SLICE), 0)).rgb;
                    if (PhxFinite3(b) && all(b >= 0.0) && all(b <= 1.0001))
                    {
                        InterlockedAdd(phxGiProbeGroup[1], 1u);
                        uint word = 4u + entry * 4u;
                        uint3 q = uint3(saturate(b) * 1024.0 + 0.5);
                        InterlockedAdd(_PhxGiProbe[word], 1u);
                        InterlockedAdd(_PhxGiProbe[word + 1u], q.r);
                        InterlockedAdd(_PhxGiProbe[word + 2u], q.g);
                        InterlockedAdd(_PhxGiProbe[word + 3u], q.b);
                    }
                    else InterlockedAdd(phxGiProbeGroup[2], 1u);
                }
            }
        }
    }
    GroupMemoryBarrierWithGroupSync();
    if (gi < 3u && phxGiProbeGroup[gi] != 0u) InterlockedAdd(_PhxGiProbe[1u + gi], phxGiProbeGroup[gi]);
    if (all(id == 0u)) _PhxGiProbe[0] = (uint(_PhxGiFrame.z) & 0xFFFFu) + 1u;
}

#endif
