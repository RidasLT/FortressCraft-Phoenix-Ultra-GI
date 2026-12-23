using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Astra.ControlCenter;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

static partial class EyeTests
{
    static int pass, fail;
    static void Check(bool ok,string name,string detail="")
    {
        if(ok)pass++;else fail++;
        Console.WriteLine((ok?"PASS ":"FAIL ")+name+(detail==""?"":"  "+detail));
    }
    static string F(double v)=>v.ToString("0.###",System.Globalization.CultureInfo.InvariantCulture);
    static Camera cam=new();
    static Exposure Stack=>HDCamera.current.exposure;

    static int Main(string[] args)
    {
        if(args.Length==5 && args[0]=="serve")return Serve(args);
        string dir=Directory.CreateTempSubdirectory("eye").FullName;
        try
        {
            // Arguments: cpu | gpu <1..5> <folder built by Gpu/Exposure.ps1>. The parts are independent processes (Run.ps1).
            if(args.Length==1 && args[0]=="cpu"){Model();Guard(); Binding(Path.Combine(dir,"bind")); Live(Path.Combine(dir,"live"));}
            else if(args.Length==1 && args[0]=="vision"){VisionRules();VisionBinding(Path.Combine(dir,"vision"));}
            else if(args.Length==4 && args[0]=="lut")VisionGpu(args[1],args[2],args[3],Path.Combine(dir,"lut"));
            else if(args.Length==3 && args[0]=="gpu")Gpu(int.Parse(args[1]),args[2],Path.Combine(dir,"gpu"));
            else throw new ArgumentException("cpu | vision | gpu <1..5> <folder> | lut <variant> <folder> <exposure folder>");
        }
        finally{Directory.Delete(dir,true);}
        Console.WriteLine($"TOTAL pass={pass} fail={fail}");
        return fail==0?0:1;
    }

    // serve <folder> <before.png> <after.png> <seconds>: the production session class in a 60 Hz loop, for tools/PhoenixLive/Test.ps1.
    static int Serve(string[] a)
    {
        int gi=80;var w=Stopwatch.StartNew();double marked=-1;double Now()=>w.Elapsed.TotalSeconds;string I(double v)=>v.ToString("0.####",System.Globalization.CultureInfo.InvariantCulture);
        var map=new Dictionary<string,Parameter>{["gi.intensity"]=new Parameter("GI Intensity",()=>new Reading(true,true,gi,""),v=>gi=v,"",0,80)};
        string Trace(){double ev=marked<0?-5:-5-2*(1-Math.Pow(2,-(Now()-marked)*EyeModel.Speed(3)));return string.Join(",",I(Now()),"1",I(ev),"1","12.5");}
        var s=new LiveSession(a[1],()=>map,f=>File.Copy(gi==80?a[2]:a[3],f),()=>"frame=1\n","time,frame,ev,multiplier,gpu_ms",Trace,x=>{if(x=="live mark enter")marked=Now();});
        s.Arm(true);s.Begin(Now(),"test");double end=double.Parse(a[4]);
        while(s.Active && Now()<end){s.Tick(Now());System.Threading.Thread.Sleep(16);}
        s.Stop("end");return 0;
    }

    static void Model()
    {
        Console.WriteLine("--- 1. target model");
        bool same=true,mono=true,cap=true,never=true,free=true;
        foreach(float comp in new[]{-5f,-3,0,2,4,5})
        foreach(float s in new[]{0f,.25f,.5f,1})
        foreach(float b in new[]{0f,1,2,4})
        {
            float before=float.NegativeInfinity;
            for(float a=-10;a<=12;a+=.05f)
            {
                float native=Math.Clamp(a-comp,-5,0),t=EyeModel.Target(a,comp,-5,0,s,b);
                if((s==0 || b==0 || a>=-5) && t!=native)same=false;
                if(t<before-1e-5)mono=false; before=t;
                if(t<-5-b-1e-5)cap=false; if(t>native)never=false;
                if(Math.Abs((native-t)-(-5-EyeModel.Target(a,5,-5,0,s,b)))>1e-4 && a<=0)free=false; // boost does not depend on compensation
            }
        }
        Check(same,"above the game's dark limit, or with strength / boost 0, the target is the native one");
        Check(mono,"a darker scene never gets less exposure");
        Check(cap,"extra brightness never exceeds Maximum Dark Boost");
        Check(never,"the image is never darker than native");
        Check(free,"the boost is independent of Exposure comp.");
        Check(Math.Abs(EyeModel.Target(-8,0,-5,0,.5f,2)+6.5f)<1e-5,"3 EV below the limit at 50 % gives 1.5 EV");
        Check(Math.Abs(Math.Log2(10)/.1-33.2)<.1 && Math.Abs(EyeModel.Speed(3)-1.1073f)<1e-3,"native light to dark speed 0.1 means 33 s to 90 %; 3 s needs 1.107");
    }

    static Parameter Row(GraphicsPanel p,string name)=>p.Pages(Array.Empty<ISection>()).SelectMany(t=>t.Parameters).Single(x=>x.Name==name);
    static void Frame(GraphicsPanel p,Action inside=null){Time.frameCount++;Time.Now+=Time.deltaTime;p.Begin(cam);inside?.Invoke();p.End();}

