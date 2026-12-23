using System;
using System.IO;
using Astra.ControlCenter;
using PhoenixUltraGI;
enum GameStateEnum{Playing}
enum WorldLoadStateEnum{Playing}
namespace UnityEngine {
 static class Debug {public static void LogWarning(string s){} public static void LogException(Exception e){}}
 static class Time {public static double realtimeSinceStartupAsDouble;public static int frameCount=>0;}
 class WorldScript {public static WorldScript instance;public LocalPlayerScript localPlayerInstance;}
 class LocalPlayerScript {public int CurrentRoomID;}
 class SurvivalAtmospherics {public static float mrLerpedDepth;}
 class SunControl {public static SunControl instance;public float CurrentIntensity;}
}
namespace PhoenixUltraGI{
 public sealed partial class NativeObserver{
  enum GiStatus{Active};GiStatus IndicatorStatus;bool failed,giEnabled,statsSoon,registered; const string Prefix="",IndicatorTitle="",IndicatorDetail="";
  bool Allowed(object w)=>true;
  GiSettings settings=new(); GiApplied applied;
  int cmpConfirmations; uint[] cmpStats,gpuStats; double confirmedAt,cmpAt;
  string CompareVerdict(uint[] s)=>""; string StatsText(uint[] s)=>"";string CompareText(uint[] s)=>"";
  void ToggleGi()=>giEnabled=!giEnabled;
  void StopObserver(string reason){}
  void Log(string s){}
 }
}
class Check{
 static int count;
 static void Must(bool v){if(!v)throw new Exception("check "+(count+1));count++;}
 static void Main(){
  foreach(int native in new[]{3840,2160,1919})
  foreach(float scale in new[]{1f,.95f,.85f,1f}){
   int a=(int)Math.Ceiling(native*scale);
   Must(GiViewport.Axis(a,a,native,scale,true));
   Must(!GiViewport.Axis(a,a-1,native,scale,true));
   Must(!GiViewport.Axis(a+1,a+1,native,scale,true));
   foreach(int mode in new[]{0,1,2})
    Must(InferSSD.PhoenixUltraGI.Shaders.PhoenixShaderContract.GiTraceExtent(a,mode)<=InferSSD.PhoenixUltraGI.Shaders.PhoenixShaderContract.GiTraceExtent(native,mode));
  }
  Must(!GiViewport.Axis(3840,3840,3840,float.NaN,true));
  Must(GiViewport.Axis(3840,3840,3840,.95f,false));
  var dir=Directory.CreateTempSubdirectory();
  try{
   string Gate(float bg,float fade=0,bool loading=false,bool teleport=false)=>VisibilityRules.Evaluate(new VisibilityInput(
       GameStateEnum.Playing,WorldLoadStateEnum.Playing,true,true,loading,false,true,true,0,fade,bg,teleport,null,null));
   Must(Gate(0)==null); Must(Gate(1)==null); Must(Gate(float.NaN)=="FadeBackground");
   Must(Gate(0,.1f)=="FadeIntensity");Must(Gate(0,0,true)=="LoadingScreen");Must(Gate(0,0,false,true)=="Teleport");
   var f=Path.Combine(dir.FullName,"gi-034.cfg");
   var m=new NativeObserver();m.Connect(dir.FullName);
   var p=m.Parameters;
   // 0.3.12 rows: 0 GI Enabled, 1 GI Intensity, 2 Trace Distance, 3 GI Quality (level index), 4 GI Resolution (mode),
   // 5 GI Softness, 6 GI Stability, 7..10 information. The GI View selector moved to the Diagnostics rows.
   var d=((IDiagnosticRows)m).DiagnosticRows; var v=d[0];
   Must(Integration.Additional==m && p.Count==11 && d.Count==2 && v.Name=="GI View" && d[1].Diagnostic && !v.Diagnostic);
   foreach(var q in p) Must(q.Name!="GI View");
   Must(p[5].Name=="GI Softness" && p[6].Name=="GI Stability" && p[7].Diagnostic && p[10].Diagnostic);
   Must(p[0].Read().Value==0 && p[1].Read().Value==10 && p[2].Read().Value==16 && p[3].Read().Value==0 && p[4].Read().Value==0 && p[5].Read().Value==50 && p[6].Read().Value==50 && v.Read().Value==0);
   Must(p[3].Format(p[3].Native())=="8 rays" && p[3].Format(5)=="128 rays" && p[4].Format(0)=="50%" && p[4].Format(1)=="75%" && p[4].Format(2)=="100%" && p[5].Format(50)=="50%");
   Must(p[5].Min==0 && p[5].Max==100 && p[6].Min==0 && p[6].Max==100 && v.Max==5 && v.Cycle);
   for(int i=0;i<7;i++){p[i].Set(-999);Must(p[i].Read().Value==p[i].Min);p[i].Set(999);Must(p[i].Read().Value==p[i].Max);p[i].ResetOne();Must(p[i].Read().Value==p[i].Native());}
   v.Set(-999);Must(v.Read().Value==0);v.Set(999);Must(v.Read().Value==5);v.ResetOne();Must(v.Read().Value==0);
   Must(p[3].Max==5 && p[4].Max==2);
   for(int i=0;i<7;i++) Must(p[i].Tooltip!=null && p[i].Tooltip().Length>0 && p[i].Tooltip().Length<=48);
   for(int i=0;i<=5;i++){v.Set(i);Must(v.Tooltip().Length>0 && v.Tooltip().Length<=48 && d[1].Read().Applied==v.Tooltip());}
   v.Set(0);Must(v.Tooltip()=="Gameplay: native image + GI"); v.Set(2); Must(v.Tooltip()=="Exactly what GI adds in Normal"); v.Set(5); Must(v.Tooltip()=="Native smoothness: bright = sharp highlights");
   Must(v.Format(5)=="Smooth" && v.Format(2)=="Delta" && v.Format(0)=="Normal");
   v.Set(0);Must(m.Status=="GI OFF");p[0].Set(1);Must(m.Status=="GI starting");v.Set(2);Must(m.Status=="Diagnostic view Delta active (Diagnostics)");p[0].Set(0);v.Set(0);
   p[0].Set(1);p[1].Set(13);p[2].Set(7);p[3].Set(1);p[4].Set(2);p[5].Set(30);p[6].Set(80);v.Set(2);
   m.Disconnect(); Must(Integration.Additional==null);
   // The GI view is never stored: the next session starts in Normal.
   Must(File.ReadAllText(f)=="1|1|13|7|12|100|30|80");
   m=new NativeObserver();m.Connect(dir.FullName);p=m.Parameters;v=((IDiagnosticRows)m).DiagnosticRows[0];
   Must(p[0].Read().Value==1 && p[1].Read().Value==13 && p[2].Read().Value==7 && p[3].Read().Value==1 && p[4].Read().Value==2 && p[5].Read().Value==30 && p[6].Read().Value==80 && v.Read().Value==0);
   p[2].ResetOne();Must(p[1].Read().Value==13 && p[2].Read().Value==16 && p[4].Read().Value==2);
   p[4].ResetOne();Must(p[4].Read().Value==0 && p[3].Read().Value==1);
   p[5].ResetOne();Must(p[5].Read().Value==50 && p[6].Read().Value==80);
   p[6].ResetOne();Must(p[6].Read().Value==50 && p[5].Read().Value==50);
   p[5].Set(10);p[6].Set(0);
   m.RestoreDefaults();Must(p[5].Read().Value==50 && p[6].Read().Value==50 && v.Read().Value==0);m.Disconnect();Must(File.ReadAllText(f)=="1|0|10|16|8|50|50|50");
   File.WriteAllText(f,"1|1|999|7|8");m=new NativeObserver();m.Connect(dir.FullName);Must(m.Parameters[0].Read().Value==0);m.Disconnect();
   // 0.3.9 files (five fields, rays 4 / 8 / 12) still load; resolution stays 50 %, Softness / Stability default.
   File.WriteAllText(f,"1|1|13|7|12");m=new NativeObserver();m.Connect(dir.FullName);p=m.Parameters;
   Must(p[0].Read().Value==1 && p[3].Read().Value==1 && p[4].Read().Value==0 && p[5].Read().Value==50 && p[6].Read().Value==50);m.Disconnect();
   File.WriteAllText(f,"1|1|10|16|4");m=new NativeObserver();m.Connect(dir.FullName);Must(m.Parameters[3].Read().Value==0 && m.Parameters[0].Read().Value==1);m.Disconnect();
   // 0.3.10 / 0.3.11 files (six fields) load with the default Softness / Stability.
   File.WriteAllText(f,"1|1|10|16|128|75");m=new NativeObserver();m.Connect(dir.FullName);p=m.Parameters;
   Must(p[3].Read().Value==5 && p[4].Read().Value==1 && p[5].Read().Value==50 && p[6].Read().Value==50);m.Disconnect();
   File.WriteAllText(f,"1|1|10|16|8|60");m=new NativeObserver();m.Connect(dir.FullName);Must(m.Parameters[0].Read().Value==0 && m.Parameters[4].Read().Value==0);m.Disconnect();
   File.WriteAllText(f,"1|1|10|16|129|50");m=new NativeObserver();m.Connect(dir.FullName);Must(m.Parameters[0].Read().Value==0);m.Disconnect();
   // 0.3.12 eight-field files: 0 % is valid (the 0.3.11 result); out of range, malformed or seven fields reject the file.
   File.WriteAllText(f,"1|1|10|16|64|100|0|0");m=new NativeObserver();m.Connect(dir.FullName);p=m.Parameters;
   Must(p[0].Read().Value==1 && p[3].Read().Value==4 && p[5].Read().Value==0 && p[6].Read().Value==0);m.Disconnect();
   File.WriteAllText(f,"1|1|10|16|64|100|101|50");m=new NativeObserver();m.Connect(dir.FullName);Must(m.Parameters[0].Read().Value==0 && m.Parameters[5].Read().Value==50);m.Disconnect();
   File.WriteAllText(f,"1|1|10|16|64|100|50|-1");m=new NativeObserver();m.Connect(dir.FullName);Must(m.Parameters[0].Read().Value==0 && m.Parameters[6].Read().Value==50);m.Disconnect();
   File.WriteAllText(f,"1|1|10|16|64|100|50");m=new NativeObserver();m.Connect(dir.FullName);Must(m.Parameters[0].Read().Value==0);m.Disconnect();
   File.WriteAllText(f,"1|1|10|16|64|100|5x|50");m=new NativeObserver();m.Connect(dir.FullName);Must(m.Parameters[0].Read().Value==0);m.Disconnect();
   // 0.3.14: during Live Tuning no GI settings file is written; afterwards the pending change is saved.
   File.WriteAllText(f,"1|1|10|16|64|100|50|50");m=new NativeObserver();m.Connect(dir.FullName);
   Astra.ControlCenter.SaveHold.On=true;m.Parameters[1].Set(20);m.Disconnect();Must(File.ReadAllText(f)=="1|1|10|16|64|100|50|50");
   Astra.ControlCenter.SaveHold.On=false;m.Disconnect();Must(File.ReadAllText(f)=="1|1|20|16|64|100|50|50");
   // 0.3.17: the seven settings that Share Settings may read and change, and the immediate save an import needs.
   File.WriteAllText(f,"1|0|10|16|8|50|50|50");m=new NativeObserver();m.Connect(dir.FullName);
   var share=new System.Collections.Generic.List<ShareItem>(m.ShareItems());int[] want={1,80,2,5,2,0,100};
   Must(share.Count==7 && !share.Exists(i=>i.Label=="GI View" || i.Scope!=ShareScope.Gi || i.Optional));
   for(int i=0;i<7;i++){share[i].Set(want[i]);Must(share[i].Get()==want[i]);}
   Must(m.SaveNow() && File.ReadAllText(f)=="1|1|80|2|128|100|0|100" && m.SaveNow());
   share[1].Set(30);Astra.ControlCenter.SaveHold.On=true;Must(!m.SaveNow() && File.ReadAllText(f)=="1|1|80|2|128|100|0|100");Astra.ControlCenter.SaveHold.On=false;
   using(var hold=new FileStream(f,FileMode.Open,FileAccess.Read,FileShare.Read))Must(!m.SaveNow());
   Must(m.SaveNow() && File.ReadAllText(f)=="1|1|30|2|128|100|0|100");m.Disconnect();
   Console.WriteLine($"PASS {count} integrated adapter checks (Unity stubs)");
  }finally{dir.Delete(true);}
 }
}
