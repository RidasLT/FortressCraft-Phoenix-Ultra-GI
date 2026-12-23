// Phoenix Ultra GI shared HLSL. Contract 0.6.5-t3.
//
// Deliberately self-contained. It includes nothing from Unity, HDRP or Core and
// never reads HDRP's _ShaderVariablesGlobal constant buffer. The C# side passes
// every value explicitly. This avoids layout drift between HDRP versions and
// lets the same file compile offline with fxc/dxc.
//
// Resource conventions (installed HDRP 6000.2.7f2, D3D11/D3D12/Vulkan/Metal):
// - HDRP camera targets (color, depth, normal, motion vectors) are Texture2DArray
//   with TextureXR.slices = 1 for mono rendering. Address slice explicitly.
// - Owned GI intermediates use one convention per resource. The C# contract
//   records it. Never sample and render to the same attachment.
// - Depth is reversed Z on D3D: 1 = near plane, 0 = far plane / sky.

#ifndef PHOENIX_COMMON_INCLUDED
#define PHOENIX_COMMON_INCLUDED

#define PHX_MONO_SLICE 0u

// ---------------------------------------------------------------------------
// Texture2DArray access by integer pixel coordinates (no RTHandle UV scaling).
// ---------------------------------------------------------------------------
float4 PhxLoadArray4(Texture2DArray<float4> tex, uint2 pixel, uint slice)
{
    return tex.Load(int4(int2(pixel), int(slice), 0));
}

float PhxLoadArray1(Texture2DArray<float> tex, uint2 pixel, uint slice)
{
    return tex.Load(int4(int2(pixel), int(slice), 0));
}

bool PhxInside(uint2 pixel, uint2 extent)
{
    return pixel.x < extent.x && pixel.y < extent.y;
}

// ---------------------------------------------------------------------------
// Explicit clip-space geometry. No model, view or projection matrix is used.
// rectNdc = (xMin, yMin, xMax, yMax) in normalized device coordinates.
// flipY = +1 or -1, chosen by the caller after orientation is measured live.
// ---------------------------------------------------------------------------
float4 PhxQuadVertex(uint corner, float4 rectNdc, float flipY, float clipZ)
{
    // Two triangles: (0,1,2) and (2,1,3) over corners
    // 0 = (min,min), 1 = (max,min), 2 = (min,max), 3 = (max,max).
    static const uint kCorner[6] = { 0u, 1u, 2u, 2u, 1u, 3u };
    uint c = kCorner[corner % 6u];
    float x = (c & 1u) != 0u ? rectNdc.z : rectNdc.x;
    float y = (c & 2u) != 0u ? rectNdc.w : rectNdc.y;
    return float4(x, y * flipY, clipZ, 1.0);
}

// Marker with an orientation indicator, 12 vertices, 4 non-overlapping triangles.
// The square rectNdc is split into a pentagon (vertices 0..8, fan from the
// (min,min) corner) and a right triangle in the (max,max) corner (9..11) with
// legs legNdc.xy. No two triangles overlap, so the result never depends on
// primitive ordering. Shared edges use identical vertex values, so the
// rasterizer's fill rule leaves no gap and no double coverage.
//   A = (min,min)  B = (max,min)  C = (max, max-legY)
//   D = (max-legX, max)  E = (min,max)  F = (max,max)
//   triangles: ABC ACD ADE | DCF (indicator)
// Returns xy in NDC before flipY; z = 1 for indicator vertices, else 0.
float3 PhxMarkerVertexNdc(uint vertexId, float4 rectNdc, float2 legNdc)
{
    static const uint kIndex[12] = { 0u, 1u, 2u, 0u, 2u, 3u, 0u, 3u, 4u, 3u, 2u, 5u };
    uint k = kIndex[vertexId % 12u];
    float2 p = rectNdc.xy;                                                    // A
    p = (k == 1u) ? float2(rectNdc.z, rectNdc.y) : p;                          // B
    p = (k == 2u) ? float2(rectNdc.z, rectNdc.w - legNdc.y) : p;               // C
    p = (k == 3u) ? float2(rectNdc.z - legNdc.x, rectNdc.w) : p;               // D
    p = (k == 4u) ? float2(rectNdc.x, rectNdc.w) : p;                          // E
    p = (k == 5u) ? rectNdc.zw : p;                                            // F
    return float3(p, (vertexId % 12u) >= 9u ? 1.0 : 0.0);
}

