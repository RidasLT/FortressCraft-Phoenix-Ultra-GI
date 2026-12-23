// Phoenix Ultra GI 0.3.13 offline GPU harness (D3D11, hardware adapter).
// Executes the FXC-compiled PhxGiClear / PhxGiDirect / PhxGiGather kernels of PhoenixCapability.compute
// on a scene written by GiReference (GpuHarness.cs documents the file formats). Every resource the
// kernels declare is bound by name through D3DReflect; an unknown binding is an error, so a contract
// change cannot be silently ignored. Constant buffer offsets are also taken from reflection.
// 0.3.9 screen stage (scene magic PGI3): after the transport frames, for each requested (view mode,
// intensity) run the production PhxGiTrace kernel, the production composite programs of
// PhoenixMarker.hlsl (PhxGiCompositeVert / PhxGiCompositeFrag, FXC DXBC from the same directory,
// drawn with the blend state of pass 4 (One One) or pass 5 (Off), ColorMask RGB) and the production
// PhxGiCompare kernel (ROI and FULL), on a CPU-made camera G-buffer, and read everything back.
// 0.3.12 scene magic PGI5: GI Stability alpha, GI Softness sigma (PhxGiSmooth, timed, E_s read back and bound
// to the trace like Gi.cs does), an optional light set switch at a given frame and per-frame E_i probes.
// 0.3.13: PhxGiSmooth runs every frame after the gather whenever Softness or Stability is on (GI Stability is
// its temporal display mean now), timed per frame; the probes read the displayed field.
// Usage: GpuHarness <dxbcDir> <scene> <result>
#define NOMINMAX
#define _CRT_SECURE_NO_WARNINGS
#include <d3d11.h>
#include <d3dcompiler.h>
#include <dxgi.h>
#include <DirectXPackedVector.h>
#include <cstdio>
#include <cstdint>
#include <cstring>
#include <string>
#include <vector>
#include <map>
#include <algorithm>
#pragma comment(lib, "d3d11.lib")
#pragma comment(lib, "d3dcompiler.lib")
#pragma comment(lib, "dxgi.lib")
#pragma comment(lib, "dxguid.lib")

#define CHECK(x) do { HRESULT hr_ = (x); if (FAILED(hr_)) { fprintf(stderr, "%s failed 0x%08X (line %d)\n", #x, (unsigned)hr_, __LINE__); exit(2); } } while (0)

static ID3D11Device* dev;
static ID3D11DeviceContext* ctx;
static const UINT StatWords = 32; // >= PhoenixShaderContract.GiStatCount

static std::vector<uint8_t> ReadFile(const std::string& p)
{
    FILE* f = fopen(p.c_str(), "rb");
    if (!f) { fprintf(stderr, "cannot open %s\n", p.c_str()); exit(2); }
    fseek(f, 0, SEEK_END); long n = ftell(f); fseek(f, 0, SEEK_SET);
    std::vector<uint8_t> b(n);
    if (fread(b.data(), 1, n, f) != (size_t)n) { fprintf(stderr, "short read %s\n", p.c_str()); exit(2); }
    fclose(f);
    return b;
}

// A bindable resource: buffer or texture, with its views.
struct Buf { ID3D11Buffer* b = nullptr; ID3D11Texture2D* t = nullptr; ID3D11ShaderResourceView* srv = nullptr; ID3D11UnorderedAccessView* uav = nullptr; UINT bytes = 0; };

static Buf Structured(UINT count, UINT stride, const void* init, bool uav)
{
    Buf r; r.bytes = count * stride;
    D3D11_BUFFER_DESC d = {};
    d.ByteWidth = r.bytes; d.Usage = D3D11_USAGE_DEFAULT; d.StructureByteStride = stride;
    d.MiscFlags = D3D11_RESOURCE_MISC_BUFFER_STRUCTURED;
    d.BindFlags = D3D11_BIND_SHADER_RESOURCE | (uav ? D3D11_BIND_UNORDERED_ACCESS : 0);
    D3D11_SUBRESOURCE_DATA s = { init };
    CHECK(dev->CreateBuffer(&d, init ? &s : nullptr, &r.b));
    CHECK(dev->CreateShaderResourceView(r.b, nullptr, &r.srv));
    if (uav) CHECK(dev->CreateUnorderedAccessView(r.b, nullptr, &r.uav));
    return r;
}

static Buf Raw(UINT words)
{
    Buf r; r.bytes = words * 4;
    D3D11_BUFFER_DESC d = {};
    d.ByteWidth = r.bytes; d.Usage = D3D11_USAGE_DEFAULT;
    d.MiscFlags = D3D11_RESOURCE_MISC_BUFFER_ALLOW_RAW_VIEWS; d.BindFlags = D3D11_BIND_UNORDERED_ACCESS | D3D11_BIND_SHADER_RESOURCE;
    CHECK(dev->CreateBuffer(&d, nullptr, &r.b));
    D3D11_UNORDERED_ACCESS_VIEW_DESC u = {};
    u.Format = DXGI_FORMAT_R32_TYPELESS; u.ViewDimension = D3D11_UAV_DIMENSION_BUFFER;
    u.Buffer.NumElements = words; u.Buffer.Flags = D3D11_BUFFER_UAV_FLAG_RAW;
    CHECK(dev->CreateUnorderedAccessView(r.b, &u, &r.uav));
    return r;
}

