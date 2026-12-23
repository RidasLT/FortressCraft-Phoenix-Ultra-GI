// Phoenix Ultra GI marker, array view, additive composite, buffer view and GI composite programs.
// Contract 0.6.5-t3.
// The ShaderLab file PhoenixMarker.shader includes these entry points. The offline
// validator compiles the same entry points with fxc (vs_5_0/ps_5_0) and dxc (6_0).
//
// Draw contract (C# side, see PhoenixShaderContract):
//   Pass PhoenixMarker           DrawProcedural(identity, mat, 0, Triangles, 12)
//   Pass PhoenixArrayView        DrawProcedural(identity, mat, 1, Triangles, 6)
//   Pass PhoenixAdditiveComposite DrawProcedural(identity, mat, 2, Triangles, 3)
//   Pass PhoenixBufferView       DrawProcedural(identity, mat, 3, Triangles, 48, 1, block)
//   Pass PhoenixGIComposite      DrawProcedural(identity, mat, 4, Triangles, 3, 1, block)
//   Pass PhoenixGIView           DrawProcedural(identity, mat, 5, Triangles, 3, 1, block)
// The render target is bound by the caller: camera color RTHandle, mip 0,
// array slice 0, Load/Store, no depth attachment.

#ifndef PHOENIX_MARKER_INCLUDED
#define PHOENIX_MARKER_INCLUDED

#include "PhoenixCommon.hlsl"

// Loose uniforms land in Unity's $Globals cbuffer and are set per material or
// MaterialPropertyBlock. None of them come from HDRP.
float4 _PhxRectNdc;         // marker rect (xMin, yMin, xMax, yMax) in NDC, before flipY
float4 _PhxIndicatorNdc;    // xy = indicator triangle legs in NDC (max,max corner), zw unused
float4 _PhxColor;           // marker color (rgb written, alpha ignored)
float4 _PhxIndicatorColor;  // indicator color (rgb written, alpha ignored)
float  _PhxFlipY;        // +1 or -1
float  _PhxClipZ;        // clip-space z in [0, 1]; ZTest Always ignores it

Texture2DArray<float4> _PhxSource;   // array view / composite source
float4 _PhxViewParams;   // xy = destination origin px, zw = source px per destination px
float4 _PhxSourceInfo;   // xy = source extent px, z = slice, w = unused (float: Unity material
                         // properties are float-typed, converted with uint() below)
float4 _PhxViewScale;    // per-channel scale for display
float4 _PhxViewBias;     // per-channel bias for display

Texture2D<float2> _PhxExposure;      // HDRP exposure texture, bound explicitly
float  _PhxUseExposure;  // > 0.5 multiplies composite by exposure.x
float  _PhxIntensity;    // composite intensity

// ---- T2 buffer view inputs. Every texture comes from a MaterialPropertyBlock except
// HDRP's global exposure texture. The camera colour is never sampled directly: the
// caller copies it into an owned array (_PhxColorCopy) before drawing into it.
Texture2DArray<float4> _PhxColorCopy;   // owned copy of camera colour slice 0
Texture2DArray<float>  _PhxDepth;       // camera depth-stencil, depth plane, not bound as target
Texture2DArray<float4> _PhxNormal;      // HDRP resolved normal buffer (R8G8B8A8_UNorm)
Texture2DArray<float4> _PhxMotion;      // HDRP resolved motion vectors (R16G16_SFloat)
Texture3D<float4>      _PhxVolume;      // owned 3D UAV written by PhxFill3D
Texture2DArray<float4> _PhxSliceTest;   // owned 2-slice array written by PhxFillArray
Texture2D<float2>      _ExposureTexture; // HDRP global: x = exposure multiplier, y = EV100
float4x4 _PhxInvViewProj;  // HDCamera.mainViewConstants.invViewProjMatrix
float4 _PhxPanelRectNdc;   // panel (xMin, yMin, xMax, yMax), screen-oriented NDC
float4 _PhxBufferInfo;     // xy = actual camera size px, z = ndcYSign, w = 3D volume size
float4 _PhxBufferFlags;    // x = normal available, y = motion available, z = reversed Z, w = slice test size
float4 _PhxCameraPosWS;    // xyz = camera world position, w = 1 if camera-relative rendering