// One oversized triangle covering the whole viewport, positions in clip space.
float4 PhxFullscreenTriangleVertex(uint vertexId, float clipZ)
{
    float2 p = float2(float((vertexId << 1) & 2u), float(vertexId & 2u));
    return float4(p * 2.0 - 1.0, clipZ, 1.0);
}

// ---------------------------------------------------------------------------
// Depth helpers with explicit parameters (future GI, not used by the marker).
// zBufferParams follows Unity's _ZBufferParams definition for reversed Z:
//   x = -1 + far/near, y = 1, z = x / far, w = 1 / far.
// The C# side computes it from hdCamera.camera.nearClipPlane/farClipPlane.
// ---------------------------------------------------------------------------
float PhxLinearEyeDepth(float deviceDepth, float4 zBufferParams)
{
    return 1.0 / (zBufferParams.z * deviceDepth + zBufferParams.w);
}

bool PhxIsFarPlane(float deviceDepth)
{
    return deviceDepth <= 0.0; // reversed Z: far plane / sky stays at 0
}

// ---------------------------------------------------------------------------
// T2 camera buffer decoding (HDRP 17.2.0 conventions, verified by source inspection of
// the 01f8b51ba9fc / 67f868dbad82 packages; reimplemented here, not copied).
// ---------------------------------------------------------------------------
#define PHX_TILE_COLUMNS 4u
#define PHX_TILE_ROWS    2u
#define PHX_TILE_COUNT   8u

// Normal buffer: R8G8B8A8_UNorm. RGB holds two 12-bit octahedral coordinates
// (8 low bits in R and G, 4 high bits each in B), A holds perceptual roughness.
float2 PhxUnpack12x2(float3 rgb)
{
    uint3 i = (uint3)(rgb * 255.5);
    uint2 v = i.xy | uint2((i.z & 15u) << 8, (i.z >> 4) << 8);
    return float2(v) / 4095.0;
}

// Octahedral decode of f in [-1, 1]^2. Avoids abs() on purpose (Unity reports
// miscompilations of the abs form, UUM-62216 / UUM-70600).
float3 PhxOctDecode(float2 f)
{
    float ax = f.x < 0.0 ? -f.x : f.x;
    float ay = f.y < 0.0 ? -f.y : f.y;
    float3 n = float3(f.x, f.y, 1.0 - ax - ay);
    float t = max(-n.z, 0.0);
    n.x += n.x >= 0.0 ? -t : t;
    n.y += n.y >= 0.0 ? -t : t;
    return normalize(n);
}

float3 PhxDecodeNormalBuffer(float4 raw)
{
    return PhxOctDecode(PhxUnpack12x2(raw.rgb) * 2.0 - 1.0);
}

// Motion vectors: R16G16_SFloat, NDC-space delta. x > 1 marks "no motion vectors".
float2 PhxDecodeMotion(float4 raw)
{
    return raw.x > 1.0 ? float2(0.0, 0.0) : raw.xy;
}

bool PhxIsSky(float deviceDepth, float reversedZ)
{
    return reversedZ > 0.5 ? deviceDepth <= 0.0 : deviceDepth >= 1.0;
}

// Position from a render-target pixel centre and device depth. invViewProj is
// HDCamera.mainViewConstants.invViewProjMatrix: inverse of GPU projection (jittered,
// render-into-texture flip) times the camera-relative view when camera-relative
// rendering is on. ndcYSign follows HDRP's ComputeClipSpacePosition: -1 when
// SystemInfo.graphicsUVStartsAtTop (D3D, Vulkan), +1 otherwise.
float3 PhxPositionFromPixel(float2 pixelCentre, float2 extent, float deviceDepth, float4x4 invViewProj, float ndcYSign)
{
    float2 uv = pixelCentre / extent;
    float4 ndc = float4(uv.x * 2.0 - 1.0, (uv.y * 2.0 - 1.0) * ndcYSign, deviceDepth, 1.0);
    float4 h = mul(invViewProj, ndc);
    return h.xyz / h.w;
}

float PhxLuma(float3 c)
{
    return dot(c, float3(0.2126, 0.7152, 0.0722));
}

bool PhxFinite3(float3 v)
{
    uint3 b = asuint(v) & 0x7F800000u;
    return all(b != 0x7F800000u);
}

