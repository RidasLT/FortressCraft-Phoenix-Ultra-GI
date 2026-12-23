using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Astra.ControlCenter
{
    // 0.3.17: read-only view of the brightness histogram that HDRP 17.2 builds for Eye Adaptation (128 counters, 512 bytes).
    // Asked before a frame is recorded, so it still holds the previous frame. Without the private member Natural Vision is not offered.
    internal sealed class SceneMeter
    {
        static readonly FieldInfo Histogram=typeof(HDRenderPipeline).GetField("m_HistogramBuffer",BindingFlags.Instance|BindingFlags.NonPublic);
        readonly Action<float> observe;
        readonly Action<AsyncGPUReadbackRequest> done;
        int pending;
        internal bool Broken{get;private set;}
        internal SceneMeter(Action<float> observe)
        {
            this.observe=observe;done=Done;
            if(Histogram?.FieldType!=typeof(ComputeBuffer) || !SystemInfo.supportsAsyncGPUReadback)Fail("member or readback missing");
        }
        internal void Request()
        {
            if(Broken || pending>=8)return;
            try
            {
                var buffer=RenderPipelineManager.currentPipeline is HDRenderPipeline p?(ComputeBuffer)Histogram.GetValue(p):null;
                if(buffer==null || !buffer.IsValid() || buffer.count!=128)return;
                AsyncGPUReadback.Request(buffer,done);
                pending++;
            }
            catch(Exception e){Fail(e.Message);}
        }
        void Done(AsyncGPUReadbackRequest r)
        {
            pending=Math.Max(0,pending-1);
            if(Broken || r.hasError)return;
            var data=r.GetData<uint>();
            if(data.Length<128)return;
            var mean=VisionModel.Mean(i=>data[i],128,EyeModel.MeterMin,EyeModel.MeterMax,EyeModel.LowPercent,EyeModel.HighPercent);
            if(mean is float ev)observe(ev);
        }
        void Fail(string why){Broken=true;Astra.ReflectionTest.Controls.Log("natural vision unavailable: "+why);}
    }
}