struct PhxVaryings
{
    float4 positionCS : SV_POSITION;
    nointerpolation float4 color : COLOR0;
};

// ---- Pass 0: centred marker + orientation indicator, 12 vertices ----------
// Cyan square with a magenta right triangle in its clip-space (+x, +y*flipY)
// corner. The owner reports which screen corner of the square is magenta.
PhxVaryings PhxMarkerVert(uint vertexId : SV_VertexID)
{
    PhxVaryings o;
    float3 v = PhxMarkerVertexNdc(vertexId, _PhxRectNdc, _PhxIndicatorNdc.xy);
    o.positionCS = float4(v.x, v.y * _PhxFlipY, _PhxClipZ, 1.0);
    o.color = v.z > 0.5 ? _PhxIndicatorColor : _PhxColor;
    return o;
}

float4 PhxMarkerFrag(PhxVaryings i) : SV_Target0
{
    // Blend Off and ColorMask RGB: destination alpha is preserved.
    return float4(i.color.rgb, 1.0);
}

// ---- Pass 1: Texture2DArray view into the marker rect, 6 vertices ---------
PhxVaryings PhxArrayViewVert(uint vertexId : SV_VertexID)
{
    PhxVaryings o;
    o.positionCS = PhxQuadVertex(vertexId % 6u, _PhxRectNdc, _PhxFlipY, _PhxClipZ);
    o.color = float4(0.0, 0.0, 0.0, 1.0);
    return o;
}

float4 PhxArrayViewFrag(PhxVaryings i) : SV_Target0
{
    // SV_POSITION.xy is the pixel centre in the bound target.
    float2 local = max(i.positionCS.xy - _PhxViewParams.xy, 0.0);
    uint2 src = uint2(local * _PhxViewParams.zw);
    uint2 extent = max(uint2(_PhxSourceInfo.xy), uint2(1u, 1u));
    src = min(src, extent - 1u);
    float4 v = PhxLoadArray4(_PhxSource, src, uint(_PhxSourceInfo.z));
    float4 o = v * _PhxViewScale + _PhxViewBias;
    o.a = 1.0;
    return o;
}

// ---- Pass 2: additive composite of an owned array buffer, 3 vertices ------
PhxVaryings PhxCompositeVert(uint vertexId : SV_VertexID)
{
    PhxVaryings o;
    o.positionCS = PhxFullscreenTriangleVertex(vertexId, _PhxClipZ);
    o.color = float4(0.0, 0.0, 0.0, 0.0);
    return o;
}

float4 PhxCompositeFrag(PhxVaryings i) : SV_Target0
{
    // Nearest source texel for now. The future GI replaces this with a
    // depth/normal-aware upsample in a separate, reviewed shader version.
    uint2 src = uint2(i.positionCS.xy * _PhxViewParams.zw);
    uint2 extent = max(uint2(_PhxSourceInfo.xy), uint2(1u, 1u));
    src = min(src, extent - 1u);
    float3 gi = PhxLoadArray4(_PhxSource, src, uint(_PhxSourceInfo.z)).rgb;
    float exposure = PhxExposureMultiplier(_PhxExposure, _PhxUseExposure);
    // Blend One One with ColorMask RGB: adds light and leaves destination alpha unchanged.
    return float4(gi * (_PhxIntensity * exposure), 0.0);
}

// ---- Pass 3: buffer view panel, 8 tiles x 6 vertices --------------------------
// Tile order (PhoenixShaderContract.Tiles), row 0 = upper panel row on screen:
//   0 colour copy   1 eye distance   2 decoded normal   3 world grid
//   4 normal agreement   5 motion vectors   6 3D UAV slices   7 array slices + exposure
struct PhxTileVaryings
{
    float4 positionCS : SV_POSITION;
    float2 tileUv : TEXCOORD0;               // x along +x, y along render-target rows
    nointerpolation uint tile : TEXCOORD1;
};

