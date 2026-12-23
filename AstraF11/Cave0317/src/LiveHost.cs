using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Astra.ControlCenter;
using UnityEngine;

namespace Astra.ReflectionTest
{
    // 0.3.14: connects Live Tuning to the menu parameters and to the game's own frame.
    public sealed partial class ReflectionMenu
    {
        LiveSession live;
        ExposureReader exposure;
        void ConnectLive(string folder)
        {
            exposure=new ExposureReader();
            graphics.ExposureText=()=>exposure.Text;
            live=new LiveSession(Path.Combine(folder,"live"),LiveTargets,ScreenCapture.CaptureScreenshot,LiveReadings,
                "time,frame,ev,multiplier,gpu_ms,x,y,z,yaw,pitch,depth_lerp,room,sun,scene_ev,vision_dark,vision_glare",LiveTrace,Controls.Log);
            section.Development=new Parameter("Live Tuning",()=>new Reading(true,PhoenixUltraGI.NativeObserver.LocalWorld,live.Armed?1:0,
                live.Armed?"Starts on close":live.Ended?"Session ended":"NUM / stops it"),v=>live.Arm(v==1))
                {ResetOne=()=>live.Arm(false),Native=()=>0,NativeLabel=()=>"OFF"};
        }
        // The complete allowlist. Values are the menu's own integer steps.
        IReadOnlyDictionary<string,Parameter> LiveTargets()
        {
            var map=new Dictionary<string,Parameter>(StringComparer.Ordinal);
            void Add(string key,IReadOnlyList<Parameter> rows,string name)
            {
                if(rows!=null)foreach(var p in rows)if(p.Name==name){map.Add(key,p);return;}
                Controls.Log("live parameter missing "+key);
            }
            if(gi)
            {
                Add("gi.enabled",gi.Parameters,"GI Enabled");
                Add("gi.intensity",gi.Parameters,"GI Intensity");
                Add("gi.distance",gi.Parameters,"Trace Distance");
                Add("gi.quality",gi.Parameters,"GI Quality");
                Add("gi.resolution",gi.Parameters,"GI Resolution");
                Add("gi.softness",gi.Parameters,"GI Softness");
                Add("gi.stability",gi.Parameters,"GI Stability");
                Add("gi.view",gi.DiagnosticRows,"GI View");
            }
            Add("exposure.comp",graphics.Rows("Lighting"),"Exposure comp.");
            var eye=graphics.Rows("Eye Adaptation");
            Add("eye.enabled",eye,"Eye Adaptation");
            Add("eye.strength",eye,"Adaptation Strength");
            Add("eye.boost",eye,"Maximum Dark Boost");
            Add("eye.dark",eye,"Light to Dark Time");
            Add("eye.light",eye,"Dark to Light Time");
            Add("vision.enabled",eye,"Natural Vision");
            Add("vision.desaturation",eye,"Dark Desaturation");
            Add("vision.shift",eye,"Dark Color Shift");
            Add("vision.glare",eye,"Light Recovery Glare");
            return map;
        }
        static string N(double v)=>v.ToString("0.####",CultureInfo.InvariantCulture);
        string LiveTrace()
        {
            var t=target?target.transform:null;
            var p=t?t.position:Vector3.zero;var a=t?t.eulerAngles:Vector3.zero;
            var player=WorldScript.instance?.localPlayerInstance;
            return string.Join(",",N(Time.realtimeSinceStartupAsDouble),Time.frameCount.ToString(CultureInfo.InvariantCulture),
                exposure.Fresh?N(exposure.Ev):"",exposure.Fresh?N(exposure.Multiplier):"",N(graphics.GpuMs),N(p.x),N(p.y),N(p.z),N(a.y),N(a.x),
                N(SurvivalAtmospherics.mrLerpedDepth),player?player.CurrentRoomID.ToString(CultureInfo.InvariantCulture):"",
                SunControl.instance?N(SunControl.instance.CurrentIntensity):"",N(graphics.VisionReading.scene),N(graphics.VisionReading.dark),N(graphics.VisionReading.glare));
        }
        string LiveReadings()
        {
            var b=new StringBuilder();
            b.Append("trace=").Append(LiveTrace()).Append('\n');
            b.Append("screen=").Append(Screen.width).Append('x').Append(Screen.height).Append('\n');
            foreach(string line in graphics.Overrides())b.Append("override=").Append(line).Append('\n');
            if(gi)b.Append("gi=").Append(gi.LiveReading()).Append('\n');
            return b.ToString();
        }
    }
}
