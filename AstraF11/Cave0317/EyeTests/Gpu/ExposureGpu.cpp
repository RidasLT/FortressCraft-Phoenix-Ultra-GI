// Runs Unity's compiled KHistogramGen / KHistogramReduce for a sequence of frames on the local GPU (D3D11).
// The host passes everything HDRP's C# sets: constants by name, the baked curve texture and the frames.
//   ExposureGpu <gen.dxbc> <reduce.dxbc> <in.bin> <out.bin>
// in.bin:  int w, h, images, frames, constants; float firstEv; constants x {char name[32]; float v[4]};
//          128 x float4 curve; images x (w*h) float scene luminance in nits; frames x {int image; float dt;}
// out.bin: frames x {float multiplier, ev}
#include <d3d11.h>
#include <d3dcompiler.h>
#include <wrl/client.h>
#include <cstdio>
#include <cstring>
#include <map>
#include <string>
#include <vector>
#include <cmath>
#pragma comment(lib,"d3d11.lib")
#pragma comment(lib,"d3dcompiler.lib")
#pragma comment(lib,"dxguid.lib")
using Microsoft::WRL::ComPtr; using std::vector; using std::string;
static void ok(HRESULT h,const char*w){if(FAILED(h)){printf("FAILED %s %08lx\n",w,(unsigned long)h);exit(3);}}
static vector<char> file(const char*p){FILE*f=nullptr;if(fopen_s(&f,p,"rb")||!f){printf("open %s\n",p);exit(2);}fseek(f,0,SEEK_END);vector<char>d(ftell(f));rewind(f);fread(d.data(),1,d.size(),f);fclose(f);return d;}
static ComPtr<ID3D11Device> dev; static ComPtr<ID3D11DeviceContext> ctx;
struct Kernel{
  ComPtr<ID3D11ComputeShader> cs; ComPtr<ID3D11ShaderReflection> r; std::map<string,UINT> slot;
  struct CB{UINT bind;vector<char> data;ComPtr<ID3D11Buffer> b;std::map<string,std::pair<UINT,UINT>> v;}; vector<CB> cbs;
  void load(const char*p){auto d=file(p);ok(dev->CreateComputeShader(d.data(),d.size(),nullptr,&cs),p);ok(D3DReflect(d.data(),d.size(),IID_PPV_ARGS(&r)),"reflect");
    D3D11_SHADER_DESC s;r->GetDesc(&s);
    for(UINT i=0;i<s.BoundResources;i++){D3D11_SHADER_INPUT_BIND_DESC b;r->GetResourceBindingDesc(i,&b);
      if(b.Type!=D3D_SIT_CBUFFER){slot[b.Name]=b.BindPoint;continue;}
      auto c=r->GetConstantBufferByName(b.Name);D3D11_SHADER_BUFFER_DESC cd;c->GetDesc(&cd);CB x;x.bind=b.BindPoint;x.data.resize((cd.Size+15)/16*16);
      for(UINT j=0;j<cd.Variables;j++){D3D11_SHADER_VARIABLE_DESC vd;c->GetVariableByIndex(j)->GetDesc(&vd);x.v[vd.Name]={vd.StartOffset,vd.Size};}
      D3D11_BUFFER_DESC bd={(UINT)x.data.size(),D3D11_USAGE_DEFAULT,D3D11_BIND_CONSTANT_BUFFER};ok(dev->CreateBuffer(&bd,nullptr,&x.b),"cb");cbs.push_back(std::move(x));}
  }
  bool set(const string&n,const float*v,bool ints){bool hit=false;for(auto&c:cbs){auto i=c.v.find(n);if(i==c.v.end())continue;hit=true;UINT m=i->second.second<16?i->second.second:16;
      if(ints){UINT u[4];for(int k=0;k<4;k++)u[k]=(UINT)v[k];memcpy(&c.data[i->second.first],u,m);}else memcpy(&c.data[i->second.first],v,m);}return hit;}
  void bind(){for(auto&c:cbs){ctx->UpdateSubresource(c.b.Get(),0,nullptr,c.data.data(),0,0);ctx->CSSetConstantBuffers(c.bind,1,c.b.GetAddressOf());}ctx->CSSetShader(cs.Get(),nullptr,0);}
  void srv(const char*n,ID3D11ShaderResourceView*v){auto i=slot.find(n);if(i!=slot.end())ctx->CSSetShaderResources(i->second,1,&v);}
  void uav(const char*n,ID3D11UnorderedAccessView*v){auto i=slot.find(n);if(i!=slot.end())ctx->CSSetUnorderedAccessViews(i->second,1,&v,nullptr);}
  void smp(ID3D11SamplerState*s){for(auto&i:slot)if(i.first.find("sampler")!=string::npos)ctx->CSSetSamplers(i.second,1,&s);}
};
struct Tex{ComPtr<ID3D11Texture2D> t;ComPtr<ID3D11ShaderResourceView> s;ComPtr<ID3D11UnorderedAccessView> u;};
static Tex tex(UINT w,UINT h,DXGI_FORMAT f,const void*d,UINT pitch,bool array,bool uav){Tex x;D3D11_TEXTURE2D_DESC t={w,h,1,1,f,{1,0},D3D11_USAGE_DEFAULT,(UINT)(D3D11_BIND_SHADER_RESOURCE|(uav?D3D11_BIND_UNORDERED_ACCESS:0))};
  D3D11_SUBRESOURCE_DATA sd={d,pitch,0};ok(dev->CreateTexture2D(&t,d?&sd:nullptr,&x.t),"tex");
  D3D11_SHADER_RESOURCE_VIEW_DESC v={};v.Format=f;if(array){v.ViewDimension=D3D11_SRV_DIMENSION_TEXTURE2DARRAY;v.Texture2DArray.MipLevels=1;v.Texture2DArray.ArraySize=1;}else{v.ViewDimension=D3D11_SRV_DIMENSION_TEXTURE2D;v.Texture2D.MipLevels=1;}
  ok(dev->CreateShaderResourceView(x.t.Get(),&v,&x.s),"srv");if(uav)ok(dev->CreateUnorderedAccessView(x.t.Get(),nullptr,&x.u),"uav");return x;}