// Exposure is read from HDRP's 1x1 R32G32_SFloat exposure texture, bound explicitly
// by C# (HDCamera history Exposure or the pipeline global). x = multiplier.
float PhxExposureMultiplier(Texture2D<float2> exposureTex, float useExposure)
{
    return useExposure > 0.5 ? exposureTex.Load(int3(0, 0, 0)).x : 1.0;
}

// ---- T3 GI: terrain block faces --------------------------------------------
// Phoenix terrain is made of axis-aligned 1 m cubes. A pixel belongs to a block face
// only if its (possibly normal-mapped) normal is dominated by one axis and its window
// cell coordinate lies on a cell boundary along that axis. face is the geometric face
// normal. Machines, entities and other meshes fail one of the two tests in most pixels
// and receive / inject nothing.
// Cave034: PhxGiFaceOffset / PhxGiSnapFace are kept for diagnostics and the legacy cone path only;
// every GI stage now classifies with PhxGiClassifyFace (below).
// Dominant axis of n as a signed unit face, the normal's dominant component, and the distance of
// the cell coordinate along that axis from the nearest cell boundary (0 on a block face, 0.5 at
// a cell centre). Split out so the GPU stage counters can tell an axis failure from an offset one.
float PhxGiFaceOffset(float3 cell, float3 n, out float3 face, out float dominant)
{
    float3 a = abs(n);
    float coord;
    if (a.x >= a.y && a.x >= a.z) { face = float3(n.x >= 0.0 ? 1.0 : -1.0, 0.0, 0.0); coord = cell.x; }
    else if (a.y >= a.z)          { face = float3(0.0, n.y >= 0.0 ? 1.0 : -1.0, 0.0); coord = cell.y; }
    else                          { face = float3(0.0, 0.0, n.z >= 0.0 ? 1.0 : -1.0); coord = cell.z; }
    dominant = max(a.x, max(a.y, a.z));
    return abs(coord - round(coord));
}

bool PhxGiSnapFace(float3 cell, float3 n, out float3 face)
{
    float dominant;
    float offset = PhxGiFaceOffset(cell, n, face, dominant);
    return dominant > 0.7 && offset < 0.05;
}

// Palette face for a block face normal: 0 top, 1 side, 2 bottom.
uint PhxGiPaletteFace(float3 face) { return face.y > 0.5 ? 0u : (face.y < -0.5 ? 2u : 1u); }

// ---- 0.6.5 GI composite evaluation, shared by the composite fragment (PhoenixMarker.hlsl) and the
// PhxGiCompare measurement kernel (PhoenixGI.hlsl) so both classify and weight every pixel with the
// same code. Resources are passed explicitly (each caller binds its own names).
// Classification of a camera pixel (PhoenixShaderContract.GiCmpReasons order, 1-based):
#define PHX_GIC_SKY 1u
#define PHX_GIC_NO_FACE 2u
#define PHX_GIC_OUTSIDE 3u
#define PHX_GIC_NOT_RECEIVER 4u
#define PHX_GIC_NO_TRACE 5u
#define PHX_GIC_ACCEPTED 6u

// 0.3.8 storage scale (PhoenixShaderContract.GiStoreScale): face caches and the trace hold
// irradiance x PHX_GI_STORE_SCALE so that the native sun (up to ~1.28e6 lux) fits RGB9E5 / FP16.
#define PHX_GI_STORE_SCALE 0.0078125
#define PHX_GI_LOAD_SCALE 128.0
#define PHX_GI_PI_C 3.14159265

struct PhxGiCompositeIn
{
    float4x4 invViewProj;  // HDCamera.mainViewConstants.invViewProjMatrix
    float2 extent;         // actual camera size px
    float ySign;           // ndcYSign
    float reversedZ;       // > 0.5 reversed Z
    float4 camera;         // xyz camera world position, w = 1 if camera-relative rendering
    float4 origin;         // xyz Unity world position of window cell 0, w = cell size
    uint n;                // window size N
    uint2 traceExtent;     // half-resolution trace extent
    uint divisor;          // trace divisor code (0.3.10, PhxGiRatio)
    uint entries;          // palette entries (types * 3)
    float2 fade;           // fade start, end (m)
    uint albedoMode;       // 0.3.8: 0 palette, 1 HDRP GBuffer0 diffuse colour (deferred, verified per pixel)
    float3 sunMissing;     // 0.3.8: sun colour (lux, x lightDimmer) x the fraction the native renderer suppressed
};

