using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Vector2=UnityEngine.Vector2;

namespace Astra.ControlCenter
{
    // 0.3.16: read-only view of HDRP 17.2's exposure history for EyeGuard. Used only while Eye Adaptation is ON.
    // Both members are internal. If one is missing, Eye Adaptation works as in 0.3.15, without the guard.
    internal sealed class ExposureHistory
    {
        const BindingFlags Any=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly FieldInfo ResetField=typeof(HDCamera).GetField("resetPostProcessingHistory",Any);
        static readonly PropertyInfo Textures=typeof(HDCamera).GetProperty("currentExposureTextures",Any);
        // Before a frame is recorded, "previous" is the texture that the last frame wrote and this frame will use.
        static readonly FieldInfo Written=Textures?.PropertyType.GetField("previous",Any);
        readonly Queue<int> frames=new Queue<int>();
        readonly Action<int,float> observe;
        readonly Action<AsyncGPUReadbackRequest> done;
        bool broken;
        internal ExposureHistory(Action<int,float> observe)
        {
            this.observe=observe;done=Done;
            if(ResetField?.FieldType!=typeof(bool) || Written?.FieldType!=typeof(RTHandle) || !UnityEngine.SystemInfo.supportsAsyncGPUReadback)
                Fail("members or readback missing");
        }
        internal bool Reset(HDCamera cam)=>!broken && (bool)ResetField.GetValue(cam);
        internal void Request(HDCamera cam,int frame)
        {
            if(broken || frames.Count>=8)return;
            try
            {
                var texture=(RTHandle)Written.GetValue(Textures.GetValue(cam));
                if(texture==null || !texture.rt || !texture.rt.IsCreated())return;
                AsyncGPUReadback.Request(texture.rt,0,done);
                frames.Enqueue(frame);
            }
            catch(Exception e){Fail(e.Message);}
        }
        void Done(AsyncGPUReadbackRequest r)
        {
            if(frames.Count==0)return;
            int frame=frames.Dequeue();
            if(broken || r.hasError)return;
            var data=r.GetData<Vector2>();
            if(data.Length>0)observe(frame,data[0].y);
        }
        void Fail(string why){broken=true;Astra.ReflectionTest.Controls.Log("eye adaptation guard unavailable: "+why);}
    }
}