// Texture2D (slices == 0) or Texture2DArray (slices >= 1, views address the array).
static Buf Texture(UINT w, UINT h, UINT slices, DXGI_FORMAT f, bool uav, bool rt, const void* init, UINT rowBytes)
{
    Buf r;
    D3D11_TEXTURE2D_DESC d = {};
    d.Width = w; d.Height = h; d.MipLevels = 1; d.ArraySize = std::max(slices, 1u); d.Format = f; d.SampleDesc.Count = 1;
    d.Usage = D3D11_USAGE_DEFAULT;
    d.BindFlags = D3D11_BIND_SHADER_RESOURCE | (uav ? D3D11_BIND_UNORDERED_ACCESS : 0) | (rt ? D3D11_BIND_RENDER_TARGET : 0);
    std::vector<D3D11_SUBRESOURCE_DATA> s(d.ArraySize);
    for (UINT i = 0; i < d.ArraySize; i++) s[i] = { init ? (const uint8_t*)init + (size_t)i * rowBytes * h : nullptr, rowBytes, rowBytes * h };
    CHECK(dev->CreateTexture2D(&d, init ? s.data() : nullptr, &r.t));
    D3D11_SHADER_RESOURCE_VIEW_DESC v = {};
    v.Format = f;
    if (slices == 0) { v.ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2D; v.Texture2D.MipLevels = 1; }
    else { v.ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2DARRAY; v.Texture2DArray.MipLevels = 1; v.Texture2DArray.ArraySize = slices; }
    CHECK(dev->CreateShaderResourceView(r.t, &v, &r.srv));
    if (uav)
    {
        D3D11_UNORDERED_ACCESS_VIEW_DESC u = {};
        u.Format = f;
        if (slices == 0) u.ViewDimension = D3D11_UAV_DIMENSION_TEXTURE2D;
        else { u.ViewDimension = D3D11_UAV_DIMENSION_TEXTURE2DARRAY; u.Texture2DArray.ArraySize = slices; }
        CHECK(dev->CreateUnorderedAccessView(r.t, &u, &r.uav));
    }
    r.bytes = rowBytes * h * d.ArraySize;
    return r;
}

static std::vector<uint32_t> Readback(const Buf& b)
{
    D3D11_BUFFER_DESC d = {};
    d.ByteWidth = b.bytes; d.Usage = D3D11_USAGE_STAGING; d.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ID3D11Buffer* st; CHECK(dev->CreateBuffer(&d, nullptr, &st));
    ctx->CopyResource(st, b.b);
    D3D11_MAPPED_SUBRESOURCE m; CHECK(ctx->Map(st, 0, D3D11_MAP_READ, 0, &m));
    std::vector<uint32_t> v(b.bytes / 4);
    memcpy(v.data(), m.pData, b.bytes);
    ctx->Unmap(st, 0); st->Release();
    return v;
}

// Slice 0 of a texture, tightly packed rows of rowBytes.
static std::vector<uint8_t> ReadTexture(const Buf& b, UINT rowBytes)
{
    D3D11_TEXTURE2D_DESC d; b.t->GetDesc(&d);
    d.Usage = D3D11_USAGE_STAGING; d.BindFlags = 0; d.CPUAccessFlags = D3D11_CPU_ACCESS_READ; d.MiscFlags = 0; d.ArraySize = 1;
    ID3D11Texture2D* st; CHECK(dev->CreateTexture2D(&d, nullptr, &st));
    ctx->CopySubresourceRegion(st, 0, 0, 0, 0, b.t, 0, nullptr);
    D3D11_MAPPED_SUBRESOURCE m; CHECK(ctx->Map(st, 0, D3D11_MAP_READ, 0, &m));
    std::vector<uint8_t> v((size_t)rowBytes * d.Height);
    for (UINT y = 0; y < d.Height; y++) memcpy(&v[(size_t)y * rowBytes], (const uint8_t*)m.pData + (size_t)y * m.RowPitch, rowBytes);
    ctx->Unmap(st, 0); st->Release();
    return v;
}

// Reflection of one shader: bound resources and the offsets / classes of one constant buffer.
struct Reflected
{
    std::string name;
    ID3D11ShaderReflection* refl = nullptr;
    UINT cbSlot = UINT_MAX, cbSize = 0;
    std::map<std::string, std::pair<UINT, D3D_SHADER_VARIABLE_CLASS>> vars;
    std::vector<std::pair<std::string, D3D11_SHADER_INPUT_BIND_DESC>> binds;
};

static Reflected Reflect(const char* name, const std::vector<uint8_t>& blob, const char* cbName)
{
    Reflected k; k.name = name;
    CHECK(D3DReflect(blob.data(), blob.size(), IID_ID3D11ShaderReflection, (void**)&k.refl));
    D3D11_SHADER_DESC sd; k.refl->GetDesc(&sd);
    for (UINT i = 0; i < sd.BoundResources; i++)
    {
        D3D11_SHADER_INPUT_BIND_DESC b; k.refl->GetResourceBindingDesc(i, &b);
        k.binds.push_back({ b.Name, b });
        if (b.Type == D3D_SIT_CBUFFER)
        {
            if (strcmp(b.Name, cbName) != 0) { fprintf(stderr, "%s: unexpected cbuffer %s\n", name, b.Name); exit(3); }
            k.cbSlot = b.BindPoint;
            auto* cb = k.refl->GetConstantBufferByName(b.Name);
            D3D11_SHADER_BUFFER_DESC cd; cb->GetDesc(&cd); k.cbSize = cd.Size;
            for (UINT v = 0; v < cd.Variables; v++)
            {
                auto* var = cb->GetVariableByIndex(v);
                D3D11_SHADER_VARIABLE_DESC vd; var->GetDesc(&vd);
                D3D11_SHADER_TYPE_DESC td; var->GetType()->GetDesc(&td);
                k.vars[vd.Name] = { vd.StartOffset, td.Class };
            }
        }
    }
    return k;
}

struct Kernel { Reflected r; ID3D11ComputeShader* cs = nullptr; };

static Kernel Load(const std::string& dir, const char* name)
{
    Kernel k;
    auto blob = ReadFile(dir + "\\" + name + ".dxbc");
    CHECK(dev->CreateComputeShader(blob.data(), blob.size(), nullptr, &k.cs));
    k.r = Reflect(name, blob, "PhoenixGIParams");
    return k;
}