    static void Binding(string dir)
    {
        Console.WriteLine("--- 2. production menu binding and restoration");
        HDCamera.current=new HDCamera();
        var p=new GraphicsPanel(dir);
        var native=Stack.All();
        bool Restored()=>native.SequenceEqual(Stack.All());
        var on=Row(p,"Eye Adaptation");var strength=Row(p,"Adaptation Strength");var boost=Row(p,"Maximum Dark Boost");var dark=Row(p,"Light to Dark Time");var light=Row(p,"Dark to Light Time");
        Check(!on.Read().Supported,"rows hidden before a camera is sampled");
        bool untouched=false;
        Frame(p,()=>untouched=Restored());
        Check(untouched && on.Read().Supported && on.Read().Value==0,"OFF by default and OFF writes nothing");
        Check(strength.Read().Value==50 && boost.Read().Value==20 && dark.Read().Value==30 && light.Read().Value==10 && boost.Display(20)=="2.0 EV" && dark.Display(30)=="3.0 s" && strength.Display(50)=="50%","defaults 50 %, 2.0 EV, 3.0 s, 1.0 s");
        strength.Set(80);Check(strength.Read().Value==50 && !strength.Read().Enabled,"sliders are locked while OFF");
        on.Set(1);strength.Set(80);
        bool applied=false;
        Frame(p,()=>applied=Stack.mode.value==ExposureMode.AutomaticHistogram && Stack.histogramUseCurveRemapping.value && Stack.adaptationMode.value==AdaptationMode.Progressive &&
            Math.Abs(Stack.adaptationSpeedLightToDark.value-EyeModel.Speed(3))<1e-6 && Math.Abs(Stack.adaptationSpeedDarkToLight.value-EyeModel.Speed(1))<1e-6 &&
            Math.Abs(Stack.limitMinCurveMap.value.Evaluate(0)+EyeModel.Lag)<.1f && Math.Abs(Stack.limitMinCurveMap.value.Evaluate(-10)+7+EyeModel.Lag)<.1f && Stack.limitMaxCurveMap.value.Evaluate(0)==0 && Stack.histogramPercentages.value.x==10);
        Check(applied,"ON applies the histogram pass, times and limits");
        Check(Restored(),"every exposure value and curve reference is restored after the camera");
        int made=AnimationCurve.Created;for(int i=0;i<50;i++)Frame(p);
        Check(made==AnimationCurve.Created && Restored(),"no curve is rebuilt while nothing changes");
        Row(p,"Exposure comp.").Set(40);
        float curve=0,comp=0;Frame(p,()=>{curve=Stack.curveMap.value.Evaluate(-2);comp=Stack.compensation.value;});
        Check(comp==4 && Math.Abs(curve-comp+5)<.2f,"Exposure comp. is applied once and seen by the curve",$"comp={F(comp)} target={F(curve-comp)}");
        foreach(var q in new[]{(strength,0,100,50),(boost,0,40,20),(dark,5,100,30),(light,1,50,10)})
        {
            q.Item1.Set(-999);bool lo=q.Item1.Read().Value==q.Item2;q.Item1.Set(999);bool hi=q.Item1.Read().Value==q.Item3;q.Item1.ResetOne();
            Check(lo && hi && q.Item1.Read().Value==q.Item4 && q.Item1.Tooltip().Length<=48,q.Item1.Name+": range, single reset and tooltip length",q.Item1.Tooltip().Length+" chars");
        }
        Check(on.Tooltip().Length<=48 && Restored(),"switch tooltip length");
        strength.Set(70);dark.Set(45);p.Save();
        string eye=Path.Combine(dir,"eye-v1.cfg"),old=Path.Combine(dir,"graphics-v3.cfg");
        Check(File.ReadAllLines(eye).Length==3 && !File.ReadAllText(old).Contains("Eye") && File.ReadAllText(old).Contains("Exposure comp.=40"),"own settings file; graphics-v3.cfg stays readable by 0.3.13");
        p.Release();Check(Restored(),"release restores");
        p=new GraphicsPanel(dir);Frame(p);
        Check(Row(p,"Eye Adaptation").Read().Value==1 && Row(p,"Adaptation Strength").Read().Value==70 && Row(p,"Light to Dark Time").Read().Value==45 && Row(p,"Dark to Light Time").Read().Value==10,"settings persist");
        Row(p,"Eye Adaptation").Set(0);bool off=false;Row(p,"Exposure comp.").ResetOne();Frame(p,()=>off=Restored());
        Check(off,"switching OFF gives the exact native exposure settings");
        Row(p,"Eye Adaptation").Set(1);p.Reset();Frame(p,()=>off=Restored());
        Check(off && Row(p,"Eye Adaptation").Read().Value==0 && Row(p,"Adaptation Strength").Read().Value==50 && File.ReadAllText(eye)=="","Restore Defaults resets Eye Adaptation");
        Row(p,"Eye Adaptation").Set(1);
        foreach(var m in new[]{ExposureMode.Fixed,ExposureMode.UsePhysicalCamera,ExposureMode.CurveMapping})
        {
            Stack.mode.value=m;bool kept=false;Frame(p,()=>kept=Stack.mode.value==m && Stack.adaptationSpeedLightToDark.value==.1f);
            Check(kept && !Row(p,"Eye Adaptation").Read().Supported,"not offered for exposure mode "+m);
        }
        Stack.mode.value=ExposureMode.Automatic;HDCamera.current.frameSettings.on=false;Frame(p);
        Check(!Row(p,"Eye Adaptation").Read().Supported,"not offered when the camera has no exposure control");
        HDCamera.current.frameSettings.on=true;
        p.Begin(cam);Stack.adaptationSpeedLightToDark.value=.7f;p.End();
        Check(Stack.adaptationSpeedLightToDark.value==.7f,"a foreign write during the frame wins");
        Stack.adaptationSpeedLightToDark.value=.1f;
    }

