// Runs Unity's compiled LutBuilder3D kernel on the local GPU (D3D11) for several curve sets.
//   LutGpu <lut.dxbc> <in.bin> <out.bin> [timed dispatches]
// in.bin:  int size, cases; per case: int constants; constants x {char name[32]; float v[4]}; 8 x 128 float curves in the
//          order master, red, green, blue, hueVsHue, hueVsSat, satVsSat, lumVsSat
// out.bin: cases x size^3 x float4. Prints the GPU time of one LUT build and of one 128 texel curve upload.
#include <d3d11.h>
#include <d3dcompiler.h>
#include <wrl/client.h>
#include <cstdio>
#include <cstring>
#include <map>
#include <string>
#include <vector>
#pragma comment(lib,"d3d11.lib")
#pragma comment(lib,"d3dcompiler.lib")
#pragma comment(lib,"dxguid.lib")
using Microsoft::WRL::ComPtr; using std::vector; using std::string;
static void ok(HRESULT h,const char*w){if(FAILED(h)){printf("FAILED %s %08lx\n",w,(unsigned long)h);exit(3);}}
static vector<char> file(const char*p){FILE*f=nullptr;if(fopen_s(&f,p,"rb")||!f){printf("open %s\n",p);exit(2);}fseek(f,0,SEEK_END);vector<char>d(ftell(f));rewind(f);fread(d.data(),1,d.size(),f);fclose(f);return d;}
int main(int c,char**a){
  if(c<4)return 2; int timed=c>4?atoi(a[4]):0;
  ComPtr<ID3D11Device> dev;ComPtr<ID3D11DeviceContext> ctx;D3D_FEATURE_LEVEL fl=D3D_FEATURE_LEVEL_11_0;
  ok(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,0,&fl,1,D3D11_SDK_VERSION,&dev,nullptr,&ctx),"device");
  auto code=file(a[1]);ComPtr<ID3D11ComputeShader> cs;ComPtr<ID3D11ShaderReflection> r;ok(dev->CreateComputeShader(code.data(),code.size(),nullptr,&cs),"cs");ok(D3DReflect(code.data(),code.size(),IID_PPV_ARGS(&r)),"reflect");
  std::map<string,UINT> slot;D3D11_SHADER_DESC s;r->GetDesc(&s);
  for(UINT i=0;i<s.BoundResources;i++){D3D11_SHADER_INPUT_BIND_DESC b;r->GetResourceBindingDesc(i,&b);slot[b.Name]=b.BindPoint;}
  auto cb=r->GetConstantBufferByName("cb0");D3D11_SHADER_BUFFER_DESC cd;ok(cb->GetDesc(&cd),"cb0");vector<char> data((cd.Size+15)/16*16);
  D3D11_BUFFER_DESC bd={(UINT)data.size(),D3D11_USAGE_DEFAULT,D3D11_BIND_CONSTANT_BUFFER};ComPtr<ID3D11Buffer> buf;ok(dev->CreateBuffer(&bd,nullptr,&buf),"cb");
  auto in=file(a[2]);const char*p=in.data();auto num=[&]{int v;memcpy(&v,p,4);p+=4;return v;};UINT n=num();int cases=num();
  D3D11_TEXTURE3D_DESC td={n,n,n,1,DXGI_FORMAT_R32G32B32A32_FLOAT,D3D11_USAGE_DEFAULT,D3D11_BIND_UNORDERED_ACCESS};ComPtr<ID3D11Texture3D> lut,stage;ok(dev->CreateTexture3D(&td,nullptr,&lut),"lut");
  ComPtr<ID3D11UnorderedAccessView> u;ok(dev->CreateUnorderedAccessView(lut.Get(),nullptr,&u),"uav");td.Usage=D3D11_USAGE_STAGING;td.BindFlags=0;td.CPUAccessFlags=D3D11_CPU_ACCESS_READ;ok(dev->CreateTexture3D(&td,nullptr,&stage),"stage");
  const char*names[8]={"_CurveMaster","_CurveRed","_CurveGreen","_CurveBlue","_CurveHueVsHue","_CurveHueVsSat","_CurveSatVsSat","_CurveLumVsSat"};
  ComPtr<ID3D11Texture2D> t[8];ComPtr<ID3D11ShaderResourceView> v[8];
  for(int i=0;i<8;i++){D3D11_TEXTURE2D_DESC d={128,1,1,1,DXGI_FORMAT_R32_FLOAT,{1,0},D3D11_USAGE_DEFAULT,D3D11_BIND_SHADER_RESOURCE};ok(dev->CreateTexture2D(&d,nullptr,&t[i]),"curve");ok(dev->CreateShaderResourceView(t[i].Get(),nullptr,&v[i]),"srv");if(!slot.count(names[i])){printf("missing %s\n",names[i]);return 4;}}
  D3D11_SAMPLER_DESC sd={D3D11_FILTER_MIN_MAG_MIP_LINEAR,D3D11_TEXTURE_ADDRESS_CLAMP,D3D11_TEXTURE_ADDRESS_CLAMP,D3D11_TEXTURE_ADDRESS_CLAMP};sd.MaxLOD=99;ComPtr<ID3D11SamplerState> smp;ok(dev->CreateSamplerState(&sd,&smp),"smp");
  for(auto&i:slot)if(i.first.find("sampler")!=string::npos)ctx->CSSetSamplers(i.second,1,smp.GetAddressOf());
  ctx->CSSetShader(cs.Get(),nullptr,0);ctx->CSSetConstantBuffers(slot["cb0"],1,buf.GetAddressOf());ctx->CSSetUnorderedAccessViews(slot["_OutputTexture"],1,u.GetAddressOf(),nullptr);
  for(int i=0;i<8;i++)ctx->CSSetShaderResources(slot[names[i]],1,v[i].GetAddressOf());
  FILE*o=nullptr;if(fopen_s(&o,a[3],"wb")||!o)return 2;UINT g=(n+3)/4;
  for(int k=0;k<cases;k++){
    std::fill(data.begin(),data.end(),(char)0);
    for(int q=num();q>0;q--){string name(p);D3D11_SHADER_VARIABLE_DESC vd;if(FAILED(cb->GetVariableByName(name.c_str())->GetDesc(&vd))){printf("constant %s\n",name.c_str());return 4;}memcpy(&data[vd.StartOffset],p+32,16);p+=48;}
    ctx->UpdateSubresource(buf.Get(),0,nullptr,data.data(),0,0);
    for(int i=0;i<8;i++){ctx->UpdateSubresource(t[i].Get(),0,nullptr,p,512,0);p+=512;}
    ctx->Dispatch(g,g,g);ctx->CopyResource(stage.Get(),lut.Get());D3D11_MAPPED_SUBRESOURCE m;ok(ctx->Map(stage.Get(),0,D3D11_MAP_READ,0,&m),"map");
    for(UINT z=0;z<n;z++)for(UINT y=0;y<n;y++)fwrite((char*)m.pData+z*m.DepthPitch+y*m.RowPitch,16,n,o);ctx->Unmap(stage.Get(),0);}
  fclose(o);
  if(timed>0){
    D3D11_QUERY_DESC qd={D3D11_QUERY_TIMESTAMP_DISJOINT};ComPtr<ID3D11Query> dj,q0,q1,q2;dev->CreateQuery(&qd,&dj);qd.Query=D3D11_QUERY_TIMESTAMP;dev->CreateQuery(&qd,&q0);dev->CreateQuery(&qd,&q1);dev->CreateQuery(&qd,&q2);
    float tex[128]={};ctx->Begin(dj.Get());ctx->End(q0.Get());for(int i=0;i<timed;i++)ctx->Dispatch(g,g,g);ctx->End(q1.Get());
    for(int i=0;i<timed;i++)ctx->UpdateSubresource(t[7].Get(),0,nullptr,tex,512,0);ctx->End(q2.Get());ctx->End(dj.Get());
    D3D11_QUERY_DATA_TIMESTAMP_DISJOINT d;UINT64 x,y,z;while(ctx->GetData(dj.Get(),&d,sizeof d,0)!=S_OK);while(ctx->GetData(q0.Get(),&x,8,0)!=S_OK);while(ctx->GetData(q1.Get(),&y,8,0)!=S_OK);while(ctx->GetData(q2.Get(),&z,8,0)!=S_OK);
    if(d.Disjoint)printf("disjoint\n");printf("lut_us %.3f\nupload_us %.3f\n",1e6*(y-x)/d.Frequency/timed,1e6*(z-y)/d.Frequency/timed);}
  return 0;}