// 0.3.10 GI resolution. The trace divisor travels as one uint code: num = code & 0xFFFF, den = code >> 16
// (0 read as 1, so the 0.3.9 value 2 still means 2/1). Trace texel q represents full-res pixel
// floor(q x num / den): 2 = half (50 %), 0x30004 = 4/3 (75 %), 0x10001 = 1/1 (full, 100 %).
uint2 PhxGiRatio(uint code) { return uint2(max(code & 0xFFFFu, 1u), max(code >> 16, 1u)); }
uint2 PhxGiTracePixel(uint2 q, uint code) { uint2 r = PhxGiRatio(code); return (q * r.x) / r.y; }

struct PhxGiCompositeOut
{
    uint reason;           // PHX_GIC_*
    float3 albedo;         // receiver palette albedo (linear)
    float3 irradiance;     // bilateral upsampled trace (de-exposed cosine-weighted radiance)
    float fade;            // distance fade factor
    float3 palette;        // 0.3.8: palette albedo of the receiving face
    float3 base;           // 0.3.8: HDRP GBuffer0 rgb at the pixel (0 when not read)
    uint baseValid;        // 0.3.8: 1 if GBuffer0 was read and is a finite reflectance in [0, 1]
    float sunFactor;       // 0.3.8: upsampled sun factor (cos x voxel sky visibility x depth rule), 0..1
    float3 sunIrradiance;  // 0.3.8: sunMissing x sunFactor / pi (cosine-weighted radiance units, like irradiance)
    float smoothness;      // 0.3.12: 1 - HDRP perceptual roughness of the pixel (normal buffer alpha, NormalBuffer.hlsl)
};

uint PhxGiTypeAtLinear(StructuredBuffer<uint> types, int3 w, uint n)
{
    uint i = uint(w.x) + n * (uint(w.y) + n * uint(w.z));
    uint pair = types[i >> 1];
    return (i & 1u) != 0u ? (pair >> 16) : (pair & 0xFFFFu);
}

// ---- Cave034: geometric block-face classification validated by occupancy ----------------------
// One function shared by injection, trace and composite (and so by PhxGiCompare), so a pixel is a
// block face in all stages or in none. The normal buffer no longer decides the axis (0.6.5 required a
// dominant component > 0.7, which rejected normal-mapped terrain). Instead every axis on which the
// reconstructed position lies on a cell boundary is a candidate; its sign is the side facing the
// camera (a visible surface always faces it); the candidate is accepted only if the block data has an
// occluder behind the boundary and a non-occluder in front of it. The normal buffer only breaks ties
// at edges and corners and rejects surfaces whose shading normal points away from the face
// (cos < PHX_GI_FACE_MIN_COS: meshes that merely touch a cell boundary).
#define PHX_GI_FACE_TOL_MIN 0.03   // cells, boundary tolerance near the camera
#define PHX_GI_FACE_TOL_SLOPE 0.0015 // per cell of distance (depth reconstruction error grows with range)
#define PHX_GI_FACE_TOL_MAX 0.12
#define PHX_GI_FACE_MIN_COS 0.2

struct PhxGiFaceHit
{
    float3 face;  // geometric unit face normal, pointing from the solid cell into the shell cell
    int3 solid;   // occluder cell owning the face (window cell)
    int3 shell;   // non-occluder cell in front of the face (window cell)
    uint bits;    // 1 boundary candidate facing the camera, 2 candidate outside the window, 4 validated
};

bool PhxGiOccluderAt(StructuredBuffer<uint> types, StructuredBuffer<float4> palette, int3 w, uint n, uint entries)
{
    uint e = PhxGiTypeAtLinear(types, w, n) * 3u;
    if (e + 2u >= entries) return false; // explicit branch: HLSL && does not short-circuit
    return (uint(palette[e].a + 0.5) & 1u) != 0u;
}

bool PhxGiCellInside(int3 w, uint n) { return all(w >= 0) && all(w < int(n)); }

