using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Astra.ControlCenter;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

// 0.3.17 Natural Vision.
static partial class EyeTests
{
    // Exposure and vision for a path of scene brightness, with readings three frames old, as in the game.
    static List<(float t,float scene,float ev,float over,float dark,float glare)> Play(Func<float,float> scene,float seconds,int s=100,int b=40,float toDark=3,float toLight=1,float fps=60)
    {
        var m=new VisionModel();float dt=1/fps,ev=0;double now=10;var late=new Queue<(float,float)>();var r=new List<(float,float,float,float,float,float)>();
        float T(float a)=>EyeModel.Target(a,0,-5,0,s/100f,b/10f);
        ev=T(scene(0));
        for(int i=0;i<seconds*fps;i++)
        {
            float t=i*dt,a=scene(t);now+=dt;
            if(late.Count==3){var x=late.Dequeue();m.Measured(x.Item1,now);m.Exposed(x.Item2,now);}
            m.Frame(now,dt,EyeModel.Speed(toDark),EyeModel.Speed(toLight),-5,T);
            float target=T(a),speed=EyeModel.Speed(target>ev?toLight:toDark);
            ev=Math.Max(target-EyeModel.Lag,ev+(target-ev)*(1-MathF.Pow(2,-dt*speed)));
            late.Enqueue((a,ev));r.Add((t,a,ev,target-ev,m.Dark,m.Glare));
        }
        return r;
    }
    static void VisionRules()
    {
        Console.WriteLine("--- 5. Natural Vision rules");
        bool mono=true;for(float a=-10;a<2;a+=.01f)if(VisionModel.Darkness(a,-5)<VisionModel.Darkness(a+.01f,-5))mono=false;
        Check(mono && VisionModel.Darkness(-4.5f,-5)==0 && VisionModel.Darkness(-8,-5)==1 && VisionModel.Darkness(3,-5)==0,"darkness follows scene luminance: none from -4.5 EV up, complete at -8 EV");
        var bright=Play(t=>t<4?1:t<8?-3:0,12);
        Check(bright.All(x=>x.dark==0 && x.glare==0),"lit rooms and daylight never change colours, also when the light changes by 4 EV");
        foreach(float fps in new[]{30f,60,144})
        {
            var d=Play(t=>t<1?1:-9.5f,14,fps:fps);bool rise=true;for(int i=1;i<d.Count;i++)if(d[i].dark<d[i-1].dark-1e-6)rise=false;
            float at=d.First(x=>x.dark>=.9f).t-1,step=d.Zip(d.Skip(1),(p,q)=>q.dark-p.dark).Max();
            Check(rise && Math.Abs(at-3.05f)<.12f && step*fps<1.2f && d[^1].dark>.99f && d.All(x=>x.glare==0),$"entering the dark: 90 % after the Light to Dark Time, gradually, no glare, {F(fps)} fps",$"{F(at)} s");
        }
        // Leaving the dark: same paths as the exposure tests of 0.3.16.
        foreach(var (name,time) in new[]{("walk 1.5 s",1.5f),("run 0.75 s",.75f),("sudden cut",0f)})
        foreach(var (s,b) in new[]{(100,40),(50,20)})
        {
            var g=Play(t=>t<15?-9.5f:time==0?1:Math.Min(1,-9.5f+10.5f*(t-15)/time),24,s,b);
            float peak=g.Max(x=>x.glare),start=g.First(x=>x.glare>.02f).t-15,end=g.Last(x=>x.glare>.1f).t-15,color=g.Last(x=>x.dark>.1f).t-15;
            float up=g.Zip(g.Skip(1),(p,q)=>q.glare-p.glare).Max()*60;int turns=0;for(int i=2;i<g.Count;i++)if((g[i].glare-g[i-1].glare)*(g[i-1].glare-g[i-2].glare)<-1e-9)turns++;
            Check(peak>.2f && peak<=1 && up<=VisionModel.Attack+.01f && turns<=1 && end<3 && g[^1].glare==0 && g[^1].dark==0,$"leaving the dark, {name}, {s} % / {F(b/10f)} EV: one short glare, then the normal image",
                $"peak {F(peak)}, starts {F(start)} s, below 10 % after {F(end)} s, colours 90 % back after {F(color)} s");
        }
        var lamp=Play(t=>t<15?-9:t<20?-7.2f:-9,24);Check(lamp.All(x=>x.glare<.15f),"a lamp that brightens a dark room by 1.8 EV gives next to no glare (of 1)",F(lamp.Max(x=>x.glare)));
        var flash=Play(t=>t>=15 && t<15.1f?1:-9,20);Check(flash.Max(x=>x.glare)<=.35f && flash.Last(x=>x.dark<.7f).t<1.6f+15 || flash.Where(x=>x.t>14).All(x=>x.dark>=.7f),"0.1 s flash in the dark",$"glare {F(flash.Max(x=>x.glare))}, least darkness {F(flash.Where(x=>x.t>14).Min(x=>x.dark))}");
        var m=new VisionModel();double now=5;for(int i=0;i<600;i++){now+=1/60.0;m.Measured(-9,now);m.Exposed(-9,now);m.Frame(now,1/60f,1.1f,3.3f,-5,x=>-9);}
        float full=m.Dark;for(int i=0;i<300;i++){now+=1/60.0;m.Frame(now,1/60f,1.1f,3.3f,-5,x=>-9);}
        Check(full>.99f && m.Dark==0,"without measurements the normal colours return");
        m.Measured(float.NaN,now);m.Exposed(float.PositiveInfinity,now);m.Frame(now,1/60f,1.1f,3.3f,-5,x=>x);Check(m.Dark==0 && m.Glare==0,"invalid measurements are ignored");
        Check(VisionModel.Mean(i=>0,128,-10,12,10,90)==null && Math.Abs(VisionModel.Mean(i=>i==20?1000u:i==127?80u:0,128,EyeModel.MeterMin,EyeModel.MeterMax,10,90)!.Value-(EyeModel.MeterMin+(EyeModel.MeterMax-EyeModel.MeterMin)*20/127))<1e-3,"scene average: an empty histogram gives none, a lamp on 8 % of the image does not count");
        // Curves.
        bool order=true,black=true;
        foreach(float g in new[]{0f,.2f,.5f,1})for(int i=1;i<=127;i++){float x=i/128f,y=x-1/128f;if(VisionModel.Wash(x,g)<=VisionModel.Wash(y,g))order=false;}
        foreach(float g in new[]{0f,1})if(VisionModel.Wash(0,g)!=0 || VisionModel.Wash(.5f,g)!=.5f || VisionModel.Wash(1,g)!=1)black=false;
        Check(order,"no curve ever turns a brighter surface into a darker one");Check(black,"black stays black, white and brighter stay as they are");
        Check(VisionModel.Saturation(.25f,1,1,0)==.5f && Math.Abs(VisionModel.Saturation(.05f,1,0,0)-.5f*VisionModel.Rest)<1e-6 && VisionModel.Saturation(.05f,.4f,0,0)==.3f && VisionModel.Saturation(.05f,0,1,0)==.5f,"desaturation acts only on dark pixels");
        bool sane=true;for(int d=0;d<=20;d++)for(int t=0;t<=20;t++){float r=VisionModel.Shift(VisionModel.Red,d/20f,t/20f),b=VisionModel.Shift(VisionModel.Blue,d/20f,t/20f),k=VisionModel.Kept(d/20f,t/20f);if(!(r>.1f && r<=1 && b>=1 && b<=3.01f) || Math.Abs(1+(b-1)*k-(1+.6f*t/20f))>1e-4)sane=false;}
        Check(sane,"the shift on grey is the same at every desaturation, and its gains stay between 0.1 and 3");
    }

