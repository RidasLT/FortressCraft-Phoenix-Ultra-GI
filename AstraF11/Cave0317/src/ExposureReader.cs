using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Astra.ControlCenter
{
    // 0.3.14: read-only copy of HDRP's 1x1 exposure texture (x multiplier, y EV100), at most 10 times per second and
    // only while the menu is open or Live Tuning runs. HDCamera.currentExposureTextures is internal in HDRP 17.2.
    internal sealed class ExposureReader
    {
        const BindingFlags Any=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly PropertyInfo Textures=typeof(HDCamera).GetProperty("currentExposureTextures",Any);
        static readonly FieldInfo Current=Textures?.PropertyType.GetField("current",Any);
        bool pending,broken;
        double next,at=double.NegativeInfinity;
        internal float Multiplier{get;private set;}
        internal float Ev{get;private set;}
        internal bool Fresh=>Time.realtimeSinceStartupAsDouble-at<1;
        internal string Text=>broken?"Unavailable":!Fresh?"Waiting":FormattableString.Invariant($"{Ev:0.0} EV  (x{Multiplier:0.0})");
        internal void Poll(Camera cam)
        {
            double now=Time.realtimeSinceStartupAsDouble;
            if(broken || pending || now<next || !cam)return;
            next=now+.1;
            try
            {
                if(Current==null)throw new MissingMemberException("HDCamera.currentExposureTextures");
                var texture=(RTHandle)Current.GetValue(Textures.GetValue(HDCamera.GetOrCreate(cam)));
                if(texture==null || !texture.rt)return;
                pending=true;
                AsyncGPUReadback.Request(texture.rt,0,r=>{
                    pending=false;
                    if(r.hasError)return;
                    var data=r.GetData<Vector2>();
                    if(data.Length==0)return;
                    Multiplier=data[0].x;Ev=data[0].y;at=Time.realtimeSinceStartupAsDouble;
                });
            }
            catch(Exception e){broken=true;pending=false;Astra.ReflectionTest.Controls.Log("exposure readback unavailable "+e.Message);}
        }
    }
}
