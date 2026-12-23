// Native renderer is not loaded. Exercise production bindings with a small synthetic per-camera stack.
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Astra.ControlCenter;
namespace UnityEngine
{
    public static class Time { public static int frameCount=1; }
    public static class RenderSettings { public static Light sun; }
    public partial class Light { public Color color; public int GetInstanceID()=>22; }
    public static partial class Mathf {public static int RoundToInt(float v)=>(int)MathF.Round(v);}
    public struct Color
    {
        public float r,g,b,a;
        public float this[int i]{get=>i==0?r:i==1?g:b;set{if(i==0)r=value;else if(i==1)g=value;else b=value;}}
    }
    public struct Vector4
    {
        public Color c;
        public static explicit operator Color(Vector4 v)=>v.c;
        public static explicit operator Vector4(Color v)=>new Vector4{c=v};
    }
    public struct FrameTiming { public double gpuFrameTime; }
    public static class FrameTimingManager
    {
        public static bool IsFeatureEnabled()=>false;
        public static void CaptureFrameTimings(){}
        public static int GetLatestTimings(int n,FrameTiming[] t)=>0;
    }
}
namespace UnityEngine.Rendering
{
    public class VolumeParameter<T>{public T value;}
    public class VolumeComponent{}
    public static class CoreUtils{public static bool ArePostProcessesEnabled(Camera c)=>true;}
}
namespace Astra.ControlCenter
{
    internal sealed partial class GraphicsPanel
    {
        internal VolumeParameter<float> bloom=new(){value=.25f},contrast=new(){value=-40};
        internal VolumeParameter<Color> rgb=new(){value=new Color{r=.3f,g=.2f,b=1.5f,a=.4f}};
        internal VolumeParameter<float> distance=new(){value=400};
        internal VolumeParameter<bool> fog=new(){value=true};
        internal VolumeParameter<int> mode=new(){value=2};
        internal bool allowed=true;
        void Setup()
        {
            var t=Page("Test");
            Number(t,"Bloom","Intensity",()=>allowed,()=>bloom,0,100,100,"%",25);
            Number(t,"Contrast","Contrast",()=>allowed,()=>contrast,-100,100);
            Picker(t,"Filter",()=>allowed,()=>rgb);
            Density(Page("Atmosphere"),()=>fog.value,()=>fog,()=>distance);
            Choice(t,"Mode","Mode",()=>allowed,()=>mode,new[]{0,1,2});
        }
    }
}
class GraphicsTests
{
    static int count;
    static void Check(bool x){if(!x)throw new Exception("graphics assertion "+count);count++;}
    static void Main()
    {
        string dir=Path.Combine(Environment.CurrentDirectory,"tests",Guid.NewGuid().ToString());
        var path=Path.Combine(dir,"graphics-v3.cfg");
        try
        {
            var cam=new Camera();
            var p=new GraphicsPanel(dir);
            Parameter UI(string label)=>p.Pages(Array.Empty<ISection>()).SelectMany(t=>t.Parameters).Single(x=>x.Name==label);
            Check(!UI("Bloom").Read().Supported);
            Directory.CreateDirectory(dir);
            string old=Path.Combine(dir,"graphics-v2.cfg");
            string previous="Colors/Color filter R=255\nColors/Shadow brightness=5\nColors/Shadows B=0\nColors/Shadow zone start=1\nColors/Shadow zone end=60\nShadows/Micro shadows=1\nShadows/Micro opacity=80\nPost Processing/Motion blur=1\nPost Processing/Blur intensity=25\nAtmosphere/Fog=0\nTest/Contrast=45\nColors/Midtones R=10\nColors/Highlights B=30\nAtmosphere/Mean free path=200\nAtmosphere/Max fog distance=800\nPost Processing/Vignette=1\nPost Processing/Vignette intensity=40\nPost Processing/Lens distortion=40\nPost Processing/Grain type=4";
            File.WriteAllText(old,previous);
            p=new GraphicsPanel(dir);
            Check(File.ReadAllText(old)==previous && File.ReadAllLines(path).SequenceEqual(new[]{"Test/Contrast=45","Atmosphere/Fog density=0"}));
            File.Delete(old);
            p.Begin(cam);Check(p.contrast.value==45 && UI("Contrast").Native()==-40);p.End();
            Check(UI("Fog density").Read().Value==0 && UI("Fog density").Native()==100);
            UI("Contrast").ResetOne();
            UI("Fog density").ResetOne();
            foreach(float zone in new[]{400f,120f,2f,1f})
            {
                p.distance.value=zone;
                for(int i=0;i<=200;i++)
                {
                    UI("Fog density").Set(i);
                    p.Begin(cam);
                    if(p.fog.value!=(i>0) || (i==100 && p.distance.value!=zone) ||
                       (i>0 && Math.Abs(zone/p.distance.value-Math.Min(zone,i/100f))>.00001f))throw new Exception("density");
                    p.End();
                    if(!p.fog.value || p.distance.value!=zone)throw new Exception("restore");
                }
            }
            Console.WriteLine("PASS 804 density and restoration cases");
            p.fog.value=false;p.Begin(cam);Check(!UI("Fog density").Read().Supported && !p.fog.value);p.End();
            p.fog.value=true;p.distance.value=400;p.Begin(cam);Check(p.distance.value==200);p.End();
            p.distance.value=140;p.Begin(cam);Check(p.distance.value==70);p.End();
            UI("Fog density").ResetOne();
            p.Begin(cam);Check(p.distance.value==140 && UI("Fog density").Read().Value==100);p.End();
            p.Begin(cam);Check(p.bloom.value==.25f && p.rgb.value.b==1.5f);p.End();
            UI("Intensity").Set(75);UI("Contrast").Set(-250);UI("Filter R").Set(255);
            UI("Fog density").Set(0);UI("Mode").Set(0);
            p.Begin(cam);
            Check(p.bloom.value==.75f && p.contrast.value==-100);
            Check(p.rgb.value.r==1 && p.rgb.value.a==.4f && p.rgb.value.b==1.5f);
            Check(UI("Filter B").NativeLabel().Contains("native"));

            Check(!p.fog.value && p.mode.value==0);p.End();
            Check(p.bloom.value==.25f && p.contrast.value==-40 && p.fog.value && p.mode.value==2);
            p.bloom.value=.12f;p.Begin(cam);Check(p.bloom.value==.75f && UI("Intensity").Native()==12);p.End();Check(p.bloom.value==.12f);
            UI("Bloom").Set(0);p.Begin(cam);Check(p.bloom.value==0);p.End();
            UI("Bloom").Set(1);p.Begin(cam);Check(p.bloom.value==.75f);p.End();
            p.allowed=false;p.Begin(cam);Check(p.bloom.value==.12f && !UI("Bloom").Read().Supported);p.End();
            p.allowed=true;p.Begin(cam);p.Release();Check(p.bloom.value==.12f);
            p=new GraphicsPanel(dir);p.Begin(cam);Check(p.bloom.value==.75f && !p.fog.value);p.End();
            UI("Intensity").ResetEffect();p.Begin(cam);Check(p.bloom.value==.25f && p.contrast.value==-100);p.End();
            p.Reset();p.Begin(cam);Check(p.bloom.value==.25f && p.contrast.value==-40 && p.fog.value && p.mode.value==2);p.End();
            p.bloom.value=0;p.Begin(cam);p.End();UI("Bloom").Set(1);p.Begin(cam);Check(p.bloom.value==.25f);
            p.bloom.value=.6f;p.End();Check(p.bloom.value==.6f);
            File.WriteAllText(path,"Test/Contrast=52\nTest/Intensity=101");
            p=new GraphicsPanel(dir);p.Begin(cam);Check(p.contrast.value==-40);p.End();
            UI("Contrast").Set(90);p.Begin(cam);p.Check();Check(p.contrast.value==-40 && !UI("Contrast").Read().Supported);
            Console.WriteLine("PASS graphics assertions="+count);
        }
        finally{File.Delete(Path.Combine(dir,"graphics-v2.cfg"));if(File.Exists(path))File.Delete(path);if(Directory.Exists(dir))Directory.Delete(dir);}
    }
}