int main(int c,char**a){
  if(c!=5)return 2; D3D_FEATURE_LEVEL fl=D3D_FEATURE_LEVEL_11_0;
  ok(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,0,&fl,1,D3D11_SDK_VERSION,&dev,nullptr,&ctx),"device");
  Kernel gen,red;gen.load(a[1]);red.load(a[2]);
  auto in=file(a[3]);const char*p=in.data();int h[5];memcpy(h,p,20);p+=20;float ev;memcpy(&ev,p,4);p+=4;UINT W=h[0],H=h[1];
  for(int i=0;i<h[4];i++){string n(p);float v[4];memcpy(v,p+32,16);p+=48;bool g=gen.set(n,v,n=="_Variants"),r=red.set(n,v,n=="_Variants");if(!g&&!r){printf("constant %s not found\n",n.c_str());return 4;}}
  auto curve=tex(128,1,DXGI_FORMAT_R32G32B32A32_FLOAT,p,128*16,false,false);p+=128*16;
  vector<const float*> img;for(int i=0;i<h[2];i++){img.push_back((const float*)p);p+=4ull*W*H;}
  // The colour buffer holds exposed colour: nits times the multiplier of the frame that rendered it.
  auto color=tex(W,H,DXGI_FORMAT_R32G32B32A32_FLOAT,nullptr,0,true,false);
  float first[2]={1.f/(float)pow(2.0,ev),ev};
  Tex e[2]={tex(1,1,DXGI_FORMAT_R32G32_FLOAT,first,8,false,true),tex(1,1,DXGI_FORMAT_R32G32_FLOAT,first,8,false,true)};
  D3D11_BUFFER_DESC hb={512,D3D11_USAGE_DEFAULT,D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_UNORDERED_ACCESS,0,D3D11_RESOURCE_MISC_BUFFER_STRUCTURED,4};ComPtr<ID3D11Buffer> hist;ok(dev->CreateBuffer(&hb,nullptr,&hist),"hist");
  ComPtr<ID3D11UnorderedAccessView> hu;ComPtr<ID3D11ShaderResourceView> hs;ok(dev->CreateUnorderedAccessView(hist.Get(),nullptr,&hu),"hu");ok(dev->CreateShaderResourceView(hist.Get(),nullptr,&hs),"hs");
  D3D11_SAMPLER_DESC sd={D3D11_FILTER_MIN_MAG_MIP_LINEAR,D3D11_TEXTURE_ADDRESS_CLAMP,D3D11_TEXTURE_ADDRESS_CLAMP,D3D11_TEXTURE_ADDRESS_CLAMP};sd.MaxLOD=99;ComPtr<ID3D11SamplerState> smp;ok(dev->CreateSamplerState(&sd,&smp),"smp");
  D3D11_TEXTURE2D_DESC st={1,1,1,1,DXGI_FORMAT_R32G32_FLOAT,{1,0},D3D11_USAGE_STAGING,0,D3D11_CPU_ACCESS_READ};ComPtr<ID3D11Texture2D> stage;ok(dev->CreateTexture2D(&st,nullptr,&stage),"stage");
  vector<float> px(4ull*W*H),out;float scale=1;{auto i=red.cbs.begin();for(;i!=red.cbs.end();++i){auto v=i->v.find("_ExposureParams2");if(v!=i->v.end())memcpy(&scale,&i->data[v->second.first+8],4);}}
  float mult=1.f/(scale*(float)pow(2.0,ev));int last=-1;float lastMult=-1;
  for(int f=0;f<h[3];f++){int im;float dt;memcpy(&im,p,4);memcpy(&dt,p+4,4);p+=8;
    if(im!=last||mult!=lastMult){const float*s=img[im];for(size_t i=0;i<(size_t)W*H;i++){px[4*i]=px[4*i+1]=px[4*i+2]=s[i]*mult;px[4*i+3]=1;}ctx->UpdateSubresource(color.t.Get(),0,nullptr,px.data(),W*16,0);last=im;lastMult=mult;}
    float d[4]={dt,1/dt,dt,1/dt};red.set("unity_DeltaTime",d,false);
    UINT zero[4]={};ctx->ClearUnorderedAccessViewUint(hu.Get(),zero);
    Tex&prev=e[f&1],&next=e[1-(f&1)];ID3D11UnorderedAccessView*nu=nullptr;ID3D11ShaderResourceView*ns=nullptr;
    gen.bind();gen.smp(smp.Get());gen.srv("_SourceTexture",color.s.Get());gen.srv("_PreviousExposureTexture",prev.s.Get());gen.uav("_HistogramBuffer",hu.Get());
    ctx->Dispatch((W/2+15)/16,(H/2+7)/8,1);gen.uav("_HistogramBuffer",nu);gen.srv("_PreviousExposureTexture",ns);
    red.bind();red.smp(smp.Get());red.srv("_HistogramBuffer",hs.Get());red.srv("_PreviousExposureTexture",prev.s.Get());red.srv("_ExposureCurveTexture",curve.s.Get());red.uav("_OutputTexture",next.u.Get());
    ctx->Dispatch(1,1,1);red.uav("_OutputTexture",nu);red.srv("_HistogramBuffer",ns);red.srv("_PreviousExposureTexture",ns);
    ctx->CopyResource(stage.Get(),next.t.Get());D3D11_MAPPED_SUBRESOURCE m;ok(ctx->Map(stage.Get(),0,D3D11_MAP_READ,0,&m),"map");float v[2];memcpy(v,m.pData,8);ctx->Unmap(stage.Get(),0);out.push_back(v[0]);out.push_back(v[1]);mult=v[0];}
  FILE*o=nullptr;if(fopen_s(&o,a[4],"wb")||!o)return 2;fwrite(out.data(),4,out.size(),o);fclose(o);printf("frames %d\n",h[3]);return 0;}
