$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$world=Get-Content GI/World.cs -Raw
$contract=Get-Content PhoenixUltraGI/Editor/PhoenixShaderContract.cs -Raw
$stub=@"
using System;
using System.Collections.Generic;
using C=InferSSD.PhoenixUltraGI.Shaders.PhoenixShaderContract;
public struct Vector4 { public float x,y,z,w;public Vector4(float a,float b,float c,float d){x=a;y=b;z=c;w=d;} }
public static class CubeHelper {
 public static bool[] mabIsCubeTypeSolid={false,false,true},mabIsCubeTypeTransparent={},mabIsCubeTypeGlass={},mabIsCubeTypeHollow={},mabHasObject={};
}
public class Stage { public ushort RangeMinimum=4,RangeMaximum=6; }
public class Val { public ushort Value=8; }
public class Entry { public List<Stage> Stages=new(){new Stage()}; public List<Val> Values=new(){new Val()}; }
public static class TerrainData {
 public static Entry[] mEntries=new Entry[16];
 public static ushort GetDefaultValue(ushort t)=>0;
 public static int GetTopTexture(int t,ushort v)=>0;
 public static int GetBottomTexture(int t,ushort v)=>3;
 public static int GetSideTexture(int t,ushort v)=>v==8?2:v>=4 && v<=6?1:0;
}
public struct CubeData { public ushort mValue; }
public class Segment {
 public long baseX,baseY,baseZ; public bool mbInitialGenerationComplete=true,mbIsEmpty=true,mbDestroyed,IsRetiring;
 public CubeData[] maCubeData; public ushort[] maCubes;
}
public class WorldFrustrum {
 public int mnLoadDim=10,mnLoadDimSquare=100; public long mArrayOffsetX,mArrayOffsetY,mArrayOffsetZ;
 public Segment[] maSegments=new Segment[1000];
}
"@
$run=@"
}
public class Replay {
 static int tests;
 static void Check(bool v){if(!v)throw new Exception("test "+(tests+1)); tests++;}
 public static int Run(){
  TerrainData.mEntries[2]=new Entry();
  Check(Palette.Build(2044,4088,out var rect,out var flags,out _,out _,out _,out var map)==null);
  for(ushort val=0;val<11;val++){
   int tile=TerrainData.GetSideTexture(2,val);
   ushort slot=map.Resolve(2,new[]{new CubeData{mValue=val}},0);
   // 0.3.7: v counted from the bottom of the texture, rows of TerrainUVCoord from the top of the image.
   Check(flags[slot]==flags[2] && Math.Abs(rect[3*slot+1].x-(tile%14*146+9)/2044f)<1e-6 && Math.Abs(rect[3*slot+1].y-(4088-(tile/14*146+9)-128)/4088f)<1e-6 && Math.Abs(rect[3*slot+1].w-128/4088f)<1e-6);
  }
  var f=new WorldFrustrum();
  for(int i=0;i<1000;i++)f.maSegments[i]=new Segment{baseX=i%10*16,baseY=i/100*16,baseZ=i/10%10*16};
  var s=f.maSegments[444];s.mbIsEmpty=false;
  s.maCubeData=new CubeData[4096];s.maCubes=new ushort[4096]; Array.Fill(s.maCubes,(ushort)1);
  s.maCubes[1]=2;s.maCubeData[1].mValue=8;
  var v=new Variants(16);v.table[2]=new (ushort,ushort)[]{(0,2),(8,15),(9,2)};v.reserved[15]=true;
  Check(v.Resolve(15,null,0)==0);
  var w=new VoxelWindow(v);
  double time=0;
  void Commit(int x){
   time+=1;
   for(int i=0;i<8;i++)Check(w.Step(f,x,64,64,time)==(i==7));
  }
  ushort Read(){int i=C.GiLinear(65-(int)w.OriginX,64,64);return (ushort)(w.Packed[i/2]>>16);}
  Commit(64);Check(Read()==15);Check(!w.GeometryChanged);
  Check(!w.RefreshNear(f,64,64,64));
  s.maCubes[1]=1;Check(w.RefreshNear(f,64,64,64) && Read()==1);
  s.maCubes[1]=2;Check(w.RefreshNear(f,64,64,64) && Read()==15);
  Commit(80);Check(Read()==15);Check(!w.GeometryChanged);
  s.maCubeData[1].mValue=9;Commit(80);Check(Read()==2 && w.GeometryChanged);
  s.maCubes[1]=1;Commit(80);Check(Read()==1 && w.GeometryChanged);
  s.IsRetiring=true;Commit(64);Check(Read()==0 && w.GeometryChanged);
  Commit(64);Check(!w.GeometryChanged);
  Check(C.CapabilityKernels.Length==C.KernelThreadGroups.Length && C.Kernel("PhxGiDirect")>=0 && C.Kernel("PhxGiGather")>=0 && C.Kernel("PhxGiBounce")<0 && C.Kernel("PhxGiInject")<0);
  return tests;
 }
}
}
"@
Add-Type -TypeDefinition ($stub+[Environment]::NewLine+$contract+[Environment]::NewLine+$world.Substring($world.IndexOf('namespace PhoenixUltraGI')).Split('        internal static Texture Atlas')[0]+$run)
"PASS $([PhoenixUltraGI.Replay]::Run()) synthetic world checks"