    static void Feed(float scene,float ev,GraphicsPanel p,int frames,Action inside=null)
    {
        for(int i=0;i<frames;i++){int id=Time.frameCount+1;Frame(p,inside);SceneMeter.Sink(scene);ExposureHistory.Sink(id,ev);}
    }
    static void VisionBinding(string dir)
    {
        Console.WriteLine("--- 6. Natural Vision menu binding and restoration");
        HDCamera.current=new HDCamera();SceneMeter.Missing=false;
        var p=new GraphicsPanel(dir);var cc=HDCamera.current.curves;var ca=HDCamera.current.colors;var sm=HDCamera.current.zones;
        var native=cc.All().Concat(sm.All()).ToArray();var exposure=Stack.All();bool Same()=>native.SequenceEqual(cc.All().Concat(sm.All()));
        var eye=Row(p,"Eye Adaptation");var on=Row(p,"Natural Vision");var fade=Row(p,"Dark Desaturation");var cool=Row(p,"Dark Color Shift");var glare=Row(p,"Light Recovery Glare");
        Frame(p);
        Check(on.Read().Supported && on.Read().Value==0 && !on.Read().Enabled && fade.Read().Value==40 && cool.Read().Value==10 && glare.Read().Value==20 && fade.Display(40)=="40%","OFF by default, 40 / 10 / 20 %, locked while Eye Adaptation is OFF");
        eye.Set(1);Frame(p);
        on.Set(1);on.Set(0);Check(on.Read().Enabled && !fade.Read().Enabled,"available with Eye Adaptation, sliders locked while OFF");
        bool clean=true;int asked=SceneMeter.Asked;Feed(-9,-9,p,30,()=>clean&=Same());
        Check(clean && SceneMeter.Asked==asked,"OFF in the dark: Eye Adaptation runs, no curve is written, no histogram is read");
        Feed(1,0,p,1);on.Set(1);asked=SceneMeter.Asked;clean=true;Feed(1,0,p,60,()=>clean&=Same());
        Check(clean && SceneMeter.Asked-asked==59,"ON in normal light: the original curves stay in place",(SceneMeter.Asked-asked)+" reads in 60 frames");
        ca.saturation.value=12;Row(p,"Contrast").Set(15);
        bool changed=false,kept=true;Feed(-9,-7,p,600,()=>{changed=!ReferenceEquals(cc.lumVsSat.value,native[7]) && sm.IsActive() && sm.shadowsEnd.value==VisionModel.High;
            kept&=ca.saturation.value==12 && ca.contrast.value==15 && ReferenceEquals(cc.master.value,native[0]) && ReferenceEquals(cc.red.value,native[1]) && ReferenceEquals(cc.blue.value,native[3]) && ReferenceEquals(cc.hueVsHue.value,native[4]) && ReferenceEquals(cc.hueVsSat.value,native[5]) && ReferenceEquals(cc.satVsSat.value,native[6]);});
        Check(changed && kept,"ON in the dark: only the curves change; the user's Saturation and Contrast stay in force");
        Check(Same() && ca.contrast.value==0,"everything is restored after the camera");
        float sat=0;Feed(-9,-7,p,1,()=>sat=cc.lumVsSat.value.Evaluate(.03f));Check(Math.Abs(sat-.3f)<.002f,"40 % desaturation in complete darkness",F(sat*2));
        int made=TextureCurve.Made,moved=TextureCurve.Moved;bool rebuild=false;Feed(-9,-7,p,120,()=>rebuild|=cc.AnyPropertiesIsOverridden());
        Check(made==TextureCurve.Made && moved==TextureCurve.Moved && !rebuild,"steady darkness: no curve upload and no forced colour table");
        fade.Set(70);rebuild=false;Feed(-9,-7,p,1,()=>rebuild=cc.AnyPropertiesIsOverridden());bool once=false;Feed(-9,-7,p,1,()=>once=cc.AnyPropertiesIsOverridden());
        Check(rebuild && !once && made==TextureCurve.Made,"a change forces exactly one update, without new objects");
        fade.Set(0);cool.Set(0);clean=true;Feed(-9,-7,p,20,()=>clean&=Same());Check(clean,"0 % / 0 % equals OFF in the dark");
        fade.Set(40);cool.Set(10);float best=0;for(int i=0;i<180;i++)Feed(1,Math.Min(0,-2+i*.05f),p,1,()=>{if(!ReferenceEquals(cc.master.value,native[0]))best=Math.Max(best,cc.master.value.Evaluate(.25f));});
        Check(best>.2501f && best<.2501f*1.05f && Same(),"leaving the dark lifts the shadows a little",$"x{F(best/.25f)} at 20 %");
        clean=true;Feed(1,0,p,30,()=>clean&=Same());Check(clean,"afterwards the original curves are used again");
        Feed(-9,-7,p,300);on.Set(0);clean=true;bool eyeStays=false;Feed(-9,-7,p,5,()=>{clean&=Same();eyeStays=Stack.mode.value==ExposureMode.AutomaticHistogram;});
        Check(clean && eyeStays,"Natural Vision OFF at once restores the previous look; Eye Adaptation goes on");
        on.Set(1);Feed(-9,-7,p,300);eye.Set(0);clean=true;Feed(-9,-7,p,5,()=>clean&=Same());Check(clean && !on.Read().Enabled && on.Read().Value==1,"Eye Adaptation OFF also stops it, the choice is kept");
        eye.Set(1);on.Set(1);p.Save();
        Check(File.ReadAllText(Path.Combine(dir,"vision-v1.cfg")).Contains("Eye Adaptation/Natural Vision=1") && !File.ReadAllText(Path.Combine(dir,"eye-v1.cfg")).Contains("Vision") && !File.ReadAllText(Path.Combine(dir,"graphics-v3.cfg")).Contains("Vision"),"own settings file: 0.3.16 can still read its files");
        int gone=TextureCurve.Released;p.Release();Check(TextureCurve.Released-gone==2 && Same(),"release frees the two small textures");
        p=new GraphicsPanel(dir);Frame(p);Check(Row(p,"Natural Vision").Read().Value==1 && Row(p,"Dark Desaturation").Read().Value==40,"settings persist");
        foreach(string n in new[]{"Dark Desaturation","Dark Color Shift","Light Recovery Glare"}){var q=Row(p,n);int d=q.Native();q.Set(-9);bool lo=q.Read().Value==0;q.Set(999);bool hi=q.Read().Value==100;q.ResetOne();Check(lo && hi && q.Read().Value==d && q.Tooltip().Length<=48,n+": range, single reset, tooltip",q.Tooltip().Length+" chars");}
        Check(Row(p,"Natural Vision").Tooltip().Length<=52,"switch tooltip",Row(p,"Natural Vision").Tooltip().Length+" chars");
        p.Reset();Frame(p);Check(Row(p,"Natural Vision").Read().Value==0 && File.ReadAllText(Path.Combine(dir,"vision-v1.cfg"))=="","Restore Defaults switches it OFF");
        cc.hueVsSat.overrideState=true;Frame(p);Check(!Row(p,"Natural Vision").Read().Supported && Row(p,"Eye Adaptation").Read().Supported,"not offered while a game zone uses its own colour curves");cc.hueVsSat.overrideState=false;
        sm.shadows.value=new Vector4(1,.9f,1,0);Frame(p);Check(!Row(p,"Natural Vision").Read().Supported && sm.shadows.value.y==.9f,"nor while a game zone colours its shadows");sm.shadows.value=new Vector4(1,1,1,0);
        SceneMeter.Missing=true;Frame(p);Check(!Row(p,"Natural Vision").Read().Supported && Row(p,"Eye Adaptation").Read().Supported,"not offered without the histogram; Eye Adaptation is unaffected");SceneMeter.Missing=false;
        var page=p.Pages(Array.Empty<ISection>()).Single(t=>t.Title=="Eye Adaptation").Parameters;
        Check(string.Join("|",page.Select(x=>x.Name))=="Exposure Adaptation|Eye Adaptation|Adaptation Strength|Maximum Dark Boost|Light to Dark Time|Dark to Light Time|Current exposure|Natural Vision Simulation|Natural Vision|Dark Desaturation|Dark Color Shift|Light Recovery Glare" && page[0].Heading && page[7].Heading,"menu order as in the design");
        p.Release();
    }