    static void Live(string root)
    {
        Console.WriteLine("--- 3. live tuning session");
        Directory.CreateDirectory(root);
        int gi=80,eyeOn=1;int? comp=40;bool enabled=true;
        var map=new Dictionary<string,Parameter>{
            ["gi.intensity"]=new Parameter("GI Intensity",()=>new Reading(true,true,gi,""),v=>gi=v,"",0,80),
            ["exposure.comp"]=new Parameter("Exposure comp.",()=>new Reading(true,true,comp??0,comp.HasValue?"Override":"Game"),v=>comp=v," EV",-50,50){ResetOne=()=>comp=null},
            ["eye.enabled"]=new Parameter("Eye Adaptation",()=>new Reading(true,enabled,eyeOn,""),v=>eyeOn=v)};
        var shots=new List<string>();var logs=new List<string>();
        LiveSession New()=>new(root,()=>map,s=>shots.Add(s+"|"+gi),()=>"frame=1\n","t,ev",()=>"1,-5",logs.Add);
        var s=New();double t=100;int n=0;
        string Cmd=Path.Combine(root,"command.txt"),State=Path.Combine(root,"state.txt");
        void Send(string x){File.WriteAllText(Cmd,"id="+(++n)+"\n"+x);}
        void Run(double seconds){for(double e=t+seconds;t<e;)s.Tick(t+=1/60.0);}
        string Get(string key)=>File.ReadAllLines(State).First(l=>l.StartsWith(key+"=")).Substring(key.Length+1);
        Send("set gi.intensity=10");Run(1);
        Check(gi==80 && File.Exists(Cmd) && !File.Exists(State),"OFF by default: commands are not read");
        s.Begin(t,"a");Check(!s.Active,"cannot start without the owner's switch");
        s.Arm(true);Check(s.Armed && !s.Active && !SaveHold.On,"armed only");
        s.Begin(t,"a");Run(1);
        Check(s.Active && !s.Armed && SaveHold.On && gi==80,"starts on menu close, holds settings files, drops an older command");
        Send("shot before\nset gi.intensity=15\nset exposure.comp=0\nwait 1\nshot after\n");Run(.3);
        Check(Get("result")=="running" && Get("id")=="1" == false && shots.Count==1,"sequence runs step by step",Get("id"));
        Run(3);
        Check(shots.Count==2 && shots[0].EndsWith("001-before.png|80") && shots[1].EndsWith("002-after.png|15") && comp==0 && Get("result")=="done","automatic before / after pictures around a change");
        Check(File.ReadAllText(Path.Combine(s.Folder,"001-before.txt")).Contains("gi.intensity=80") && File.ReadAllText(Path.Combine(s.Folder,"002-after.txt")).Contains("gi.intensity=15"),"each picture documents all parameters");
        Send("restore");Run(1);Check(gi==80 && comp==40 && Get("result")=="done","restore");
        foreach(var bad in new[]{"set gi.intensity=81","set gi.intensity=-1","set gi.other=1","set gi.intensity=1.5","set gi.intensity=10\nset nope=1","shot ../x","shot a b","shot C:\\x","wait 0","wait 31","run calc","stop now","",string.Join("\n",Enumerable.Repeat("ping",25)),new string('x',3000)})
        {
            Send(bad);Run(.5);
            if(gi!=80 || comp!=40 || shots.Count!=2 || !Get("result").StartsWith("rejected"))Check(false,"rejected as a whole: "+bad.Substring(0,Math.Min(40,bad.Length)),Get("result"));else pass++;
        }
        Console.WriteLine("PASS 15 invalid commands rejected without any change");
        enabled=false;Send("set eye.enabled=0\nset gi.intensity=20");Run(.5);
        Check(Get("result").StartsWith("refused") && gi==80,"a disabled row refuses and ends the sequence");enabled=true;
        Send("wait 5\nset gi.intensity=20");Run(.5);Send("set gi.intensity=30");Run(.5);
        Check(Get("result")!="done" && gi==80,"busy while a sequence runs");
        Send("stop");Run(.3);Check(!s.Active && gi==80 && !SaveHold.On && Get("active")=="0","stop works during a sequence");
        comp=null;s.Arm(true);s.Begin(t,"b");Send("set gi.intensity=1\nset exposure.comp=-20\nset eye.enabled=0");Run(.5);
        Check(gi==1 && comp==-20 && eyeOn==0,"applied");
        File.WriteAllText(Path.Combine(root,"STOP"),"");double before=t;while(s.Active && t<before+5)s.Tick(t+=1/60.0);
        Check(gi==80 && comp==null && eyeOn==1 && t-before<=.25,"STOP file restores all, including 'game value' rows",F(t-before)+" s");
        s.Arm(true);s.Begin(t,"c");Send("set gi.intensity=3\nset eye.enabled=0");Run(.5);enabled=false;s.Stop("menu key");
        Check(gi==80 && eyeOn==1 && !s.Active,"menu key restores in the same call, also for locked rows");enabled=true;
        s.Arm(true);s.Begin(t,"d");Send("set gi.intensity=3");Run(.5);t+=601;s.Tick(t);
        Check(gi==80 && !s.Active,"idle session stops by itself");
        s.Arm(true);s.Begin(t,"g");Send("set gi.intensity=3");Run(.5);string stop=Path.Combine(root,"STOP");
        File.WriteAllText(stop,"");File.SetAttributes(stop,FileAttributes.ReadOnly);Run(.5);
        Check(gi==80 && !s.Active,"a STOP file that cannot be deleted still stops at once");
        File.SetAttributes(stop,FileAttributes.Normal);File.Delete(stop);
        {string blocked=Path.Combine(root,"file");File.WriteAllText(blocked,"");var x=new LiveSession(blocked,()=>map,_=>{},()=>"","t",()=>"",logs.Add);x.Arm(true);bool threw=false;
         try{x.Begin(t,"h");x.Tick(t+1);}catch{threw=true;}
         Check(!threw && !x.Active && !x.Armed && !SaveHold.On,"a file error at the start is logged and leaves everything unchanged");}
        // 0.3.15: switching windows. The owner's ON is kept when the menu closes because the game lost focus.
        s.MenuClosed("focus",t,"n0");Check(!s.Active && !SaveHold.On,"losing focus never starts a session that the owner did not switch on");
        foreach(string why in new[]{"user","focus"})
        {
            s.Arm(true);s.MenuClosed(why,t,"n-"+why);Check(s.Active && SaveHold.On && gi==80,"switched ON, menu closed by "+why+": the session starts");
            Send("set gi.intensity=20");Run(.5);
            for(int i=0;i<20;i++){s.Focus(i%2==1);Run(2);}
            Send("set gi.intensity=25");Run(.5);
            Check(s.Active && gi==25 && Get("active")=="1" && File.ReadAllText(Path.Combine(s.Folder,"trace.csv")).Contains("# window left") ,"20 window changes keep the session, its values and its commands");
            s.Stop("menu key");Check(gi==80 && !s.Active && !SaveHold.On && s.Ended,"NUM / still stops and restores");
            s.MenuClosed("user",t,"again");Check(!s.Active && !s.Ended,"no restart by itself after a stop");
            s.MenuClosed("focus",t,"again");Check(!s.Active,"nor when focus is lost later");
        }
        foreach(string why in new[]{"shutdown","game/camera gate","camera changed","input ownership","gameplay input","panel detached","module changed"})
        {
            s.Arm(true);s.MenuClosed(why,t,"x");bool off=!s.Active && !s.Armed;s.MenuClosed("focus",t,"x");
            Check(off && !s.Active,"menu closed by "+why+" cancels the switch");
        }
        s.Arm(true);s.MenuClosed("focus",t,"idle");Send("set gi.intensity=3");Run(.5);s.Focus(false);t+=601;s.Tick(t);
        Check(gi==80 && !s.Active,"the 10 minute idle stop also works in the background");
        s.Arm(true);s.Arm(false);s.Begin(t,"e");Check(!s.Active,"disarming works");
        int calls=0;map["gi.intensity"]=new Parameter("GI Intensity",()=>new Reading(true,true,gi,""),v=>{if(++calls==1)gi=v;else throw new Exception("x");},"",0,80);
        s=New();s.Arm(true);s.Begin(t,"f");Send("set gi.intensity=5\nset exposure.comp=7");Run(.5);s.Stop("test");
        Check(comp==null && !s.Active && !SaveHold.On,"one failing row does not block the others");
        Check(File.ReadAllLines(Path.Combine(root,"session-a","trace.csv")).Length>50 && !File.Exists(Path.Combine(root,"state.txt.tmp")),"exposure trace written");
        SaveHold.On=true;var g=new GraphicsState(Path.Combine(root,"held.cfg"),_=>{}){Dirty=true};g.Save();bool held=!File.Exists(Path.Combine(root,"held.cfg")) && g.Dirty;SaveHold.On=false;g.Save();
        Check(held && File.Exists(Path.Combine(root,"held.cfg")),"no settings file is written during a session");
    }