// cell: window cell coordinate of the pixel; n: decoded normal buffer; view: pixel world position minus
// camera world position; distCells: |view| in cells.
bool PhxGiClassifyFace(float3 cell, float3 n, float3 view, float distCells, StructuredBuffer<uint> types,
    StructuredBuffer<float4> palette, uint size, uint entries, out PhxGiFaceHit h)
{
    h.face = float3(0.0, 0.0, 0.0);
    h.solid = int3(0, 0, 0);
    h.shell = int3(0, 0, 0);
    h.bits = 0u;
    float tol = clamp(PHX_GI_FACE_TOL_MIN + PHX_GI_FACE_TOL_SLOPE * distCells, PHX_GI_FACE_TOL_MIN, PHX_GI_FACE_TOL_MAX);
    float3 fl = floor(cell);
    float3 rc = round(cell);
    float3 off = abs(cell - rc);
    int3 base = int3(fl);
    float best = 1e30;
    [unroll] for (uint a = 0u; a < 3u; a++)
    {
        float v = a == 0u ? view.x : (a == 1u ? view.y : view.z);
        float offA = a == 0u ? off.x : (a == 1u ? off.y : off.z);
        float bA = a == 0u ? rc.x : (a == 1u ? rc.y : rc.z);
        float s = v > 0.0 ? -1.0 : 1.0;
        float3 face = float3(a == 0u ? s : 0.0, a == 1u ? s : 0.0, a == 2u ? s : 0.0);
        float cosn = dot(n, face);
        if (offA >= tol || abs(v) < 1e-6 || cosn < PHX_GI_FACE_MIN_COS) continue;
        h.bits |= 1u;
        int ib = int(bA);
        int3 axis = int3(a == 0u ? 1 : 0, a == 1u ? 1 : 0, a == 2u ? 1 : 0);
        int3 solid0 = base * (1 - axis) + axis * (s > 0.0 ? ib - 1 : ib);
        int3 shell0 = base * (1 - axis) + axis * (s > 0.0 ? ib : ib - 1);
        // At an edge the position may sit within tolerance of a second boundary, where floor() can
        // fall on either side. Alternative 1 moves the nearest such other axis to its other side.
        float3 offO = off + float3(axis) * 2.0; // exclude the face axis
        int3 alt = int3(0, 0, 0);
        if (offO.x <= offO.y && offO.x <= offO.z && offO.x < tol) alt = int3(1, 0, 0);
        else if (offO.y <= offO.z && offO.y < tol) alt = int3(0, 1, 0);
        else if (offO.z < tol) alt = int3(0, 0, 1);
        // floor equals the boundary (point above it) -> other side is below, else above.
        int3 altShift = int3(fl.x >= rc.x ? -1 : 1, fl.y >= rc.y ? -1 : 1, fl.z >= rc.z ? -1 : 1) * alt;
        [unroll] for (uint k = 0u; k < 2u; k++)
        {
            if (k == 1u && all(alt == 0)) continue;
            int3 solid = solid0 + (k == 1u ? altShift : int3(0, 0, 0));
            int3 shell = shell0 + (k == 1u ? altShift : int3(0, 0, 0));
            if (!PhxGiCellInside(solid, size) || !PhxGiCellInside(shell, size)) { h.bits |= 2u; continue; }
            if (!PhxGiOccluderAt(types, palette, solid, size, entries) || PhxGiOccluderAt(types, palette, shell, size, entries)) continue;
            float score = offA / tol + 2.0 * (1.0 - cosn) + (k == 1u ? 0.25 : 0.0);
            if (score < best)
            {
                best = score;
                h.face = face;
                h.solid = solid;
                h.shell = shell;
                h.bits |= 4u;
            }
        }
    }
    return (h.bits & 4u) != 0u;
}

// Exact integers in FP16. Preserve the axis and orientation even with a steep normal map.
float PhxGiFaceCode(float3 face) { return 4.0 + dot(face,float3(1.0,2.0,3.0)); }