PhxTileVaryings PhxBufferViewVert(uint vertexId : SV_VertexID)
{
    PhxTileVaryings o;
    uint tile = min(vertexId / 6u, PHX_TILE_COUNT - 1u);
    float col = float(tile % PHX_TILE_COLUMNS);
    float row = float(tile / PHX_TILE_COLUMNS);
    float4 panel = _PhxPanelRectNdc;
    float2 size = float2((panel.z - panel.x) / float(PHX_TILE_COLUMNS), (panel.w - panel.y) / float(PHX_TILE_ROWS));
    float2 gap = 8.0 / max(_PhxBufferInfo.xy, float2(1.0, 1.0)); // 4 px on each side
    float x0 = panel.x + col * size.x + gap.x;
    float x1 = panel.x + (col + 1.0) * size.x - gap.x;
    float y1 = panel.w - row * size.y - gap.y;
    float y0 = panel.w - (row + 1.0) * size.y + gap.y;
    static const uint kCorner[6] = { 0u, 1u, 2u, 2u, 1u, 3u };
    uint c = kCorner[vertexId % 6u];
    float x = (c & 1u) != 0u ? x1 : x0;
    float y = (c & 2u) != 0u ? y1 : y0;
    float cy = y * _PhxFlipY;
    o.positionCS = float4(x, cy, _PhxClipZ, 1.0);
    // D3D maps larger clip y to smaller render-target rows, so tileUv.y = 0 on the
    // edge with the larger clip y. Sources and destination share the row convention.
    float ca = y0 * _PhxFlipY, cb = y1 * _PhxFlipY;
    float cmax = max(ca, cb), cmin = min(ca, cb);
    o.tileUv = float2((x - x0) / (x1 - x0), (cmax - cy) / (cmax - cmin));
    o.tile = tile;
    return o;
}

float3 PhxViewVector(float3 p)
{
    return _PhxCameraPosWS.w > 0.5 ? p : p - _PhxCameraPosWS.xyz;
}

float3 PhxAbsolute(float3 p)
{
    return _PhxCameraPosWS.w > 0.5 ? p + _PhxCameraPosWS.xyz : p;
}

float3 PhxPositionAt(uint2 p, float2 extent, out bool sky)
{
    float d = PhxLoadArray1(_PhxDepth, p, PHX_MONO_SLICE);
    sky = PhxIsSky(d, _PhxBufferFlags.z);
    return PhxPositionFromPixel(float2(p) + 0.5, extent, d, _PhxInvViewProj, _PhxBufferInfo.z);
}

float3 PhxColourTile(uint2 p)
{
    float3 c = PhxLoadArray4(_PhxColorCopy, p, PHX_MONO_SLICE).rgb;
    return PhxFinite3(c) ? c / (1.0 + max(c, 0.0)) : float3(1.0, 0.0, 1.0);
}

// 4 x 4 montage of z = 0, 2, ..., 30 of the owned 3D UAV.
float3 PhxVolumeTile(float2 uv)
{
    float n = max(_PhxBufferInfo.w, 1.0);
    float2 cell = floor(uv * 4.0);
    float2 local = frac(uv * 4.0);
    uint m = uint(n) - 1u;
    uint3 v = min(uint3(uint2(local * n), uint(cell.y * 4.0 + cell.x) * 2u), uint3(m, m, m));
    return _PhxVolume.Load(int4(int3(v), 0)).rgb;
}

// Lower quarter: HDRP exposure (EV100 bar, magenta if invalid). Upper part: owned array,
// slice 0 left and slice 1 right, blue amplified so slice 1 (b = 1/16) is visibly distinct.
float3 PhxSliceExposureTile(float2 uv)
{
    float3 o;
    if (uv.y < 0.25)
    {
        float2 e = _ExposureTexture.Load(int3(0, 0, 0));
        bool valid = e.x > 0.0 && PhxFinite3(float3(e, 0.0));
        o = !valid ? float3(1.0, 0.0, 1.0) :
            uv.x < saturate((e.y + 4.0) / 20.0) ? float3(1.0, 0.6, 0.1) : float3(0.08, 0.08, 0.08);
    }
    else
    {
        float n = max(_PhxBufferFlags.w, 1.0);
        uint m = uint(n) - 1u;
        uint slice = uv.x < 0.5 ? 0u : 1u;
        float2 local = float2(frac(uv.x * 2.0), (uv.y - 0.25) / 0.75);
        uint2 q = min(uint2(local * n), uint2(m, m));
        float4 a = PhxLoadArray4(_PhxSliceTest, q, slice);
        o = float3(a.r, a.g, saturate(a.b * 8.0));
    }
    return o;
}