    // 0.3.16: EyeGuard. Samples arrive three frames late, as in the game.
    static void Guard()
    {
        Console.WriteLine("--- 1b. exposure guard");
        var lines=new List<string>();EyeGuard g=null;int f=0;double now=0;const float dt=1/50f;
        float dark=EyeModel.Speed(3),light=EyeModel.Speed(1);
        var wait=new Queue<(int f,float ev)>();
        void New(){lines.Clear();g=new EyeGuard(lines.Add);f=100;now=5;wait.Clear();}
        // One frame of the true HDRP order: read what the last frame wrote, decide, then write.
        float? Step(ref float ev,float target,bool reset=false,float? lose=null,int skip=0,float d=dt)
        {
            f+=1+skip;now+=d*(1+skip);wait.Enqueue((f,ev));
            var h=g.Frame(f,now,d,reset,dark,light,-9,0);
            if(wait.Count>3){var s=wait.Dequeue();g.Observe(s.f,s.ev);}
            if(lose is float x)ev=x;
            float s2=target>ev?light:dark;
            ev=h??(reset?target:Math.Max(target-EyeModel.Lag,ev+(target-ev)*(1-MathF.Pow(2,-d*s2))));
            return h;
        }
        New();float e=0;int held=0;
        for(int i=0;i<3000;i++)if(Step(ref e,(i/120)%3==0?0:(i/120)%3==1?-9:-6).HasValue)held++;
        Check(held==0 && lines.Count==0,"60 s of ordinary light changes, including 9 EV cuts, never trigger it");
        New();held=0;var rnd=new Random(4);e=-3;
        for(int i=0;i<6000;i++)if(Step(ref e,(float)(rnd.NextDouble()*-9),false,null,0,(float)(.004+rnd.NextDouble()*.09)).HasValue)held++;
        Check(held==0,"random targets at 10 to 250 fps never trigger it");
        New();e=-5.47f;for(int i=0;i<50;i++)Step(ref e,-5.47f);
        int bad=0;Step(ref e,-5.47f,false,0);while(e>-5.4f && bad<300){Step(ref e,-5.47f);bad++;}
        Check(bad<=5 && Math.Abs(e+5.47)<.05f && lines.Count==1 && lines[0].Contains("lost exposure history"),"lost history as seen live: exposure is back within 5 frames",$"{bad} frames; {string.Join(" / ",lines)}");
        New();e=-9;for(int i=0;i<50;i++)Step(ref e,-9);
        var h1=Step(ref e,0,true);Check(h1.HasValue && Math.Abs(e+9)<.05f,"HDRP reset at a room border keeps the exposure in the same frame",$"EV {F(e)}");
        float last=e;Step(ref e,0);Check(e>last,"and the next frame adapts on");
        foreach(float from in new[]{-9f,-2})
        {
            New();e=from;float to=from<-5?-1:-9;for(int i=0;i<50;i++)Step(ref e,from);
            for(int i=0;i<8;i++)Step(ref e,to);
            float b0=e;Step(ref e,to);float normal=e-b0;b0=e;Step(ref e,to,true);
            Check(Math.Abs(e-b0-normal)<.1f,"reset while adapting "+(to>from?"to light":"to dark")+": no step back",$"normal step {F(normal)}, in the reset frame {F(e-b0)} EV");
        }
        New();e=-6;for(int i=0;i<50;i++)Step(ref e,-6);Check(Step(ref e,-6,false,null,1).HasValue,"a frame without automatic exposure is followed by the last good value");
        New();e=-6;held=0;for(int i=0;i<50;i++)Step(ref e,-6);for(int i=0;i<200;i++)if(Step(ref e,-2,true).HasValue)held++;
        Check(held<=EyeGuard.Budget && Math.Abs(e+2)<.01f && lines.Count<=EyeGuard.Budget+1,"a reset in every frame is left to HDRP; exposure never freezes",$"held {held}, lines {lines.Count}");
        New();e=-6;for(int i=0;i<50;i++)Step(ref e,-6);now+=5;Check(!Step(ref e,-1,true).HasValue,"no old value is used after a long break (loading)");
        New();Check(!Step(ref e,-1,true).HasValue,"no value is invented before the first reading");
        New();e=-6;for(int i=0;i<50;i++)Step(ref e,-6);g.Clear();Check(!Step(ref e,-1,true).HasValue,"OFF or changed limits forget the exposure");
        New();for(int i=0;i<30;i++){e=-6;Step(ref e,-6);g.Observe(f,float.NaN);}Check(lines.Count==0,"invalid readings are ignored");
        for(int c=0;c<2;c++)foreach(float comp in new[]{0f,4,-3})
        {
            float s=c==0?.5f:1,b=c==0?2:4;var lo=EyeModel.Floor(comp,-5,0,s,b);bool below=true;
            var a=new AnimationCurve(lo.Select(k=>new Keyframe(k.Time,k.Value,0,0)).ToArray());
            foreach(var k in lo)if(k.Value>-EyeModel.Lag+1e-3f || k.Value< -5-b-EyeModel.Lag-1e-3f)below=false;
            Check(below,$"floor stays {EyeModel.Lag} EV under every target, comp {F(comp)} strength {F(s)} boost {F(b)}");
        }
    }
    // 0.3.16: return to light and history faults with Unity's kernels and the production binding in a closed loop.
    static void Return(GraphicsPanel p,int part,Action<int,int,int,int,int> set)
    {
        const float dt=1/60f;
        float T(float ev,int s,int b)=>EyeModel.Target(ev,0,-5,0,s/100f,b/10f);
        if(part==4)foreach(var (s,b) in new[]{(50,20),(100,40)})
        {
            set(0,s,b,30,10);
            // Walk out of the dark: the image brightens from -9.5 to +1 EV in 1.5 s, then daylight.
            var evs=Enumerable.Range(0,91).Select(i=>-9.5f+10.5f*i/90).ToList();var img=evs.Select(Flat).ToList();
            var walk=Repeat(0,30,dt).Concat(Enumerable.Range(0,91).Select(i=>(i,dt))).Concat(Repeat(90,240,dt)).ToList();
            var cut=Repeat(0,30,dt).Concat(Repeat(90,240,dt)).ToList();
            (float peak,float above3,float above1,float step,bool mono) Look((float mult,float ev)[] r,List<(int image,float dt)> q)
            {
                float peak=0,a3=0,a1=0,step=0;bool mono=true;
                for(int i=30;i<r.Length;i++){float over=T(evs[q[i].image],s,b)-r[i].ev;peak=Math.Max(peak,over);if(over>EyeModel.Lag+.2f)a3+=dt;if(over>1)a1+=dt;step=Math.Max(step,r[i].ev-r[i-1].ev);if(r[i].ev<r[i-1].ev-1e-3f)mono=false;}
                return (peak,a3,a1,step,mono);
            }
            string Text((float peak,float above3,float above1,float step,bool mono) v)=>$"peak {F(v.peak)} EV, over {EyeModel.Lag} EV {F(v.above3)} s, over 1 EV {F(v.above1)} s, largest step {F(v.step)} EV";
            float start=T(-9.5f,s,b);
            var n=Look(Simulate(p,start,img,walk),walk);var o=Look(Simulate(p,start,img,walk,-5-b/10f),walk);
            Check(n.peak<=EyeModel.Lag+.25f && n.above3==0 && n.mono && n.step<.5f,$"walking out, {s} % / {F(b/10f)} EV: no white-out and no jump",Text(n));
            Console.WriteLine("     0.3.15: "+Text(o));
            // The same way in 0.75 s (running out).
            var run=Repeat(0,30,dt).Concat(Enumerable.Range(0,46).Select(i=>(2*i,dt))).Concat(Repeat(90,240,dt)).ToList();
            n=Look(Simulate(p,start,img,run),run);o=Look(Simulate(p,start,img,run,-5-b/10f),run);
            Check(n.peak<=EyeModel.Lag+.25f && n.above3==0 && n.mono && n.step<.5f,$"running out, {s} % / {F(b/10f)} EV",Text(n));
            Console.WriteLine("     0.3.15: "+Text(o));
            n=Look(Simulate(p,start,img,cut),cut);o=Look(Simulate(p,start,img,cut,-5-b/10f),cut);
            Check(n.peak<=EyeModel.Lag+.25f && n.above1<=.6f && n.mono,$"sudden cut to daylight, {s} % / {F(b/10f)} EV",Text(n));
            Console.WriteLine("     0.3.15: "+Text(o));
            // Going into the dark and lamps below the bound must be exactly as before.
            var dark=Repeat(90,60,dt).Concat(Repeat(0,480,dt)).ToList();
            var x=Simulate(p,0,img,dark);var y=Simulate(p,0,img,dark,-5-b/10f);
            Check(x.Zip(y).All(v=>v.First.ev==v.Second.ev),"adaptation to the dark is bit-identical to 0.3.15");
            var lamp=new List<float[]>{Flat(-9),Flat(-7.2f)};var lq=Repeat(0,60,dt).Concat(Repeat(1,60,dt)).Concat(Repeat(0,60,dt)).ToList();
            x=Simulate(p,T(-9,s,b),lamp,lq);y=Simulate(p,T(-9,s,b),lamp,lq,-5-b/10f);
            Check(x.Zip(y).All(v=>v.First.ev==v.Second.ev),"a lamp that brightens the image by 1.8 EV: bit-identical to 0.3.15");
            float ra=MathF.Log2(Nits(-6)*x[^1].mult/(Nits(-9)*x[^1].mult));Check(Math.Abs(ra-3)<1e-4,"contrast between surfaces is unchanged");
        }
        if(part==5)
        {
            // The live event: scene EV -5.98 at 50 % / 2 EV, 48 fps, history lost at 0 EV.
            set(0,50,20,30,10);Time.deltaTime=1/48f;var one=new List<float[]>{Flat(-5.98f)};float at=T(-5.98f,50,20);
            var live=Simulate(p,0,one,Repeat(0,400,1/48f));int slow=Array.FindIndex(live,v=>v.ev<at+.5f);
            Console.WriteLine($"     without the guard: within 0.5 EV after {F(slow/48f)} s (live trace: 3.05 s)");
            (int frames,float worst) Run(bool reset,float ev0,List<float[]> img,float start)
            {
                var q=new Queue<(int,float)>();float ev=start;int off=0;float worst=0;
                for(int i=0;i<24;i++)
                {
                    float first=i==10 && !reset?ev0:ev;bool r=reset && i==10;
                    int id=Time.frameCount+1;q.Enqueue((id,ev));ExposureHistory.Flag=r;
                    // HDRP on a reset: previous exposure is the empty texture and adaptation is Fixed; Fixed ignores the previous value.
                    ev=Simulate(p,r?-.263f:first,img,Repeat(0,1,1/48f))[0].ev;ExposureHistory.Flag=false;
                    if(q.Count>3){var s=q.Dequeue();ExposureHistory.Sink(s.Item1,s.Item2);}
                    if(i>=10){worst=Math.Max(worst,Math.Abs(ev-start));if(Math.Abs(ev-start)>.5f)off++;}
                }
                return (off,worst);
            }
            var a=Run(false,0,one,live[^1].ev);
            Check(a.frames<=5,"lost history with the guard",$"wrong for {a.frames} frames ({F(a.frames*1000/48f)} ms) instead of {F(slow/48f)} s");
            Time.Now+=5;
            set(0,100,40,30,10);var dusk=new List<float[]>{Flat(-9)};float deep=T(-9,100,40);
            var c=Run(true,0,dusk,deep);Check(c.worst<.15f,"HDRP reset in the dark leaves the exposure alone",$"largest change {F(c.worst)} EV");
            Time.Now+=5;
            // Leaving a dark place through a room border: reset in the first bright frame.
            var q2=new Queue<(int,float)>();float e2=deep;var door=new List<float[]>{Flat(-9),Flat(-5)};var path=new List<float>();
            for(int i=0;i<40;i++){int id=Time.frameCount+1;q2.Enqueue((id,e2));bool r=i==10;ExposureHistory.Flag=r;
                e2=Simulate(p,r?-.263f:e2,door,new List<(int,float)>{(i<10?0:1,1/48f)})[0].ev;ExposureHistory.Flag=false;path.Add(e2);
                if(q2.Count>3){var s=q2.Dequeue();ExposureHistory.Sink(s.Item1,s.Item2);}}
            Check(Math.Abs(path[10]-path[9])<.1f && path[39]>path[10]+1,"room border with a reset: no jump in that frame, then adaptation",$"{F(path[9])} -> {F(path[10])} -> {F(path[11])} ... {F(path[39])} EV");
            Time.deltaTime=1/60f;
        }
    }