    // ---- Unity's compiled LutBuilder3D ---------------------------------------------------------------------------
    const int Size=32;
    static float LogC(float x)=>.244161f*MathF.Log10(Math.Max(5.555556f*x+.047996f,0))+.386036f;
    static float[] Curve(TextureCurve c){var a=new float[128];for(int i=0;i<128;i++)a[i]=(float)(Half)c.Evaluate(i/128f);return a;}
    sealed class Look
    {
        internal float[] Lut;
        // ApplyLut3D: trilinear lookup in Alexa LogC.
        internal (float r,float g,float b) At(float r,float g,float b)
        {
            float X(float v)=>Math.Clamp(LogC(v),0,1)*(Size-1);
            float x=X(r),y=X(g),z=X(b);int i=Math.Min((int)x,Size-2),j=Math.Min((int)y,Size-2),k=Math.Min((int)z,Size-2);x-=i;y-=j;z-=k;var o=new float[3];
            for(int n=0;n<8;n++){float w=((n&1)>0?x:1-x)*((n&2)>0?y:1-y)*((n&4)>0?z:1-z);int at=4*(i+(n&1)+Size*(j+((n>>1)&1)+Size*(k+(n>>2))));for(int c=0;c<3;c++)o[c]+=w*Lut[at+c];}
            return (o[0],o[1],o[2]);
        }
    }
    static float Lum((float r,float g,float b) c)=>.2126f*c.r+.7152f*c.g+.0722f*c.b;
    static float Chroma((float r,float g,float b) c){float hi=Math.Max(c.r,Math.Max(c.g,c.b)),lo=Math.Min(c.r,Math.Min(c.g,c.b));return hi<=1e-6f?0:(hi-lo)/hi;}
    static string Rgb((float r,float g,float b) c){string S(float v){v=Math.Clamp(v,0,1);v=v<=.0031308f?12.92f*v:1.055f*MathF.Pow(v,1/2.4f)-.055f;return ((int)MathF.Round(255*v)).ToString();}return S(c.r)+","+S(c.g)+","+S(c.b);}