float3 PhxMotionTile(uint2 p)
{
    float3 o = float3(0.3, 0.0, 0.0); // unavailable
    if (_PhxBufferFlags.y > 0.5)
    {
        float4 raw = PhxLoadArray4(_PhxMotion, p, PHX_MONO_SLICE);
        o = raw.x > 1.0 ? float3(0.0, 0.0, 0.4) : float3(saturate(abs(PhxDecodeMotion(raw)) * 200.0), 0.0);
    }
    return o;
}

// Tiles 1-4: depth reconstruction and normal decoding.
float3 PhxGeometryTile(uint tile, uint2 p, float2 extent)
{
    uint2 last = uint2(extent) - 1u;
    bool sky;
    float3 pos = PhxPositionAt(p, extent, sky);
    float3 view = PhxViewVector(pos);
    float dist = length(view);
    bool haveNormal = _PhxBufferFlags.x > 0.5;
    float3 nd = haveNormal ? PhxDecodeNormalBuffer(PhxLoadArray4(_PhxNormal, p, PHX_MONO_SLICE)) : float3(0.0, 0.0, 1.0);
    bool skyX, skyY;
    float3 px = PhxPositionAt(min(p + uint2(1u, 0u), last), extent, skyX);
    float3 py = PhxPositionAt(min(p + uint2(0u, 1u), last), extent, skyY);
    float3 ng = normalize(cross(px - pos, py - pos));
    ng = dot(ng, view) > 0.0 ? -ng : ng;
    bool edge = skyX || skyY || abs(length(PhxViewVector(px)) - dist) > 0.05 * dist ||
                abs(length(PhxViewVector(py)) - dist) > 0.05 * dist;

    float g = 1.0 - saturate(log2(1.0 + dist) / 8.0); // bright near, dark at 255 m
    float3 distance = float3(g, g, g);
    float3 normal = haveNormal ? nd * 0.5 + 0.5 : float3(0.3, 0.0, 0.0);

    // World grid: ignore the axis along the face normal, it is constant across the face.
    float3 n = haveNormal ? nd : ng;
    float3 an = abs(n);
    float3 f = frac(PhxAbsolute(pos));
    float3 e = min(f, 1.0 - f);
    float lineDist = an.x >= an.y && an.x >= an.z ? min(e.y, e.z) : an.y >= an.z ? min(e.x, e.z) : min(e.x, e.y);
    float3 grid = lineDist < 0.015 + 0.0015 * dist ? float3(1.0, 1.0, 1.0) : (n * 0.5 + 0.5) * 0.35;

    // Agreement of the geometric normal from reconstructed depth with the decoded normal.
    float a = dot(ng, nd);
    float3 agree = edge ? float3(0.25, 0.25, 0.25) : !haveNormal ? ng * 0.5 + 0.5 :
                   a > 0.95 ? float3(0.0, 0.9, 0.0) : a > 0.7 ? float3(0.9, 0.9, 0.0) : float3(0.9, 0.0, 0.0);

    float3 o = tile == 1u ? distance : tile == 2u ? normal : tile == 3u ? grid : agree;
    return sky ? (tile == 1u ? float3(0.0, 0.0, 0.3) : float3(0.0, 0.0, 0.0)) : o;
}

float3 PhxTileColour(uint tile, uint2 p, float2 extent, float2 uv)
{
    float3 o;
    [branch] if (tile == 0u) o = PhxColourTile(p);
    else if (tile == 5u) o = PhxMotionTile(p);
    else if (tile == 6u) o = PhxVolumeTile(uv);
    else if (tile == 7u) o = PhxSliceExposureTile(uv);
    else o = PhxGeometryTile(tile, p, extent);
    return o;
}

float4 PhxBufferViewFrag(PhxTileVaryings i) : SV_Target0
{
    float2 extent = max(_PhxBufferInfo.xy, float2(1.0, 1.0));
    uint2 p = min(uint2(i.tileUv * extent), uint2(extent) - 1u);
    // Blend Off and ColorMask RGB: destination alpha is preserved.
    return float4(PhxTileColour(i.tile, p, extent, i.tileUv), 1.0);
}