    // ---- Unity's compiled exposure kernels ----------------------------------------------------------------------
    const int W=512,H=288;
    static string kit,work;static int runs;
    static float Nits(float ev)=>MathF.Pow(2,ev)*12.5f/100;
    static float[] Flat(float ev){var a=new float[W*H];Array.Fill(a,Nits(ev));return a;}
    // Constants as in HDRenderPipeline.PrepareExposurePassData / PrepareExposureCurveData (17.2), read from the stack
    // while the production binding is applied.
    // oldFloor: the constant lower limit of 0.3.15, for comparison.
    static (float mult,float ev)[] Simulate(GraphicsPanel p,float firstEv,List<float[]> images,List<(int image,float dt)> frames,float? oldFloor=null)
    {
        string i=Path.Combine(work,$"in{++runs}.bin"),o=Path.Combine(work,$"out{runs}.bin");
        Frame(p,()=>{
            var e=Stack;var c=e.curveMap.value;float min=c[0].time,max=c[c.length-1].time,r=1/(max-min);
            var k=new List<(string,float[])>{
                ("_ExposureParams",new[]{e.compensation.value,min,max,0}),("_ExposureParams2",new[]{min,max,1.2f,12.5f}),
                ("_HistogramExposureParams",new[]{r,-min*r,e.histogramPercentages.value.x/100,e.histogramPercentages.value.y/100}),
                ("_AdaptationParams",new[]{e.adaptationSpeedLightToDark.value,e.adaptationSpeedDarkToLight.value,0,0}),
                ("_Variants",new[]{1f,0,(float)e.adaptationMode.value,2}),("_ScreenSize",new[]{W,H,1f/W,1f/H}),("_RTHandleScale",new[]{1f,1,1,1})};
            using var b=new BinaryWriter(File.Create(i));
            foreach(int v in new[]{W,H,images.Count,frames.Count,k.Count})b.Write(v);b.Write(firstEv);
            foreach(var (name,v) in k){var n=new byte[32];Encoding.ASCII.GetBytes(name,n);b.Write(n);foreach(float x in v)b.Write(x);}
            float step=(max-min)/127;
            for(int j=0;j<128;j++){float t=min+step*j;b.Write(c.Evaluate(t));b.Write(oldFloor??e.limitMinCurveMap.value.Evaluate(t));b.Write(e.limitMaxCurveMap.value.Evaluate(t));b.Write(0f);}
            foreach(var a in images){var raw=new byte[a.Length*4];Buffer.BlockCopy(a,0,raw,0,raw.Length);b.Write(raw);}
            foreach(var f in frames){b.Write(f.image);b.Write(f.dt);}
        });
        var psi=new ProcessStartInfo(Path.Combine(kit,"ExposureGpu.exe")){RedirectStandardOutput=true};
        foreach(string a in new[]{Path.Combine(kit,"KHistogramGen.dxbc"),Path.Combine(kit,"KHistogramReduce.dxbc"),i,o})psi.ArgumentList.Add(a);
        using var x=Process.Start(psi);string text=x.StandardOutput.ReadToEnd();x.WaitForExit();
        if(x.ExitCode!=0)throw new Exception("runner "+text);
        var d=File.ReadAllBytes(o);var res=new (float,float)[d.Length/8];
        for(int n=0;n<res.Length;n++)res[n]=(BitConverter.ToSingle(d,8*n),BitConverter.ToSingle(d,8*n+4));
        File.Delete(i);File.Delete(o);return res;
    }
    static List<(int,float)> Repeat(int image,int count,float dt)=>Enumerable.Repeat((image,dt),count).ToList();
    static float When((float mult,float ev)[] r,float from,float to,float dt)
    {for(int i=0;i<r.Length;i++)if(Math.Abs(r[i].ev-from)>=.9f*Math.Abs(to-from))return (i+1)*dt;return float.NaN;}

