using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using F=UnityEngine.Rendering.HighDefinition.FrameSettingsField;

namespace Astra.ControlCenter
{
    // 0.3.17 Natural Vision. No extra pass: two curves of HDRP's ColorCurves and the shadow colour of its ShadowsMidtonesHighlights,
    // which neither the game nor any menu slider uses, set for one camera and restored after it. HDRP bakes them into its
    // usual colour grading table.
    // OFF, normal light, or Eye Adaptation OFF write nothing. Saturation, Contrast, Temperature, bloom etc. are never written.
    internal sealed partial class GraphicsPanel
    {
        struct VisionState:IEquatable<VisionState>
        {
            internal TextureCurve Lum,Master;
            internal Vector4 Shadows;
            internal float Start,End;
            internal bool Rebuild;
            public bool Equals(VisionState o)=>ReferenceEquals(Lum,o.Lum) && ReferenceEquals(Master,o.Master) && Shadows.Equals(o.Shadows) &&
                Start.Equals(o.Start) && End.Equals(o.End) && Rebuild==o.Rebuild;
            public override bool Equals(object o)=>o is VisionState s && Equals(s);
            public override int GetHashCode()=>0;
        }
        // One reusable curve. HDRP uploads its 128 texels again only after a change.
        sealed class Slot
        {
            readonly float[] times;
            TextureCurve curve;
            int level=-1;
            internal bool Changed;
            internal Slot(float[] times){this.times=times;}
            internal TextureCurve At(int wanted,Func<float,float> value)
            {
                if(curve!=null && wanted==level)return curve;
                var keys=new Keyframe[times.Length];
                float Slope(int a)=>(value(times[a+1])-value(times[a]))/(times[a+1]-times[a]);
                for(int i=0;i<keys.Length;i++)
                    keys[i]=new Keyframe(times[i],value(times[i]),Slope(Math.Max(0,i-1)),Slope(Math.Min(times.Length-2,i)));
                if(curve==null)curve=new TextureCurve(keys,.5f,false,new Vector2(0,1));
                else for(int i=0;i<keys.Length;i++)curve.MoveKey(i,keys[i]);
                level=wanted;Changed=true;return curve;
            }
            internal void Release(){curve?.Release();}
        }
        const int Steps=250; // amounts are rounded to 1/250, below one 8-bit colour step
        readonly Slot[] slots={new Slot(VisionModel.LumTimes),new Slot(VisionModel.WashTimes)};
        readonly VisionModel visionModel=new VisionModel();
        // What Eye Adaptation used in the last frame in which it was applied.
        (int frame,float comp,float low,float high,float strength,float boost,float toDark,float toLight) eyeNow=(-1,0,0,0,0,0,0,0);
        internal (float scene,float dark,float glare) VisionReading=>(visionModel.Scene,visionModel.Dark,visionModel.Glare);
        void VisionSetup(Tab tab,Func<bool> eyeOn)
        {
            tab.Items.Add(Heading("Natural Vision Simulation"));
            GraphicsState.Field Row(string name,string unit,string tip)
            {
                var f=new GraphicsState.Field(vision,tab.Title,name,name,0,unit==null?1:100,unit);
                f.UI.Tooltip=()=>tip;tab.Items.Add(f.UI);return f;
            }
            var on=Row("Natural Vision",null,"Eyes lose colour in the dark (needs Eye Adaptation)");
            var fade=Row("Dark Desaturation","%","Less colour on dark surfaces; lights keep theirs");
            var cool=Row("Dark Color Shift","%","Cooler tone of dark surfaces");
            var glare=Row("Light Recovery Glare","%","Short washed-out look when leaving the dark");
            on.Active=eyeOn;
            foreach(var f in new[]{fade,cool,glare})f.Active=()=>eyeOn() && on.Desired==1;
            var model=visionModel;
            var meter=new SceneMeter(ev=>model.Measured(ev,Time.realtimeSinceStartupAsDouble));
            ColorCurves c=null;ShadowsMidtonesHighlights z=null;
            int asked=-1;
            Bind<VisionState>(new[]{on,fade,cool,glare},
                ()=>!meter.Broken && Post(F.ColorGrading) && (c=Get<ColorCurves>()) && !c.AnyPropertiesIsOverridden() &&
                    (z=Get<ShadowsMidtonesHighlights>()) && !z.IsActive(),
                ()=>new VisionState{Lum=c.lumVsSat.value,Master=c.master.value,Shadows=z.shadows.value,Start=z.shadowsStart.value,End=z.shadowsEnd.value,Rebuild=c.lumVsSat.overrideState},
                s=>{
                    c.lumVsSat.value=s.Lum;c.master.value=s.Master;
                    z.shadows.value=s.Shadows;z.shadowsStart.value=s.Start;z.shadowsEnd.value=s.End;
                    c.lumVsSat.overrideState=s.Rebuild; // HDRP does not notice changed curve contents by itself
                },
                s=>{
                    bool enabled=on.Sample(0)==1;
                    int a=fade.Sample(40),b=cool.Sample(10),g=glare.Sample(20);
                    if(!enabled || !eyeOn() || eyeNow.frame!=Time.frameCount){model.Clear();asked=-1;return s;}
                    // The histogram belongs to the previous frame, so that frame must have used it too.
                    if(asked==Time.frameCount-1)meter.Request();
                    asked=Time.frameCount;
                    var e=eyeNow;
                    model.Frame(Time.realtimeSinceStartupAsDouble,Time.deltaTime,e.toDark,e.toLight,e.low,x=>EyeModel.Target(x,e.comp,e.low,e.high,e.strength,e.boost));
                    int Level(float amount,int percent)=>Mathf.RoundToInt(amount*percent/100f*Steps);
                    int gray=Level(model.Dark,a),tint=Level(model.Dark,b),wash=Level(model.Glare,g);
                    foreach(var x in slots)x.Changed=false;
                    if(gray>0 || wash>0)s.Lum=slots[0].At((gray*(Steps+1)+wash)*(Steps+1)+tint,x=>VisionModel.Saturation(x,gray/(float)Steps,tint/(float)Steps,wash/(float)Steps));
                    if(wash>0)s.Master=slots[1].At(wash,x=>VisionModel.Wash(x,wash/(float)Steps));
                    if(tint>0)
                    {
                        // HDRP reads this colour as sRGB.
                        float Gain(float g)=>Mathf.LinearToGammaSpace(VisionModel.Shift(g,gray/(float)Steps,tint/(float)Steps));
                        s.Shadows=new Vector4(Gain(VisionModel.Red),Gain(VisionModel.Green),Gain(VisionModel.Blue),0);
                        s.Start=VisionModel.Low;s.End=VisionModel.High;
                    }
                    foreach(var x in slots)s.Rebuild|=x.Changed;
                    return s;
                },describe:s=>FormattableString.Invariant($"dark={model.Dark:0.##} glare={model.Glare:0.##}"));
            vision.Load();
        }
        static Parameter Heading(string name)=>new Parameter(name,()=>new Reading(true,false,0,""),_=>{}){Diagnostic=true,Heading=true};
        partial void ReleaseVision(){visionModel.Clear();foreach(var s in slots)s.Release();}
    }
}