// One constant buffer image filled by variable name for a set of shaders that share its declaration.
struct Constants
{
    std::vector<const Reflected*> users;
    std::vector<uint8_t> data;
    ID3D11Buffer* buf = nullptr;
    void Create(UINT size)
    {
        size = (std::max(size, 16u) + 15) & ~15u;
        data.assign(size, 0);
        D3D11_BUFFER_DESC cd = {}; cd.ByteWidth = size; cd.Usage = D3D11_USAGE_DEFAULT; cd.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
        CHECK(dev->CreateBuffer(&cd, nullptr, &buf));
    }
    void Set(const char* name, const void* v, UINT bytes)
    {
        for (auto* k : users)
        {
            auto it = k->vars.find(name);
            if (it != k->vars.end()) memcpy(&data[it->second.first], v, bytes);
        }
    }
    // m: row-major mathematical matrix (column vectors, mul(M, v)); written in the declared packing.
    void SetMatrix(const char* name, const float* m)
    {
        for (auto* k : users)
        {
            auto it = k->vars.find(name);
            if (it == k->vars.end()) continue;
            float o[16];
            bool columns = it->second.second == D3D_SVC_MATRIX_COLUMNS;
            for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) o[columns ? c * 4 + r : r * 4 + c] = m[r * 4 + c];
            memcpy(&data[it->second.first], o, 64);
        }
    }
    void Upload() { ctx->UpdateSubresource(buf, 0, nullptr, data.data(), 0, 0); }
};

static void BindCompute(const Kernel& k, const std::map<std::string, Buf*>& res, ID3D11Buffer* cb)
{
    ctx->CSSetShader(k.cs, nullptr, 0);
    for (auto& [name, b] : k.r.binds)
    {
        if (b.Type == D3D_SIT_CBUFFER) { ctx->CSSetConstantBuffers(b.BindPoint, 1, &cb); continue; }
        if (b.Type == D3D_SIT_SAMPLER) { fprintf(stderr, "%s: unexpected sampler %s\n", k.r.name.c_str(), name.c_str()); exit(3); }
        auto it = res.find(name);
        if (it == res.end()) { fprintf(stderr, "%s: no resource for binding %s\n", k.r.name.c_str(), name.c_str()); exit(3); }
        bool uav = b.Type == D3D_SIT_UAV_RWSTRUCTURED || b.Type == D3D_SIT_UAV_RWBYTEADDRESS || b.Type == D3D_SIT_UAV_RWTYPED;
        if (uav) { UINT keep = (UINT)-1; ctx->CSSetUnorderedAccessViews(b.BindPoint, 1, &it->second->uav, &keep); }
        else ctx->CSSetShaderResources(b.BindPoint, 1, &it->second->srv);
    }
}

static void Unbind()
{
    ID3D11UnorderedAccessView* nu[8] = {}; ID3D11ShaderResourceView* ns[16] = {};
    ctx->CSSetUnorderedAccessViews(0, 8, nu, nullptr);
    ctx->CSSetShaderResources(0, 16, ns);
    ctx->PSSetShaderResources(0, 16, ns);
}

static std::vector<uint16_t> ToHalf(const float* f, size_t n)
{
    std::vector<uint16_t> h(n);
    for (size_t i = 0; i < n; i++) h[i] = DirectX::PackedVector::XMConvertFloatToHalf(f[i]);
    return h;
}

