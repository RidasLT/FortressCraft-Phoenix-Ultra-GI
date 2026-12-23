using System;

namespace Astra.ControlCenter
{
    // 0.3.17 Natural Vision, engine-free part. Input: what HDRP measured (average scene luminance and the exposure in use).
    // Never depth, room or material. Output: three amounts and the curves for HDRP's own ColorCurves component.
    // Only the finished image changes. GI, lights, exposure, bloom and the user's colour sliders are not touched.
    internal sealed class VisionModel
    {
        // Darkness is 0 half an EV above the game's dark exposure limit (-5 EV) and complete 3 EV below it.
        internal const float Above=.5f,Below=3;
        // A pixel counts as dark by its brightness on the screen: fully below Low, not at all above High (1 = display white).
        // Glowing crystals and lamps are far above High, so they keep their colour without any list of materials.
        internal const float Low=.05f,High=.25f;
        // At 100 %: linear gains of the cool shift; green keeps the luminance of grey unchanged.
        internal const float Red=.75f,Blue=1.6f,Green=(1-.2126f*Red-.0722f*Blue)/.7152f;
        // Colour that always remains. Exactly grey input makes HDRP's ACES tonemapper return black in some builds
        // (seen with its real kernel in 16 bit precision), and a full shift needs some colour to survive the later desaturation.
        internal const float Rest=.03f,RestShift=.3f;
        // At 100 % glare: colour loss, and the largest lift of shadows as a factor (black stays black, white stays white).
        internal const float Fade=.6f,Lift=1;
        internal const float Attack=3,Fresh=.5f; // glare per second, seconds
        internal float Dark{get;private set;}
        internal float Glare{get;private set;}
        internal float Scene{get;private set;}
        float ev;
        double sceneAt=double.NegativeInfinity,evAt=double.NegativeInfinity;
        internal void Clear(){Dark=Glare=0;sceneAt=evAt=double.NegativeInfinity;}
        internal void Measured(float scene,double now){if(!float.IsNaN(scene) && !float.IsInfinity(scene)){Scene=scene;sceneAt=now;}}
        internal void Exposed(float value,double now){if(!float.IsNaN(value) && !float.IsInfinity(value)){ev=value;evAt=now;}}
        static float Smooth(float t){t=Math.Max(0,Math.Min(1,t));return t*t*(3-2*t);}
        internal static float Darkness(float scene,float low)=>Smooth((low+Above-scene)/(Above+Below));

        // target: the exposure Eye Adaptation is heading for in this scene.
        internal void Frame(double now,float dt,float speedDark,float speedLight,float low,Func<float,float> target)
        {
            dt=Math.Max(0,Math.Min(.25f,dt));
            // Without measurements the normal look returns.
            float dark=now-sceneAt<=Fresh?Darkness(Scene,low):0;
            // Glare needs three things: eyes used to the dark, a scene that is bright now, and an exposure that still lags behind.
            float glare=now-sceneAt<=Fresh && now-evAt<=Fresh?
                Smooth((target(Scene)-ev)/EyeModel.Lag)*(1-dark)*(float)Math.Sqrt(Dark):0;
            float Step(float speed)=>1-(float)Math.Pow(2,-dt*speed);
            Dark+=(dark-Dark)*Step(dark>Dark?speedDark:speedLight);
            Glare=glare>Glare?Math.Min(glare,Glare+Attack*dt):Glare+(glare-Glare)*Step(speedLight);
            if(Dark<.001f && dark==0)Dark=0;
            if(Glare<.001f && glare==0)Glare=0;
        }
        // Average scene EV100 from HDRP's exposure histogram, with the same trimmed mean as HDRP's reduce pass.
        internal static float? Mean(Func<int,uint> bin,int count,float min,float max,float lowPercent,float highPercent)
        {
            double sum=0;for(int i=0;i<count;i++)sum+=bin(i);
            if(sum<=0)return null;
            double cut=sum*lowPercent/100,left=sum*highPercent/100,weight=0,total=0;
            for(int i=0;i<count;i++)
            {
                double v=bin(i),skip=Math.Min(v,cut);
                v-=skip;cut-=skip;left-=skip;
                v=Math.Min(v,left);left-=v;
                total+=v*(min+(max-min)*i/(count-1));weight+=v;
            }
            return weight>0?(float)(total/weight):(float?)null;
        }
        internal static float DarkPixel(float luminance)=>1-Smooth((luminance-Low)/(High-Low));

        // Curve positions. HDRP samples 128 linear steps; lumVsSat is indexed by luminance and .5 means unchanged.
        internal static readonly float[] LumTimes={0,.05f,.07f,.09f,.11f,.13f,.15f,.17f,.19f,.21f,.23f,.25f,1};
        internal static float Saturation(float luminance,float desaturation,float shift,float glare)
            =>.5f*(1-(1-Kept(desaturation,shift))*DarkPixel(luminance))*(1-Fade*glare);
        internal static float Kept(float desaturation,float shift)=>desaturation==0?1:Math.Max(1-desaturation,Math.Max(Rest,RestShift*shift));
        // Gain for HDRP's "shadows" colour, chosen by pixel luminance like the desaturation. HDRP applies it before saturation,
        // so it is made stronger by exactly what the desaturation takes away again.
        internal static float Shift(float gain,float desaturation,float shift)=>1+(gain-1)*shift/Kept(desaturation,shift);
        // Washed-out look: shadows and midtones rise, black, white and everything brighter than white stay.
        internal static readonly float[] WashTimes={0,.03f,.06f,.1f,.15f,.2f,.25f,.3f,.35f,.4f,.45f,.5f,1};
        internal static float Wash(float x,float glare)
        {
            float t=Math.Max(0,1-2*x);
            return x*(1+Lift*glare*t*t);
        }
    }
}