// ---- Pass 4: T3 GI composite, fullscreen triangle, 3 vertices ---------------------
// Adds one diffuse bounce: receiver albedo (block palette) x cone-traced irradiance
// (_PhxGiTrace, half resolution, de-exposed) x current exposure. Blend One One with
// ColorMask RGB. It never reads the camera colour it draws into. Inputs reused from the
// buffer view: _PhxDepth, _PhxNormal, _PhxInvViewProj, _PhxBufferInfo, _PhxBufferFlags,
// _PhxCameraPosWS, _ExposureTexture.
// ---- Pass 5 (0.6.5): the same programs with Blend Off for the development views
// (_PhxGiView.w = 1 indirect lighting only, 2 final GI contribution). Classification and
// weights come from PhxGiCompositeEval (PhoenixCommon.hlsl), shared with PhxGiCompare.
Texture2D<float4>        _PhxGiTrace;      // owned RGBA16F: rgb = irradiance / pi-free, a = valid
StructuredBuffer<uint>   _PhxGiTypes;      // window block types, two ushort per uint
StructuredBuffer<float4> _PhxGiPaletteRO;  // 3 per cube type: rgb albedo, a flags
float4 _PhxGiOrigin;   // xyz Unity world position of window cell 0, w = cell size
float4 _PhxGiWrap;     // xyz toroidal wrap (unused here), w = window size N
float4 _PhxGiExtent;   // xy trace extent, z trace divisor, w palette entries
float4 _PhxGiView;     // x fade start m, y fade end m, z intensity, w view mode (0 normal, 1 indirect, 2 contribution, 3 direct, 4 albedo, 5 smoothness)
// 0.3.8: HDRP GBuffer0 (receiver albedo in deferred mode), per-texel sun factor, suppressed sun share.
Texture2DArray<float4>   _PhxGiBase;       // sssBuffer = GBuffer0, R8G8B8A8_SRGB, slice 0
Texture2D<float>         _PhxGiSunTrace;   // owned R16F: sun factor per trace texel
float4 _PhxGiSun;      // rgb sun colour (lux) x fraction suppressed by the native renderer, w unused
float4 _PhxGiAlbedoMode; // x: 0 palette, 1 GBuffer0

PhxVaryings PhxGiCompositeVert(uint vertexId : SV_VertexID)
{
    PhxVaryings o;
    o.positionCS = PhxFullscreenTriangleVertex(vertexId, _PhxClipZ);
    o.color = float4(0.0, 0.0, 0.0, 0.0);
    return o;
}

float4 PhxGiCompositeFrag(PhxVaryings i) : SV_Target0
{
    float2 extent = max(_PhxBufferInfo.xy, float2(1.0, 1.0));
    uint2 p = min(uint2(i.positionCS.xy), uint2(extent) - 1u);
    PhxGiCompositeIn c;
    c.invViewProj = _PhxInvViewProj;
    c.extent = extent;
    c.ySign = _PhxBufferInfo.z;
    c.reversedZ = _PhxBufferFlags.z;
    c.camera = _PhxCameraPosWS;
    c.origin = _PhxGiOrigin;
    c.n = uint(_PhxGiWrap.w);
    c.traceExtent = uint2(_PhxGiExtent.xy);
    c.divisor = uint(_PhxGiExtent.z);
    c.entries = uint(_PhxGiExtent.w);
    c.fade = _PhxGiView.xy;
    c.albedoMode = uint(_PhxGiAlbedoMode.x + 0.5);
    c.sunMissing = _PhxGiSun.rgb;
    PhxGiCompositeOut r = PhxGiCompositeEval(p, c, _PhxDepth, _PhxNormal, _PhxGiTrace, _PhxGiTypes, _PhxGiPaletteRO, _PhxGiBase, _PhxGiSunTrace);
    float exposure = _ExposureTexture.Load(int3(0, 0, 0)).x;
    uint mode = uint(clamp(_PhxGiView.w, 0.0, 5.0) + 0.5); // 0.3.12: 5 surface smoothness
    // Pass 4 (One One): adds; pass 5 (Blend Off): replaces. Alpha is masked off in both.
    return float4(PhxGiCompositeColour(r, mode, exposure, _PhxGiView.z), 0.0);
}

#endif // PHOENIX_MARKER_INCLUDED