// Early-exit body of PhxGiCompositeEval (void with inout result: FXC X4000 false positive otherwise).
void PhxGiCompositeEvalCore(uint2 p, PhxGiCompositeIn c, Texture2DArray<float> depthTex, Texture2DArray<float4> normalTex,
    Texture2D<float4> traceTex, StructuredBuffer<uint> types, StructuredBuffer<float4> palette,
    Texture2DArray<float4> baseTex, Texture2D<float> sunTex, inout PhxGiCompositeOut r)
{
    float d = PhxLoadArray1(depthTex, p, PHX_MONO_SLICE);
    if (PhxIsSky(d, c.reversedZ)) return;
    float3 pos = PhxPositionFromPixel(float2(p) + 0.5, c.extent, d, c.invViewProj, c.ySign);
    float3 world = c.camera.w > 0.5 ? pos + c.camera.xyz : pos;
    float3 view = c.camera.w > 0.5 ? pos : pos - c.camera.xyz;
    float4 normalRaw = PhxLoadArray4(normalTex, p, PHX_MONO_SLICE);
    float3 n = PhxDecodeNormalBuffer(normalRaw);
    r.smoothness = saturate(1.0 - normalRaw.a); // 0.3.12: any non-sky pixel, block face or not
    float cellSize = max(c.origin.w, 1e-3);
    float3 cell = (world - c.origin.xyz) / cellSize;
    // Cave034: the same occupancy-validated classification as injection and trace.
    PhxGiFaceHit fh;
    bool onFace = PhxGiClassifyFace(cell, n, view, length(view) / cellSize, types, palette, c.n, c.entries, fh);
    if (!onFace)
    {
        r.reason = (fh.bits & 2u) != 0u ? PHX_GIC_OUTSIDE : PHX_GIC_NO_FACE;
        return;
    }
    float3 face = fh.face;
    int3 solid = fh.solid;
    uint entry = PhxGiTypeAtLinear(types, solid, c.n) * 3u + PhxGiPaletteFace(face);
    r.reason = PHX_GIC_NOT_RECEIVER;
    if (entry >= c.entries) return;
    float4 albedo = palette[entry];
    if ((uint(albedo.a + 0.5) & 2u) == 0u) return; // not a receiver
    r.palette = albedo.rgb;
    r.albedo = albedo.rgb;
    // 0.3.8 receiver albedo: in deferred mode HDRP's GBuffer0 rgb is the diffuse colour its own lighting
    // multiplies (Lit.hlsl EncodeIntoGBuffer, standard feature: baseColor x (1 - metallic), sRGB RT,
    // decoded to linear on load). It includes the terrain textures, vertex paint and material multipliers
    // that the atlas-tile mean of the palette cannot see. Used only when C# verified deferred rendering.
    if (c.albedoMode == 1u)
    {
        float3 b = baseTex.Load(int4(int2(p), int(PHX_MONO_SLICE), 0)).rgb;
        if (PhxFinite3(b) && all(b >= 0.0) && all(b <= 1.0001))
        {
            r.base = saturate(b);
            r.baseValid = 1u;
            r.albedo = r.base;
        }
    }

    // Joint bilateral upsample: trace texel q represents full-res pixel PhxGiTracePixel(q) = floor(q x num / den).
    // 0.3.10: the divisor num / den is exact (2/1 half, 4/3 three quarters, 1/1 full resolution); for 2/1 the
    // texel positions, offsets and weights are bit-identical to 0.3.9.
    uint2 rr = PhxGiRatio(c.divisor);
    float div = float(rr.x) / float(rr.y);
    uint2 tExtent = max(c.traceExtent, uint2(1u, 1u));
    uint2 q0 = min((p * rr.y) / rr.x, tExtent - 1u);
    // Symmetric reconstruction of the irradiance field only. A texel at an even pixel
    // used to receive almost the entire weight, exposing the ray pattern at half resolution.
    float3 sum = 0.0;
    float wsum = 0.0;
    float ssum = 0.0;
    float code = PhxGiFaceCode(face);
    // Pass 0: texels within 0.25 cells of the pixel (screen-space Gaussian). Pass 1 (0.3.9), only if pass 0
    // found none: at grazing view angles neighbouring texels lie further apart than 0.25 cells and the pixel
    // got no GI at all (dotted lines along walls seen edge-on). Same face code, same plane, laterally closer
    // than 0.9 cells (less than one block, so a 1-block wall still separates two coplanar floors).
    [loop] for (uint stage = 0u; stage < 2u; stage++)
    {
        if (stage == 1u && wsum >= 1e-4) break;
        [loop] for (uint k = 0u; k < 16u; k++)
        {
            int2 o = int2(k & 3u, k >> 2) - 1;
            int2 q = int2(q0) + o;
            if (any(q < 0) || any(q >= int2(tExtent))) continue;
            float4 t = traceTex.Load(int3(q,0));
            if (t.a != code || !PhxFinite3(t.rgb)) continue;
            uint2 qp = min(PhxGiTracePixel(uint2(q), c.divisor), uint2(c.extent)-1u);
            float qd = PhxLoadArray1(depthTex,qp,PHX_MONO_SLICE);
            if (PhxIsSky(qd,c.reversedZ)) continue;
            float3 qpos = PhxPositionFromPixel(float2(qp)+0.5,c.extent,qd,c.invViewProj,c.ySign);
            float3 diff = (qpos-pos)/cellSize;
            // Do not filter across depth discontinuities or from the far side of a block.
            if (abs(dot(diff,face)) > 0.045 || dot(diff,diff) > (stage == 0u ? 0.0625 : 0.81)) continue;
            float2 ds = (float2(PhxGiTracePixel(uint2(q), c.divisor)) - float2(p)) / div; // texel units
            if (stage == 0u && any(abs(ds)>1.5)) continue;
            float w = stage == 0u ? exp2(-0.85*dot(ds,ds)) : exp2(-4.0*dot(diff,diff));
            sum += t.rgb * w;
            ssum += sunTex.Load(int3(q, 0)) * w;
            wsum += w;
        }
    }
    r.reason = PHX_GIC_NO_TRACE;
    if (wsum < 1e-4) return;
    r.reason = PHX_GIC_ACCEPTED;
    r.irradiance = sum / wsum * PHX_GI_LOAD_SCALE;
    r.sunFactor = saturate(ssum / wsum);
    r.sunIrradiance = max(c.sunMissing, 0.0) * (r.sunFactor / PHX_GI_PI_C);
    r.fade = 1.0 - smoothstep(c.fade.x, c.fade.y, length(view));
    return;
}