    static void Gpu(int part,string folder,string dir)
    {
        Console.WriteLine("--- 4. Unity HDRP 17.2 HistogramExposure.compute on the local GPU, fed by the production binding, part "+part);
        kit=folder;work=dir;Directory.CreateDirectory(dir);
        HDCamera.current=new HDCamera();
        var p=new GraphicsPanel(Path.Combine(dir,"cfg"));Frame(p);Row(p,"Eye Adaptation").Set(1);
        void Set(int comp,int s,int b,int dark=30,int light=10)
        {Row(p,"Exposure comp.").Set(comp);Row(p,"Adaptation Strength").Set(s);Row(p,"Maximum Dark Boost").Set(b);Row(p,"Light to Dark Time").Set(dark);Row(p,"Dark to Light Time").Set(light);}
        var evs=new[]{-10f,-9,-8,-7,-6,-5.5f,-5,-4.5f,-4,-3,-2,-1,0,1,2,4,6};
        var flats=evs.Select(Flat).ToList();
        // A 30 s step settles the adaptation. The meter has 128 bins, so a scene is known to one bin (0.174 EV);
        // the result must lie between the targets of the two neighbouring bins (+0.01 EV for the 128 texel curve).
        const float bin=(EyeModel.MeterMax-EyeModel.MeterMin)/128;
        var settle=new List<(int,float)>();for(int i=0;i<evs.Length;i++)settle.AddRange(Repeat(i,3,30));
        if(part==1)foreach(var c in new[]{(0,50,20),(0,100,40),(0,0,20),(0,50,0),(40,50,20),(-30,50,20),(50,100,40)})
        {
            Set(c.Item1,c.Item2,c.Item3);var r=Simulate(p,-5,flats,settle);
            float worst=0;int outside=0;string at="";
            for(int i=0;i<evs.Length;i++)
            {
                float T(float ev)=>EyeModel.Target(ev,c.Item1/10f,-5,0,c.Item2/100f,c.Item3/10f);
                float want=T(evs[i]),d=Math.Abs(r[3*i+2].ev-want);
                if(r[3*i+2].ev<T(evs[i]-bin)-.01f || r[3*i+2].ev>T(evs[i]+bin)+.01f)outside++;
                if(d>worst){worst=d;at=$"scene {F(evs[i])} got {F(r[3*i+2].ev)} want {F(want)}";}
            }
            Check(outside==0,$"settled exposure comp {F(c.Item1/10f)} strength {c.Item2} boost {F(c.Item3/10f)}",$"outside one bin {outside}, worst {F(worst)} EV {at}");
        }
        if(part==1)return;
        if(part>3){Return(p,part,Set);return;}
        Set(0,50,20);
        var two=new List<float[]>{Flat(1),Flat(-9)};
        if(part==2){
        foreach(float fps in new[]{30f,60,144})
        {
            float dt=1/fps;var r=Simulate(p,0,two,Repeat(1,(int)(12*fps),dt).Concat(Repeat(0,(int)(6*fps),dt)).ToList());
            var a=r.Take((int)(12*fps)).ToArray();var b=r.Skip(a.Length).ToArray();
            float toDark=When(a,0,-7,dt),toLight=When(b,a[^1].ev,0,dt);
            bool smooth=true;for(int i=1;i<a.Length;i++)if(a[i].ev>a[i-1].ev+1e-4)smooth=false;for(int i=1;i<b.Length;i++)if(b[i].ev<b[i-1].ev-1e-4)smooth=false;
            Check(Math.Abs(toDark-3)<.15f && toLight<=1.05f && toLight>.4f && smooth,$"bright to dark takes 3 s, back at most 1 s, both without overshoot, {fps} fps",$"{F(toDark)} s, {F(toLight)} s");
        }
        Set(0,50,20,60,20);
        {var r=Simulate(p,0,two,Repeat(1,1800,1/60f).Concat(Repeat(0,600,1/60f)).ToList());
         float a=When(r.Take(1800).ToArray(),0,-7,1/60f),b=When(r.Skip(1800).ToArray(),r[1799].ev,0,1/60f);
         Check(Math.Abs(a-6)<.3f && b<=2.1f && b>.8f,"both times are independent settings",$"{F(a)} s, {F(b)} s");}
        return;}
        Set(0,50,20);
        // Lamp and flash on a dark wall at EV -8.
        float[] Lamp(float share,float ev){var a=Flat(-8);int n=(int)(W*Math.Sqrt(share)),m=(int)(H*Math.Sqrt(share));for(int y=0;y<m;y++)for(int x=0;x<n;x++)a[y*W+x]=Nits(ev);return a;}
        var set=new List<float[]>{Flat(-8),Lamp(.08f,8),Lamp(.3f,6)};
        {var r=Simulate(p,-6.5f,set,Repeat(0,600,1/60f).Concat(Repeat(1,600,1/60f)).ToList());
         float d=Math.Abs(r[^1].ev-r[599].ev);Check(d<=.15f,"a very bright lamp covering 8 % of the image does not change the exposure",F(d)+" EV after 10 s");}
        {var r=Simulate(p,-6.5f,set,Repeat(0,600,1/60f).Concat(Repeat(2,6,1/60f)).Concat(Repeat(0,300,1/60f)).ToList());
         float peak=r.Skip(600).Max(x=>x.ev)-r[599].ev,later=r[^1].ev-r[599].ev;
         Check(peak<.75f && Math.Abs(later)<.05f,"0.1 s flash over 30 % of the image",$"peak {F(peak)} EV, 5 s later {F(later)} EV");}
        // Black image: finite exposure, black stays black.
        {var r=Simulate(p,-5,new List<float[]>{new float[W*H]},Repeat(0,900,1/60f));
         Check(float.IsFinite(r[^1].mult) && Math.Abs(r[^1].ev+7)<.1f && 0*r[^1].mult==0,"a completely black image stays finite and black",$"EV {F(r[^1].ev)} x{F(r[^1].mult)}");}
        // The multiplier is one number for the whole image: ratios between surfaces do not change.
        {var r=Simulate(p,-5,flats,Repeat(3,600,1/60f));float a=Nits(-7)*r[^1].mult,b=Nits(-10)*r[^1].mult;Check(Math.Abs(a/b-8)<1e-3,"light falloff ratios are untouched by exposure");}
    }
}