    static void VisionGpu(string variant,string folder,string exposure,string dir)
    {
        Console.WriteLine("--- 7. Unity HDRP 17.2 LutBuilder3D.compute on the local GPU, fed by the production binding, "+variant);
        Directory.CreateDirectory(dir);HDCamera.current=new HDCamera();SceneMeter.Missing=false;
        var p=new GraphicsPanel(Path.Combine(dir,"cfg"));Frame(p);Row(p,"Eye Adaptation").Set(1);Frame(p);Row(p,"Natural Vision").Set(1);
        var cases=new List<(float sat,float con,float[][] curves,float[] shadows,float[] limits)>();var names=new List<string>();
        void Take(string name){names.Add(name);float sat=0,con=0;float[][] c=null;float[] sh=null,li=null;Frame(p,()=>{var x=HDCamera.current.curves;var a=HDCamera.current.colors;sat=a.saturation.value/100+1;con=a.contrast.value/100+1;var z=HDCamera.current.zones;var v=z.shadows.value;
            sh=new[]{Mathf.GammaToLinearSpace(v.x),Mathf.GammaToLinearSpace(v.y),Mathf.GammaToLinearSpace(v.z),0};li=new[]{z.shadowsStart.value,z.shadowsEnd.value,.55f,1};
            c=new[]{x.master,x.red,x.green,x.blue,x.hueVsHue,x.hueVsSat,x.satVsSat,x.lumVsSat}.Select(q=>Curve(q.value)).ToArray();});cases.Add((sat,con,c,sh,li));}
        void Set(int d,int s,int g){Row(p,"Dark Desaturation").Set(d);Row(p,"Dark Color Shift").Set(s);Row(p,"Light Recovery Glare").Set(g);}
        void Dark(){Feed(-9.5f,-9,p,900);}
        void Colors(int sat,int con){Row(p,"Saturation").Set(sat);Row(p,"Contrast").Set(con);}
        // Peak glare: dark-adapted eyes, bright scene, exposure 2 EV behind. Darkness itself is then nearly over.
        void Peak(){Dark();int n=0;float last=-1;while(n++<200){Feed(1,-2,p,1);float g=p.VisionReading.glare;if(g<last)break;last=g;}}
        Set(40,10,20);Feed(1,0,p,30);Take("normal light");
        Dark();Take("dark default");Set(100,0,0);Feed(-9.5f,-9,p,1);Take("dark desaturation 100");Set(0,100,0);Feed(-9.5f,-9,p,1);Take("dark shift 100");Set(100,100,0);Feed(-9.5f,-9,p,1);Take("dark both 100");
        Set(0,0,20);Peak();Take("glare 20");Set(0,0,100);Peak();Take("glare 100");Console.WriteLine("     glare at its peak: "+F(p.VisionReading.glare));
        Set(40,10,20);Row(p,"Natural Vision").Set(0);Take("off");Colors(40,-20);Take("user off");Row(p,"Natural Vision").Set(1);Feed(1,0,p,30);Take("user normal light");Dark();Take("user dark default");
        string i=Path.Combine(dir,"in.bin"),o=Path.Combine(dir,"out.bin");
        using(var w=new BinaryWriter(File.Create(i)))
        {
            w.Write(Size);w.Write(cases.Count);
            foreach(var c in cases)
            {
                var one=new[]{1f,1,1,0};
                var k=new List<(string,float[])>{("_Size",new[]{Size,1f/(Size-1),0,0}),("_ColorBalance",one),("_ColorFilter",one),("_ChannelMixerRed",new[]{1f,0,0,0}),("_ChannelMixerGreen",new[]{0f,1,0,0}),("_ChannelMixerBlue",new[]{0f,0,1,0}),
                    ("_HueSatCon",new[]{0,c.sat,c.con,0}),("_Lift",new float[4]),("_Gamma",one),("_Gain",one),("_Shadows",c.shadows),("_Midtones",one),("_Highlights",one),("_ShaHiLimits",c.limits),("_SplitShadows",new[]{.5f,.5f,.5f,0}),("_SplitHighlights",new[]{.5f,.5f,.5f,0}),("_Params",new[]{1f,0,0,0})};
                w.Write(k.Count);foreach(var (name,v) in k){var n=new byte[32];Encoding.ASCII.GetBytes(name,n);w.Write(n);foreach(float x in v)w.Write(x);}
                foreach(var t in c.curves)foreach(float x in t)w.Write(x);
            }
        }
        var psi=new ProcessStartInfo(Path.Combine(folder,"LutGpu.exe")){RedirectStandardOutput=true};foreach(string a in new[]{Path.Combine(folder,"Lut_"+variant+".dxbc"),i,o,"2000"})psi.ArgumentList.Add(a);
        using(var x=Process.Start(psi)){string text=x.StandardOutput.ReadToEnd();x.WaitForExit();if(x.ExitCode!=0)throw new Exception("runner "+text);Console.WriteLine("     "+text.Trim().Replace("\r","").Replace("\n",", "));}
        var raw=File.ReadAllBytes(o);var look=new Dictionary<string,Look>();int bytes=Size*Size*Size*16;
        for(int n=0;n<cases.Count;n++){var f=new float[bytes/4];Buffer.BlockCopy(raw,n*bytes,f,0,bytes);look[names[n]]=new Look{Lut=f.Select(v=>(float)(Half)v).ToArray()};}
        bool Equal(string a,string b)=>look[a].Lut.SequenceEqual(look[b].Lut);
        Check(Equal("normal light","off") && Equal("user normal light","user off"),"normal light with Natural Vision ON is bit-identical to OFF, with and without the user's colour settings");
        // A cell that is black although its input is not: HDRP's ACES returns that for exactly grey input in 16 bit precision.
        int Holes(string l){int n=0;for(int r=5;r<Size;r++)for(int g=5;g<Size;g++)for(int b=5;b<Size;b++){int at=4*(r+Size*(g+Size*b));if(look[l].Lut[at]+look[l].Lut[at+1]+look[l].Lut[at+2]==0)n++;}return n;}
        Console.WriteLine("     black cells: "+string.Join(", ",names.Select(n=>n+" "+Holes(n))));
        int own=Math.Max(Holes("off"),Holes("user off"));
        Check(names.All(n=>Holes(n)<=own),"no state adds black cells to the colour table",$"{own} without Natural Vision, at most {names.Max(Holes)} with it");
        if(variant.EndsWith("HALF16")){Console.WriteLine("     16 bit variant: its original table already has holes, so colours are judged in the 32 bit variants only");return;}
        bool aces=variant.StartsWith("ACES"); // HDRP's ACES has a dark toe that darkens pale colours a little by itself
        // Exposed linear colours: dark surfaces, lit surfaces, light sources.
        var dim=new[]{("brown rock",(.05f,.03f,.018f)),("green moss",(.02f,.05f,.015f)),("rusty iron",(.045f,.015f,.008f))};
        var lit=new[]{("orange wall",(.8f,.4f,.15f)),("skin",(.55f,.35f,.27f)),("grass",(.25f,.45f,.12f))};
        var glow=new[]{("green crystal",(.3f,3f,.5f)),("red lamp",(4f,.3f,.2f)),("blue crystal",(.3f,.8f,5f)),("violet crystal",(2.5f,.4f,5f)),("orange lamp",(6f,2.5f,.5f)),("pure blue light",(.02f,.05f,8f))};
        var off=look["off"];
        foreach(string name in new[]{"dark default","dark desaturation 100","dark shift 100","dark both 100","glare 20","glare 100"})
            Console.WriteLine("     "+name+": "+string.Join("; ",dim.Concat(lit).Concat(glow).Select(c=>c.Item1+" "+Rgb(off.At(c.Item2.Item1,c.Item2.Item2,c.Item2.Item3))+" > "+Rgb(look[name].At(c.Item2.Item1,c.Item2.Item2,c.Item2.Item3)))));
        (float r,float g,float b) V(string l,(float,float,float) c)=>look[l].At(c.Item1,c.Item2,c.Item3);
        float Loss(string l,(float,float,float) c)=>1-Chroma(V(l,c))/Chroma(V("off",c));
        float Stops(string l,(float,float,float) c)=>MathF.Log2(Lum(V(l,c))/Lum(V("off",c)));
        Check(dim.All(c=>Loss("dark default",c.Item2) is >.1f and <.55f),"default: dark surfaces lose part of their colour",string.Join(", ",dim.Select(c=>F(100*Loss("dark default",c.Item2))+" %")));
        Check(dim.All(c=>Loss("dark desaturation 100",c.Item2)>.85f),"100 %: dark surfaces are almost grey");
        Check(dim.All(c=>Math.Abs(Stops("dark desaturation 100",c.Item2))<(aces?.2f:.02f) && Math.Abs(Stops("dark default",c.Item2))<(aces?.15f:.03f)),"their brightness stays, so no detail is lost",string.Join(", ",dim.Select(c=>F(Stops("dark default",c.Item2))+" / "+F(Stops("dark desaturation 100",c.Item2))+" EV")));
        Check(glow.All(c=>Math.Abs(Loss("dark desaturation 100",c.Item2))<.03f && Math.Abs(Stops("dark both 100",c.Item2))<.05f),"glowing crystals and coloured lights keep colour and brightness even at 100 % / 100 %",string.Join(", ",glow.Select(c=>c.Item1+" "+F(100*Loss("dark desaturation 100",c.Item2))+" %")));
        var grey=(.04f,.04f,.04f);var tint=V("dark shift 100",grey);var small=V("dark default",grey);
        Check(tint.b>tint.r*1.5f && Math.Abs(Stops("dark shift 100",grey))<.1f && small.b>small.r*1.02f && small.b<small.r*1.2f,"the shift is cool, subtle by default, and keeps brightness",$"grey {Rgb(V("off",grey))} > 10 %: {Rgb(small)}, 100 %: {Rgb(tint)}");
        // Gradient: a light falloff over 7 EV must stay a falloff.
        foreach(string l in new[]{"dark default","dark both 100","glare 20","glare 100"})
        {
            float last=-1,least=9;bool rise=true;for(float e=-10;e<=1;e+=.25f){float v=MathF.Pow(2,e);float y=Lum(V(l,(v,.8f*v,.6f*v)));float now0=Lum(V("off",(v,.8f*v,.6f*v)));if(now0>1e-5f && y<=last)rise=false;if(last>1e-5f && Lum(V("off",(v/1.18921f,.8f*v/1.18921f,.6f*v/1.18921f)))>1e-5f)least=Math.Min(least,MathF.Log2(y/last)/MathF.Max(1e-6f,MathF.Log2(Lum(V("off",(v,.8f*v,.6f*v)))/Lum(V("off",(v/1.18921f,.8f*v/1.18921f,.6f*v/1.18921f))))));last=y;}
            Check(rise && least>(l=="glare 100"?.3f:l=="glare 20"?.6f:.9f),"light falloff stays gradual: "+l,"smallest local contrast x"+F(least));
        }
        foreach(string l in names)if(V(l,(0,0,0)) is var z && Lum(z)>Lum(V(l.StartsWith("user")?"user off":"off",(0,0,0)))+1e-4f)Check(false,"black is lifted in "+l,F(Lum(z)));
        Check(true,"black is not lifted in any state");
        var all=dim.Concat(lit).ToArray();
        float G(string l)=>all.Max(c=>Stops(l,c.Item2));
        Check(G("glare 20")<=.3f && G("glare 100")<=1.2f && Lum(V("glare 100",(8,8,8)))<=Lum(V("off",(8,8,8)))*1.001f,"glare is limited: shadows rise, the brightest parts do not",$"at most {F(G("glare 20"))} EV at 20 %, {F(G("glare 100"))} EV at 100 %");
        Check(all.All(c=>Loss("glare 100",c.Item2)>.15f) && all.All(c=>Loss("glare 20",c.Item2)<.3f),"glare also pales colours",string.Join(", ",all.Select(c=>F(100*Loss("glare 20",c.Item2))+" / "+F(100*Loss("glare 100",c.Item2))+" %")));
        float ua=Loss("dark default",dim[0].Item2),ub=1-Chroma(V("user dark default",dim[0].Item2))/Chroma(V("user off",dim[0].Item2));
        Check(Math.Abs(ua-ub)<.2f && Chroma(V("user off",lit[0].Item2))>Chroma(V("off",lit[0].Item2)) && Math.Abs(1-Chroma(V("user dark default",lit[0].Item2))/Chroma(V("user off",lit[0].Item2)))<.03f,"works on top of the user's Saturation +40 and Contrast -20",$"dark rock loses {F(100*ua)} % without and {F(100*ub)} % with them");
        // CPU average of the histogram against HDRP's own reduce pass: mixed images, settled exposure.
        if(variant!="NONE_SRGB_FLOAT")return;
        kit=exposure;work=dir;Row(p,"Natural Vision").Set(0);Row(p,"Adaptation Strength").Set(100);Row(p,"Maximum Dark Boost").Set(40);
        var rnd=new System.Random(3);var images=new List<float[]>();var want=new List<float>();
        foreach(var (lo,hi,part,lampEv) in new[]{(-9f,-6f,.08f,8f),(-8f,-3f,.25f,2f),(-8.8f,-5.2f,0f,0f),(-4f,-1f,.4f,-7f)})
        {
            var a=new float[W*H];var bins=new uint[128];float r=EyeModel.MeterMax-EyeModel.MeterMin;
            for(int n=0;n<a.Length;n++){float ev=rnd.NextDouble()<part?lampEv:lo+(hi-lo)*(float)rnd.NextDouble();a[n]=Nits(ev);if(n%W%2==0 && n/W%2==0){float s=(Nits(ev)+Nits(ev))/2;bins[(int)(Math.Clamp((MathF.Log2(s*100/12.5f)-EyeModel.MeterMin)/r,0,1)*127)]+=2048;}}
            images.Add(a);want.Add(VisionModel.Mean(n=>bins[n],128,EyeModel.MeterMin,EyeModel.MeterMax,10,90)!.Value);
        }
        var settle=new List<(int,float)>();for(int n=0;n<images.Count;n++)settle.AddRange(Repeat(n,3,30));
        var got=Simulate(p,-5,images,settle);
        for(int n=0;n<images.Count;n++){float t=EyeModel.Target(want[n],0,-5,0,1,4),e=got[3*n+2].ev;Check(Math.Abs(t-e)<.05f,"scene average equals HDRP's own, mixed image "+(n+1),$"average {F(want[n])} EV, exposure {F(e)}, expected {F(t)}");}
    }
}