PhxGiCompositeOut PhxGiCompositeEval(uint2 p, PhxGiCompositeIn c, Texture2DArray<float> depthTex, Texture2DArray<float4> normalTex,
    Texture2D<float4> traceTex, StructuredBuffer<uint> types, StructuredBuffer<float4> palette,
    Texture2DArray<float4> baseTex, Texture2D<float> sunTex)
{
    PhxGiCompositeOut r;
    r.reason = PHX_GIC_SKY;
    r.albedo = float3(0.0, 0.0, 0.0);
    r.irradiance = float3(0.0, 0.0, 0.0);
    r.fade = 0.0;
    r.palette = float3(0.0, 0.0, 0.0);
    r.base = float3(0.0, 0.0, 0.0);
    r.baseValid = 0u;
    r.sunFactor = 0.0;
    r.sunIrradiance = float3(0.0, 0.0, 0.0);
    r.smoothness = 0.0;
    PhxGiCompositeEvalCore(p, c, depthTex, normalTex, traceTex, types, palette, baseTex, sunTex, r);
    return r;
}

// Colour written by the GI programs for a classified pixel, before blending, in pre-exposed units.
// mode 0: additive contribution (pass 4, One One):
//         albedo x (irradiance x intensity + sunIrradiance x min(intensity, 1)) x exposure x fade.
//         sunIrradiance is the part of the game's own sun that the native renderer switched off (player in a
//         room, underground depth rule), on faces whose voxel ray reaches the sky: never above the native
//         sun, never amplified by the diagnostic gain.
// mode 1: incident indirect irradiance / pi x exposure x intensity x fade (pass 5, replaces colour).
// mode 2: identical to the Normal additive term, black for rejected pixels.
// mode 3: incident direct irradiance / pi of the GI light model (C# binds E_d as the trace source).
// mode 4: receiver albedo (linear reflectance, no exposure).
// mode 5 (0.3.12): surface smoothness 1 - perceptual roughness of every non-sky pixel (grey, no exposure): where
//         HDRP's own specular highlights can be sharp. Read only from the normal buffer; GI plays no part.
float3 PhxGiCompositeColour(PhxGiCompositeOut r, uint mode, float exposure, float intensity)
{
    float3 o = float3(0.0, 0.0, 0.0);
    if (mode == 5u)
    {
        if (r.reason != PHX_GIC_SKY) o = r.smoothness.xxx;
    }
    else if (r.reason == PHX_GIC_ACCEPTED)
    {
        if (mode == 1u || mode == 3u) o = r.irradiance * (exposure * intensity * r.fade);
        else if (mode == 4u) o = r.albedo;
        else o = r.albedo * (r.irradiance * intensity + r.sunIrradiance * min(intensity, 1.0)) * (exposure * r.fade);
    }
    return PhxFinite3(o) ? max(o, 0.0) : float3(0.0, 0.0, 0.0);
}

#endif // PHOENIX_COMMON_INCLUDED