int main(int argc, char** argv)
{
    if (argc != 4) { fprintf(stderr, "usage: GpuHarness <dxbcDir> <scene> <result>\n"); return 1; }
    auto scene = ReadFile(argv[2]);
    const uint32_t* h = (const uint32_t*)scene.data();
    // 0.3.12 PGI5: the PGI4 layout plus an extension block after the lights (GpuHarness.cs) and an explicit screen flag.
    bool pgi5 = h[0] == 0x35494750u, pgi4 = h[0] == 0x34494750u || pgi5, screen = h[0] == 0x33494750u || h[0] == 0x34494750u;
    if (h[0] != 0x32494750u && !screen && !pgi5) { fprintf(stderr, "bad scene (expected PGI2, PGI3, PGI4 or PGI5)\n"); return 1; }
    uint32_t N = h[1], palette4 = h[2], light4 = h[3], frames = h[4], rays = h[5];
    float maxT, alpha; memcpy(&maxT, &h[6], 4); memcpy(&alpha, &h[7], 4);
    float sky[4]; memcpy(sky, &h[8], 16);
    size_t n3 = (size_t)N * N * N;
    const uint8_t* p = scene.data() + 48;
    const void* types = p; p += n3 / 2 * 4;
    const void* pal = p; p += palette4 * 16;
    const void* lights = p; p += light4 * 16;
    // PGI5 extension: stableAlpha (f32), sigma (f32), switchFrame, light4B, probeCount, boostFrames, lightsB (float4[light4B]),
    // probe face indices (uint[probeCount]), change spheres (8 float4, _PhxGiChange for frames switchFrame ..
    // switchFrame + boostFrames - 1, zero otherwise), hasScreen (uint).
    float stableAlpha = 0.f, sigma = 0.f, spheres[32] = {}; uint32_t switchFrame = 0, light4B = 0, probeCount = 0, boostFrames = 0;
    const void* lightsB = nullptr; const uint32_t* probes = nullptr;
    if (pgi5)
    {
        memcpy(&stableAlpha, p, 4); memcpy(&sigma, p + 4, 4); memcpy(&switchFrame, p + 8, 4); memcpy(&light4B, p + 12, 4); memcpy(&probeCount, p + 16, 4);
        memcpy(&boostFrames, p + 20, 4);
        p += 24;
        lightsB = p; p += light4B * 16;
        probes = (const uint32_t*)p; p += probeCount * 4;
        memcpy(spheres, p, 128); p += 128;
        uint32_t hasScreen; memcpy(&hasScreen, p, 4); p += 4;
        screen = hasScreen != 0;
    }
    // PGI3 screen block (GpuHarness.cs).
    struct Run { uint32_t mode; float intensity; };
    uint32_t W = 0, H = 0, runs = 0, albedoMode = 0, traceCode = 2u, roi[4] = {};
    float inv[16] = {}, camera[4] = {}, origin[4] = {}, sunDir[4] = {}, sunMissing[4] = {}, exposure[4] = {}, fade[4] = {};
    std::vector<Run> runList;
    const float* depthIn = nullptr; const uint32_t* normalIn = nullptr; const float* baseIn = nullptr; const float* colourIn = nullptr;
    if (screen)
    {
        auto u32 = [&]() { uint32_t v; memcpy(&v, p, 4); p += 4; return v; };
        auto fl = [&](float* dst, int n) { memcpy(dst, p, n * 4); p += n * 4; };
        W = u32(); H = u32(); runs = u32(); albedoMode = u32();
        if (pgi4) traceCode = u32();
        for (int i = 0; i < 4; i++) roi[i] = u32();
        fl(inv, 16); fl(camera, 4); fl(origin, 4); fl(sunDir, 4); fl(sunMissing, 4); fl(exposure, 4); fl(fade, 4);
        for (uint32_t r = 0; r < runs; r++) { Run x; x.mode = u32(); fl(&x.intensity, 1); runList.push_back(x); }
        depthIn = (const float*)p; p += (size_t)W * H * 4;
        normalIn = (const uint32_t*)p; p += (size_t)W * H * 4;
        baseIn = (const float*)p; p += (size_t)W * H * 16;
        colourIn = (const float*)p; p += (size_t)W * H * 16;
    }
    if ((size_t)(p - scene.data()) != scene.size()) { fprintf(stderr, "scene size mismatch\n"); return 1; }

    IDXGIFactory1* fac; CHECK(CreateDXGIFactory1(__uuidof(IDXGIFactory1), (void**)&fac));
    IDXGIAdapter1* best = nullptr; SIZE_T bestMem = 0;
    for (UINT i = 0; ; i++)
    {
        IDXGIAdapter1* a; if (fac->EnumAdapters1(i, &a) == DXGI_ERROR_NOT_FOUND) break;
        DXGI_ADAPTER_DESC1 d; a->GetDesc1(&d);
        if (!(d.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) && d.DedicatedVideoMemory > bestMem) { if (best) best->Release(); best = a; bestMem = d.DedicatedVideoMemory; }
        else a->Release();
    }
    if (!best) { fprintf(stderr, "no hardware adapter\n"); return 2; }
    DXGI_ADAPTER_DESC1 ad; best->GetDesc1(&ad);
    char adapter[64] = {}; WideCharToMultiByte(CP_UTF8, 0, ad.Description, -1, adapter, 63, nullptr, nullptr);
    D3D_FEATURE_LEVEL fl = D3D_FEATURE_LEVEL_11_0, got;
    CHECK(D3D11CreateDevice(best, D3D_DRIVER_TYPE_UNKNOWN, nullptr, 0, &fl, 1, D3D11_SDK_VERSION, &dev, &got, &ctx));

    std::string dir = argv[1];
    Kernel kc = Load(dir, "PhxGiClear"), kd = Load(dir, "PhxGiDirect"), kg = Load(dir, "PhxGiGather");

    // The light buffer holds the larger of both light sets (PGI5 switch); unused entries are zero.
    UINT lightSlots = std::max(std::max(light4, light4B), 4u);
    std::vector<float> lightInit((size_t)lightSlots * 4, 0.f), lightInitB((size_t)lightSlots * 4, 0.f);
    if (light4) memcpy(lightInit.data(), lights, light4 * 16);
    if (light4B) memcpy(lightInitB.data(), lightsB, light4B * 16);
    Buf bTypes = Structured((UINT)(n3 / 2), 4, types, false);
    Buf bPal = Structured(palette4, 16, pal, false);
    Buf bLights = Structured(lightSlots, 16, lightInit.data(), false);
    Buf bEd = Structured((UINT)(n3 * 6), 4, nullptr, true);
    Buf bEi = Structured((UINT)(n3 * 6), 4, nullptr, true);
    Buf bStats = Raw(StatWords);
    // 0.3.13: PhxGiSmooth is the display pass of GI Softness and GI Stability (Gi.cs runs it if either is on).
    bool smooth = sigma > 0.f || stableAlpha > 0.f;
    Buf bEs; if (smooth) bEs = Structured((UINT)(n3 * 6), 4, nullptr, true);
    std::map<std::string, Buf*> res = { { "_PhxGiTypes", &bTypes }, { "_PhxGiPaletteRO", &bPal }, { "_PhxGiLights", &bLights },
        { "_PhxGiFaceEd", &bEd }, { "_PhxGiFaceEi", &bEi }, { "_PhxGiStats", &bStats } };
    if (smooth) res["_PhxGiFaceOut"] = &bEs;

    Kernel kt, kcmp, ks;
    if (screen) { kt = Load(dir, "PhxGiTrace"); kcmp = Load(dir, "PhxGiCompare"); }
    if (smooth) ks = Load(dir, "PhxGiSmooth");
    Constants cb;
    cb.users = { &kd.r, &kg.r, &kc.r };
    if (screen) { cb.users.push_back(&kt.r); cb.users.push_back(&kcmp.r); }
    if (smooth) cb.users.push_back(&ks.r);
    UINT cbSize = 0;
    for (auto* k : cb.users) cbSize = std::max(cbSize, k->cbSize);
    cb.Create(cbSize);
    // Offsets must agree between kernels (same cbuffer declaration).
    for (auto* a : cb.users) for (auto* b : cb.users)
        for (auto& [n, off] : a->vars) { auto it = b->vars.find(n); if (it != b->vars.end() && it->second.first != off.first) { fprintf(stderr, "cbuffer layout differs for %s\n", n.c_str()); return 3; } }
    auto setVec = [&](const char* name, const void* v4) { cb.Set(name, v4, 16); };

    int wrap[4] = { 0, 0, 0, (int)N };
    uint32_t count[4] = { palette4, 2u, rays, light4 / 4 };
    float tune[4] = { alpha, stableAlpha, sigma, maxT }; // y GI Stability display alpha (0.3.13), z GI Softness sigma (Gi.cs)
    setVec("_PhxGiWrap", wrap); setVec("_PhxGiCount", count); setVec("_PhxGiTune", tune); setVec("_PhxGiSky", sky);
    // PGI5 probes: the displayed field of the listed faces every frame (0.3.13: E_s after PhxGiSmooth when a
    // filter is on, else E_i after the gather), copied on the GPU into one staging buffer.
    ID3D11Buffer* probeStage = nullptr;
    if (probeCount)
    {
        D3D11_BUFFER_DESC pd = {}; pd.ByteWidth = frames * probeCount * 4; pd.Usage = D3D11_USAGE_STAGING; pd.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        CHECK(dev->CreateBuffer(&pd, nullptr, &probeStage));
        for (uint32_t i = 0; i < probeCount; i++) if (probes[i] >= n3 * 6) { fprintf(stderr, "probe out of range\n"); return 1; }
    }

    D3D11_QUERY_DESC qd = { D3D11_QUERY_TIMESTAMP_DISJOINT, 0 };
    std::vector<ID3D11Query*> qDis(frames), q0(frames), q1(frames), q2(frames), q3(frames);
    for (uint32_t f = 0; f < frames; f++)
    {
        qd.Query = D3D11_QUERY_TIMESTAMP_DISJOINT; CHECK(dev->CreateQuery(&qd, &qDis[f]));
        qd.Query = D3D11_QUERY_TIMESTAMP; CHECK(dev->CreateQuery(&qd, &q0[f])); CHECK(dev->CreateQuery(&qd, &q1[f])); CHECK(dev->CreateQuery(&qd, &q2[f])); CHECK(dev->CreateQuery(&qd, &q3[f]));
    }

    UINT groups = (N + 3) / 4;
    std::vector<uint32_t> stats;
    for (uint32_t f = 0; f < frames; f++)
    {
        int shift[4] = { 0, 0, 0, f > 0 ? 1 : 0 };
        float frame[4] = { 1.f, 0.f, (float)f, 0.f };
        setVec("_PhxGiShift", shift); setVec("_PhxGiFrame", frame);
        // 0.3.12 GI Stability change spheres (Gi.cs sets them from GiChangeTracker every frame).
        bool boost = switchFrame > 0 && f >= switchFrame && f < switchFrame + boostFrames;
        float noSpheres[32] = {};
        cb.Set("_PhxGiChange", boost ? spheres : noSpheres, 128);
        if (switchFrame > 0 && f == switchFrame)
        {
            // PGI5: the light set changes from this frame on (switched, moved, dimmed or recoloured).
            ctx->UpdateSubresource(bLights.b, 0, nullptr, lightInitB.data(), 0, 0);
            count[3] = light4B / 4; setVec("_PhxGiCount", count);
        }
        cb.Upload();
        UINT zero[4] = { 0, 0, 0, 0 };
        ctx->ClearUnorderedAccessViewUint(bStats.uav, zero);
        if (f == 0) { BindCompute(kc, res, cb.buf); ctx->Dispatch(groups, groups, groups); Unbind(); }
        ctx->Begin(qDis[f]);
        ctx->End(q0[f]);
        BindCompute(kd, res, cb.buf); ctx->Dispatch(groups, groups, groups); Unbind();
        ctx->End(q1[f]);
        BindCompute(kg, res, cb.buf); ctx->Dispatch(groups, groups, groups); Unbind();
        ctx->End(q2[f]);
        // 0.3.13: the display pass every frame after the gather, as Gi.cs dispatches it (temporal mean state).
        if (smooth) { BindCompute(ks, res, cb.buf); ctx->Dispatch(groups, groups, groups); Unbind(); }
        ctx->End(q3[f]);
        ctx->End(qDis[f]);
        for (uint32_t i = 0; i < probeCount; i++)
        {
            D3D11_BOX pb = { probes[i] * 4, 0, 0, probes[i] * 4 + 4, 1, 1 };
            ctx->CopySubresourceRegion(probeStage, 0, (f * probeCount + i) * 4, 0, 0, smooth ? bEs.b : bEi.b, 0, &pb);
        }
        if (f + 1 == frames) stats = Readback(bStats);
        else if ((f & 15) == 15) ctx->Flush();
    }

    std::vector<double> dms, gms, smoothMs;
    for (uint32_t f = 0; f < frames; f++)
    {
        D3D11_QUERY_DATA_TIMESTAMP_DISJOINT dj; UINT64 t0, t1, t2, t3;
        while (ctx->GetData(qDis[f], &dj, sizeof dj, 0) != S_OK) {}
        while (ctx->GetData(q0[f], &t0, 8, 0) != S_OK) {}
        while (ctx->GetData(q1[f], &t1, 8, 0) != S_OK) {}
        while (ctx->GetData(q2[f], &t2, 8, 0) != S_OK) {}
        while (ctx->GetData(q3[f], &t3, 8, 0) != S_OK) {}
        if (dj.Disjoint || f < 2) continue;
        dms.push_back((t1 - t0) * 1000.0 / dj.Frequency);
        gms.push_back((t2 - t1) * 1000.0 / dj.Frequency);
        if (smooth) smoothMs.push_back((t3 - t2) * 1000.0 / dj.Frequency);
    }
    auto median = [](std::vector<double> v) { if (v.empty()) return -1.0; std::sort(v.begin(), v.end()); return v[v.size() / 2]; };
    double dm = median(dms), gm = median(gms);
    std::vector<double> traceMs;
    auto ed = Readback(bEd), ei = Readback(bEi);

    // 0.3.13: E_s is the display state after the last frame's PhxGiSmooth (timed per frame above).
    std::vector<uint32_t> es;
    if (smooth) es = Readback(bEs);
    double sm = median(smoothMs);
    std::vector<uint32_t> probeData;
    if (probeCount)
    {
        D3D11_MAPPED_SUBRESOURCE m; CHECK(ctx->Map(probeStage, 0, D3D11_MAP_READ, 0, &m));
        probeData.resize((size_t)frames * probeCount);
        memcpy(probeData.data(), m.pData, probeData.size() * 4);
        ctx->Unmap(probeStage, 0);
    }

    FILE* o = fopen(argv[3], "wb");
    if (!o) { fprintf(stderr, "cannot write result\n"); return 2; }
    // 0.3.12 PGR2 (PGI5 scenes): + smoothMs (f64) after gatherMs, E_s after E_i if sigma > 0 (0.3.13: or stableAlpha > 0), probes (frames x probeCount uint).
    uint32_t hdr[2] = { pgi5 ? 0x32524750u : 0x31524750u, N };
    fwrite(hdr, 4, 2, o); fwrite(adapter, 1, 64, o); fwrite(&dm, 8, 1, o); fwrite(&gm, 8, 1, o);
    if (pgi5) fwrite(&sm, 8, 1, o);
    fwrite(stats.data(), 4, StatWords, o); fwrite(ed.data(), 4, ed.size(), o); fwrite(ei.data(), 4, ei.size(), o);
    if (smooth) fwrite(es.data(), 4, es.size(), o);
    if (probeCount) fwrite(probeData.data(), 4, probeData.size(), o);

    if (screen)
    {
        // ---- camera G-buffer, owned GI textures and the composite programs ----
        // 0.3.10: trace extent ceil(ext x den / num) of the ratio code (PhoenixShaderContract.GiTraceExtent).
        UINT rNum = std::max(traceCode & 0xFFFFu, 1u), rDen = std::max(traceCode >> 16, 1u);
        UINT tw = (W * rDen + rNum - 1) / rNum, th = (H * rDen + rNum - 1) / rNum;
        std::vector<uint16_t> colourHalf = ToHalf(colourIn, (size_t)W * H * 4);
        float exposureTexel[2] = { exposure[0], 0.f };
        Buf tDepth = Texture(W, H, 1, DXGI_FORMAT_R32_FLOAT, false, false, depthIn, W * 4);
        Buf tNormal = Texture(W, H, 1, DXGI_FORMAT_R8G8B8A8_UNORM, false, false, normalIn, W * 4);
        Buf tBase = Texture(W, H, 1, DXGI_FORMAT_R32G32B32A32_FLOAT, false, false, baseIn, W * 16);
        Buf tPristine = Texture(W, H, 1, DXGI_FORMAT_R16G16B16A16_FLOAT, false, false, colourHalf.data(), W * 8);
        Buf tColour = Texture(W, H, 1, DXGI_FORMAT_R16G16B16A16_FLOAT, false, true, nullptr, W * 8);
        Buf tExposure = Texture(1, 1, 0, DXGI_FORMAT_R32G32_FLOAT, false, false, exposureTexel, 8);
        Buf tTrace = Texture(tw, th, 0, DXGI_FORMAT_R16G16B16A16_FLOAT, true, false, nullptr, tw * 8);
        Buf tSun = Texture(tw, th, 0, DXGI_FORMAT_R16_FLOAT, true, false, nullptr, tw * 2);
        Buf tRoi = Texture(roi[2], roi[3], 2, DXGI_FORMAT_R16G16B16A16_FLOAT, false, false, nullptr, roi[2] * 8);
        Buf bCompare = Raw(64);
        ID3D11RenderTargetView* rtv;
        D3D11_RENDER_TARGET_VIEW_DESC rd = {}; rd.Format = DXGI_FORMAT_R16G16B16A16_FLOAT; rd.ViewDimension = D3D11_RTV_DIMENSION_TEXTURE2DARRAY; rd.Texture2DArray.ArraySize = 1;
        CHECK(dev->CreateRenderTargetView(tColour.t, &rd, &rtv));

        auto vsBlob = ReadFile(dir + "\\PhxGiCompositeVert.dxbc"), psBlob = ReadFile(dir + "\\PhxGiCompositeFrag.dxbc");
        ID3D11VertexShader* vs; ID3D11PixelShader* ps;
        CHECK(dev->CreateVertexShader(vsBlob.data(), vsBlob.size(), nullptr, &vs));
        CHECK(dev->CreatePixelShader(psBlob.data(), psBlob.size(), nullptr, &ps));
        Reflected vr = Reflect("PhxGiCompositeVert", vsBlob, "$Globals"), pr = Reflect("PhxGiCompositeFrag", psBlob, "$Globals");
        Constants vcb, pcb; vcb.users = { &vr }; pcb.users = { &pr };
        vcb.Create(vr.cbSize); pcb.Create(pr.cbSize);
        D3D11_BLEND_DESC bdAdd = {}, bdOff = {};
        bdAdd.RenderTarget[0].BlendEnable = TRUE;
        bdAdd.RenderTarget[0].SrcBlend = bdAdd.RenderTarget[0].DestBlend = D3D11_BLEND_ONE; bdAdd.RenderTarget[0].BlendOp = D3D11_BLEND_OP_ADD;
        bdAdd.RenderTarget[0].SrcBlendAlpha = bdAdd.RenderTarget[0].DestBlendAlpha = D3D11_BLEND_ONE; bdAdd.RenderTarget[0].BlendOpAlpha = D3D11_BLEND_OP_ADD;
        bdAdd.RenderTarget[0].RenderTargetWriteMask = D3D11_COLOR_WRITE_ENABLE_RED | D3D11_COLOR_WRITE_ENABLE_GREEN | D3D11_COLOR_WRITE_ENABLE_BLUE;
        bdOff.RenderTarget[0].RenderTargetWriteMask = bdAdd.RenderTarget[0].RenderTargetWriteMask;
        ID3D11BlendState *blendAdd, *blendOff; CHECK(dev->CreateBlendState(&bdAdd, &blendAdd)); CHECK(dev->CreateBlendState(&bdOff, &blendOff));
        D3D11_RASTERIZER_DESC rsd = {}; rsd.FillMode = D3D11_FILL_SOLID; rsd.CullMode = D3D11_CULL_NONE; rsd.DepthClipEnable = TRUE;
        ID3D11RasterizerState* rs; CHECK(dev->CreateRasterizerState(&rsd, &rs));
        D3D11_DEPTH_STENCIL_DESC dsd = {}; dsd.DepthEnable = FALSE; dsd.DepthWriteMask = D3D11_DEPTH_WRITE_MASK_ZERO; dsd.DepthFunc = D3D11_COMPARISON_ALWAYS;
        ID3D11DepthStencilState* dss; CHECK(dev->CreateDepthStencilState(&dsd, &dss));

        std::map<std::string, Buf*> sres = res;
        sres["_PhxGiDepth"] = &tDepth; sres["_PhxGiNormal"] = &tNormal; sres["_PhxGiBase"] = &tBase;
        sres["_PhxGiTraceOut"] = &tTrace; sres["_PhxGiSunOut"] = &tSun; sres["_PhxGiTraceIn"] = &tTrace; sres["_PhxGiSunIn"] = &tSun;
        sres["_PhxGiRoi"] = &tRoi; sres["_PhxGiCompare"] = &bCompare; sres["_ExposureTexture"] = &tExposure;
        std::map<std::string, Buf*> pres = { { "_PhxDepth", &tDepth }, { "_PhxNormal", &tNormal }, { "_PhxGiTrace", &tTrace }, { "_PhxGiTypes", &bTypes },
            { "_PhxGiPaletteRO", &bPal }, { "_PhxGiBase", &tBase }, { "_PhxGiSunTrace", &tSun }, { "_ExposureTexture", &tExposure } };

        uint32_t hdr2[6] = { 0x31534750u, W, H, tw, th, runs };
        fwrite(hdr2, 4, 6, o);
        float frame[4] = { -1.f, 1.f, (float)frames, 0.f }; // ySign (graphicsUVStartsAtTop), reversed Z, frame index
        int shift[4] = { 0, 0, 0, 1 };
        uint32_t extent[4] = { W, H, tw, th };
        float originV[4] = { origin[0], origin[1], origin[2], origin[3] };
        for (auto& run : runList)
        {
            // Trace: the Direct view (mode 3) interpolates E_d, like Gi.cs binds FaceEd as _PhxGiFaceEi.
            std::map<std::string, Buf*> tres = sres;
            if (run.mode == 3) tres["_PhxGiFaceEi"] = &bEd;
            else if (smooth) tres["_PhxGiFaceEi"] = &bEs; // 0.3.12: the trace reads the softened field (Gi.cs)
            uint32_t traceCount[4] = { palette4, traceCode, rays, count[3] };
            float sunM[4] = { sunMissing[0], sunMissing[1], sunMissing[2], (float)albedoMode };
            cb.SetMatrix("_PhxGiInvViewProj", inv);
            setVec("_PhxGiCamera", camera); setVec("_PhxGiOrigin", originV); setVec("_PhxGiShift", shift); setVec("_PhxGiFrame", frame);
            setVec("_PhxGiExtent", extent); setVec("_PhxGiCount", traceCount); setVec("_PhxGiSunDir", sunDir); setVec("_PhxGiSunMissing", sunM);
            cb.Upload();
            UINT zero[4] = { 0, 0, 0, 0 };
            ctx->ClearUnorderedAccessViewUint(bStats.uav, zero);
            BindCompute(kt, tres, cb.buf); ctx->Dispatch((tw + 7) / 8, (th + 7) / 8, 1); Unbind();
            auto traceStats = Readback(bStats);
            // 0.3.9: trace cost, 9 more timed dispatches (same inputs, same output), median reported.
            for (int rep = 0; rep < 9; rep++)
            {
                ID3D11Query *qd = nullptr, *qa = nullptr, *qb = nullptr;
                D3D11_QUERY_DESC qdesc = {}; qdesc.Query = D3D11_QUERY_TIMESTAMP_DISJOINT; CHECK(dev->CreateQuery(&qdesc, &qd));
                qdesc.Query = D3D11_QUERY_TIMESTAMP; CHECK(dev->CreateQuery(&qdesc, &qa)); CHECK(dev->CreateQuery(&qdesc, &qb));
                ctx->Begin(qd); ctx->End(qa);
                BindCompute(kt, tres, cb.buf); ctx->Dispatch((tw + 7) / 8, (th + 7) / 8, 1); Unbind();
                ctx->End(qb); ctx->End(qd);
                D3D11_QUERY_DATA_TIMESTAMP_DISJOINT dj; UINT64 ta = 0, tb = 0;
                while (ctx->GetData(qd, &dj, sizeof(dj), 0) != S_OK) {}
                while (ctx->GetData(qa, &ta, sizeof(ta), 0) != S_OK) {}
                while (ctx->GetData(qb, &tb, sizeof(tb), 0) != S_OK) {}
                if (!dj.Disjoint) traceMs.push_back((tb - ta) * 1000.0 / dj.Frequency);
                qd->Release(); qa->Release(); qb->Release();
            }

            // Composite: fresh native colour, ROI copy before, draw, ROI copy after.
            ctx->CopyResource(tColour.t, tPristine.t);
            ctx->ClearUnorderedAccessViewUint(bCompare.uav, zero);
            D3D11_BOX box = { roi[0], roi[1], 0, roi[0] + roi[2], roi[1] + roi[3], 1 };
            ctx->CopySubresourceRegion(tRoi.t, D3D11CalcSubresource(0, 0, 1), 0, 0, 0, tColour.t, 0, &box);
            float clipZ = 0.5f, flipY = -1.f;
            vcb.Set("_PhxClipZ", &clipZ, 4); vcb.Set("_PhxFlipY", &flipY, 4); vcb.Upload();
            float bufferInfo[4] = { (float)W, (float)H, -1.f, (float)N }, bufferFlags[4] = { 1.f, 0.f, 1.f, 0.f };
            float camPs[4] = { camera[0], camera[1], camera[2], camera[3] };
            float wrapPs[4] = { 0.f, 0.f, 0.f, (float)N }, extentPs[4] = { (float)tw, (float)th, (float)traceCode, (float)palette4 };
            float view[4] = { fade[0], fade[1], run.intensity, (float)run.mode }, albedo[4] = { (float)albedoMode, 0.f, 0.f, 0.f };
            float sunPs[4] = { sunMissing[0], sunMissing[1], sunMissing[2], 0.f };
            pcb.SetMatrix("_PhxInvViewProj", inv);
            pcb.Set("_PhxBufferInfo", bufferInfo, 16); pcb.Set("_PhxBufferFlags", bufferFlags, 16); pcb.Set("_PhxCameraPosWS", camPs, 16);
            pcb.Set("_PhxGiOrigin", originV, 16); pcb.Set("_PhxGiWrap", wrapPs, 16); pcb.Set("_PhxGiExtent", extentPs, 16);
            pcb.Set("_PhxGiView", view, 16); pcb.Set("_PhxGiSun", sunPs, 16); pcb.Set("_PhxGiAlbedoMode", albedo, 16);
            pcb.Set("_PhxFlipY", &flipY, 4); pcb.Set("_PhxClipZ", &clipZ, 4);
            pcb.Upload();
            ctx->OMSetRenderTargets(1, &rtv, nullptr);
            float bf[4] = {};
            ctx->OMSetBlendState(run.mode == 0 ? blendAdd : blendOff, bf, 0xFFFFFFFFu);
            ctx->OMSetDepthStencilState(dss, 0);
            ctx->RSSetState(rs);
            D3D11_VIEWPORT vp = { 0.f, 0.f, (float)W, (float)H, 0.f, 1.f };
            ctx->RSSetViewports(1, &vp);
            ctx->IASetInputLayout(nullptr);
            ctx->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
            ctx->VSSetShader(vs, nullptr, 0);
            if (vr.cbSlot != UINT_MAX) ctx->VSSetConstantBuffers(vr.cbSlot, 1, &vcb.buf);
            ctx->PSSetShader(ps, nullptr, 0);
            for (auto& [name, b] : pr.binds)
            {
                if (b.Type == D3D_SIT_CBUFFER) { ctx->PSSetConstantBuffers(b.BindPoint, 1, &pcb.buf); continue; }
                auto it = pres.find(name);
                if (it == pres.end()) { fprintf(stderr, "PhxGiCompositeFrag: no resource for binding %s\n", name.c_str()); return 3; }
                ctx->PSSetShaderResources(b.BindPoint, 1, &it->second->srv);
            }
            ctx->Draw(3, 0);
            ID3D11RenderTargetView* none = nullptr; ctx->OMSetRenderTargets(1, &none, nullptr);
            Unbind();
            ctx->CopySubresourceRegion(tRoi.t, D3D11CalcSubresource(0, 1, 1), 0, 0, 0, tColour.t, 0, &box);

            // Compare: ROI (stride 1, delta) and FULL (stride 8), as Gi.cs dispatches them.
            uint32_t cmpCount[4] = { palette4, traceCode, 0u, 0u };
            // 0.3.10: compare reads the direct cache as _PhxGiFaceEi (light-model consistency, words 60-63), as Gi.cs binds it.
            std::map<std::string, Buf*> cres = sres; cres["_PhxGiFaceEi"] = &bEd;
            float cmpView[4] = { fade[0], fade[1], run.intensity, 0.f };
            uint32_t rect[4] = { roi[0], roi[1], roi[2], roi[3] }, modeRoi[4] = { 1u, 4u, 1u, run.mode };
            setVec("_PhxGiCount", cmpCount); setVec("_PhxGiCmpView", cmpView); setVec("_PhxGiCmpRect", rect); setVec("_PhxGiCmpMode", modeRoi);
            cb.Upload();
            BindCompute(kcmp, cres, cb.buf); ctx->Dispatch((roi[2] + 7) / 8, (roi[3] + 7) / 8, 1); Unbind();
            uint32_t fw = (W + 7) / 8, fh = (H + 7) / 8;
            uint32_t rectF[4] = { 0u, 0u, fw, fh }, modeF[4] = { 8u, 20u, 0u, run.mode };
            setVec("_PhxGiCmpRect", rectF); setVec("_PhxGiCmpMode", modeF);
            cb.Upload();
            BindCompute(kcmp, cres, cb.buf); ctx->Dispatch((fw + 7) / 8, (fh + 7) / 8, 1); Unbind();

            auto trace = ReadTexture(tTrace, tw * 8), sun = ReadTexture(tSun, tw * 2);
            auto cmp = Readback(bCompare);
            auto image = ReadTexture(tColour, W * 8);
            fwrite(trace.data(), 1, trace.size(), o); fwrite(sun.data(), 1, sun.size(), o);
            fwrite(traceStats.data(), 4, StatWords, o); fwrite(cmp.data(), 4, 64, o); fwrite(image.data(), 1, image.size(), o);
        }
    }
    fclose(o);
    printf("%s, fl %X, %u frames, direct %.3f ms, gather %.3f ms (median), faces %u, lit %u, any lit %u, bounce-only %u, ray hits %u%s",
        adapter, (unsigned)got, frames, dm, gm, stats[1], stats[9], stats[16], stats[17], stats[15], screen ? ", screen runs written" : "");
    if (!traceMs.empty()) printf(", trace %.3f ms (median of %zu)", median(traceMs), traceMs.size());
    if (!smoothMs.empty()) printf(", smooth %.3f ms (median of %zu)", sm, smoothMs.size());
    return 0;
}
