using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using F=UnityEngine.Rendering.HighDefinition.FrameSettingsField;

namespace Astra.ControlCenter
{
    // 0.3.14 Eye Adaptation. No extra pass: one transient per-camera override of HDRP's own Exposure component,
    // applied after Exposure comp. and restored at the end of the same camera. OFF writes nothing.
    // 0.3.16: the lower limit follows the scene (EyeModel.Lag) and EyeGuard keeps the exposure through history resets.
    internal sealed partial class GraphicsPanel
    {
        struct EyeState:IEquatable<EyeState>
        {
            internal ExposureMode Mode;
            internal AdaptationMode Adaptation;
            internal bool Remap;
            internal AnimationCurve Curve,Min,Max;
            internal float ToDark,ToLight;
            internal Vector2 Percent;
            // Curves are compared by reference: only this binding swaps them.
            public bool Equals(EyeState o)=>Mode==o.Mode && Adaptation==o.Adaptation && Remap==o.Remap &&
                ReferenceEquals(Curve,o.Curve) && ReferenceEquals(Min,o.Min) && ReferenceEquals(Max,o.Max) &&
                ToDark.Equals(o.ToDark) && ToLight.Equals(o.ToLight) && Percent.x.Equals(o.Percent.x) && Percent.y.Equals(o.Percent.y);
            public override bool Equals(object o)=>o is EyeState s && Equals(s);
            public override int GetHashCode()=>(int)Mode;
        }
        internal Func<string> ExposureText=()=>"—";
        void EyeSetup()
        {
            var tab=Page("Eye Adaptation");
            GraphicsState.Field Eye(string name,int min,int max,int scale,string unit,string tip)
            {
                var f=new GraphicsState.Field(eye,tab.Title,name,name,min,max,unit);
                if(scale>1)f.UI.Format=v=>((float)v/scale).ToString("0.0",CultureInfo.InvariantCulture)+unit;
                f.UI.Tooltip=()=>tip;
                tab.Items.Add(f.UI);return f;
            }
            var on=Eye("Eye Adaptation",0,1,1,null,"Gradual brightening in dark places");
            var strength=Eye("Adaptation Strength",0,100,1,"%","How far eyes follow darkness below game limit");
            var boost=Eye("Maximum Dark Boost",0,40,10," EV","Most extra brightness in the dark");
            var dark=Eye("Light to Dark Time",5,100,10," s","Time to 90% when entering the dark");
            var light=Eye("Dark to Light Time",1,50,10," s","Longest time to 90% when returning to light");
            foreach(var f in new[]{strength,boost,dark,light})f.Active=()=>on.Desired==1;
            tab.Items.Insert(0,Heading("Exposure Adaptation"));
            tab.Items.Add(new Parameter("Current exposure",()=>new Reading(on.Visible,false,0,ExposureText()),_=>{}){Diagnostic=true});

            Exposure e=null;
            AnimationCurve curve=null,min=null,max=null;
            var guard=new EyeGuard(Astra.ReflectionTest.Controls.Log);var history=new ExposureHistory((frame,ev)=>{guard.Observe(frame,ev);visionModel.Exposed(ev,Time.realtimeSinceStartupAsDouble);});
            (float comp,float low,float high,int strength,int boost) built=default;
            Bind<EyeState>(new[]{on,strength,boost,dark,light},
                ()=>Flag(F.ExposureControl) && (e=Get<Exposure>()) && e.limitMax.value>e.limitMin.value &&
                    (e.mode.value==ExposureMode.Automatic || (e.mode.value==ExposureMode.AutomaticHistogram && !e.histogramUseCurveRemapping.value)),
                ()=>new EyeState{Mode=e.mode.value,Adaptation=e.adaptationMode.value,Remap=e.histogramUseCurveRemapping.value,
                    Curve=e.curveMap.value,Min=e.limitMinCurveMap.value,Max=e.limitMaxCurveMap.value,
                    ToDark=e.adaptationSpeedLightToDark.value,ToLight=e.adaptationSpeedDarkToLight.value,Percent=e.histogramPercentages.value},
                s=>{
                    e.mode.value=s.Mode;e.adaptationMode.value=s.Adaptation;e.histogramUseCurveRemapping.value=s.Remap;
                    e.curveMap.value=s.Curve;e.limitMinCurveMap.value=s.Min;e.limitMaxCurveMap.value=s.Max;
                    e.adaptationSpeedLightToDark.value=s.ToDark;e.adaptationSpeedDarkToLight.value=s.ToLight;e.histogramPercentages.value=s.Percent;
                },
                s=>{
                    bool enabled=on.Sample(0)==1;
                    int power=strength.Sample(50),limit=boost.Sample(20),toDark=dark.Sample(30),toLight=light.Sample(10);
                    if(!enabled){guard.Clear();return s;}
                    var want=(e.compensation.value,e.limitMin.value,e.limitMax.value,power,limit);
                    if(curve==null || !want.Equals(built))
                    {
                        // Moved limits are a wanted change. An animated compensation alone is not a reason to forget the exposure.
                        if((want.Item2,want.Item3,power,limit)!=(built.low,built.high,built.strength,built.boost))guard.Clear();
                        built=want;
                        curve=Linear(EyeModel.Curve(want.Item1,want.Item2,want.Item3,power/100f,limit/10f));
                        min=Linear(EyeModel.Floor(want.Item1,want.Item2,want.Item3,power/100f,limit/10f));
                        max=AnimationCurve.Constant(EyeModel.MeterMin,EyeModel.MeterMax,want.Item3);
                    }
                    float speedDark=EyeModel.Speed(toDark/10f),speedLight=EyeModel.Speed(toLight/10f);
                    eyeNow=(Time.frameCount,want.Item1,want.Item2,want.Item3,power/100f,limit/10f,speedDark,speedLight);
                    float? hold=guard.Frame(Time.frameCount,Time.realtimeSinceStartupAsDouble,Time.deltaTime,history.Reset(hd),
                        speedDark,speedLight,want.Item2-limit/10f,want.Item3);
                    history.Request(hd,Time.frameCount);
                    AnimationCurve Flat(float ev)=>AnimationCurve.Constant(EyeModel.MeterMin,EyeModel.MeterMax,ev);
                    // One frame: the exposure is written as it was, the next frame adapts on from there.
                    if(hold is float ev)return new EyeState{Mode=ExposureMode.AutomaticHistogram,Adaptation=AdaptationMode.Fixed,Remap=true,
                        Curve=Flat(ev+want.Item1),Min=Flat(ev),Max=Flat(ev),ToDark=speedDark,ToLight=speedLight,
                        Percent=new Vector2(EyeModel.LowPercent,EyeModel.HighPercent)};
                    return new EyeState{Mode=ExposureMode.AutomaticHistogram,Adaptation=AdaptationMode.Progressive,Remap=true,
                        Curve=curve,Min=min,Max=max,ToDark=speedDark,
                        ToLight=speedLight,Percent=new Vector2(EyeModel.LowPercent,EyeModel.HighPercent)};
                },describe:s=>FormattableString.Invariant($"{s.Mode}/{(s.Remap?"remap":"plain")} toDark={s.ToDark:G4} toLight={s.ToLight:G4}"));
            eye.Load();
            VisionSetup(tab,()=>on.Visible && on.Desired==1);
        }
        static AnimationCurve Linear(System.Collections.Generic.List<EyeModel.Key> keys)
        {
            var frames=new Keyframe[keys.Count];
            float Slope(int a,int b)=>(keys[b].Value-keys[a].Value)/(keys[b].Time-keys[a].Time);
            for(int i=0;i<frames.Length;i++)
            {
                float left=i>0?Slope(i-1,i):Slope(0,1),right=i+1<frames.Length?Slope(i,i+1):left;
                frames[i]=new Keyframe(keys[i].Time,keys[i].Value,left,right);
            }
            return new AnimationCurve(frames);
        }
    }
}
