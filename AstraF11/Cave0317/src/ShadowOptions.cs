using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using F=UnityEngine.Rendering.HighDefinition.FrameSettingsField;
using Astra.ReflectionTest;

namespace Astra.ControlCenter
{
    internal sealed partial class GraphicsPanel
    {
        static readonly FieldInfo ContactTarget=typeof(HDRenderPipeline).GetField("m_ContactShadows",BindingFlags.Instance|BindingFlags.NonPublic);
        static readonly FieldInfo ContactIndex=typeof(HDRenderPipeline).GetField("m_ContactShadowIndex",BindingFlags.Instance|BindingFlags.NonPublic);
        int contactCamera,contactFrame=-100,casters=-1;
        bool samplingFailed;
        partial void ProbeShadows()
        {
            if(samplingFailed || !Flag(F.ContactShadows) || ContactIndex==null || ContactTarget==null)return;
            try
            {
                var pipeline=RenderPipelineManager.currentPipeline as HDRenderPipeline;
                if(pipeline==null || !ReferenceEquals(ContactTarget.GetValue(pipeline),Get<ContactShadows>()))return;
                int count=(int)ContactIndex.GetValue(pipeline);
                if(contactCamera!=cameraId || (casters>0)!=(count>0))
                    Controls.Log($"Shadows/Contact camera={cameraId} assignedMasks={count}");
                contactCamera=cameraId;contactFrame=Time.frameCount;casters=count;
            }
            catch(Exception e){samplingFailed=true;Controls.Log("Shadows/Contact unavailable "+e.Message);}
        }
        void ShadowOptions(Tab page,Func<bool> hasSun)
        {
            bool Pcss()=>hasSun() && Flag(F.ShadowMaps) && !Flag(F.RayTracing) &&
                sun.shadows==LightShadows.Soft && sunData.shadowDimmer>0 && sunData.shadowUpdateMode==ShadowUpdateMode.EveryFrame &&
                sunData.softnessScale>0 && sunData.angularDiameter*sunData.softnessScale>=.01f &&
                sunData.angularDiameter*sunData.softnessScale<=10f &&
                GraphicsSettings.currentRenderPipeline is HDRenderPipelineAsset asset &&
                asset.currentPlatformRenderPipelineSettings.hdShadowInitParams.directionalShadowFilteringQuality==HDShadowFilteringQuality.High;
            var softness=Add(page,"Sun softness","Sun softness",25,200,"%");
            Bind<float>(new[]{softness},Pcss,()=>sunData.softnessScale,v=>sunData.softnessScale=v,
                x=>x*(softness.Sample(100)/100f),true);
            ContactShadows Contact()=>Get<ContactShadows>();
            bool Ready()=>Flag(F.ContactShadows) && !samplingFailed && contactCamera==cameraId &&
                Time.frameCount-contactFrame<=2 && casters>0 && Contact() && Contact().length.value>0;
            Switch(page,"Contact shadows","Contact shadows",Ready,()=>Contact().enable);
            bool Active()=>Ready() && Contact().enable.value;
            Number(page,"Contact shadows","Contact intensity",Active,()=>Contact().opacity,0,100,100,"%");
            var distance=Add(page,"Contact shadows","Contact distance",1,200," m");
            Volume<float>(new[]{distance},()=>Active() && Contact().minDistance.value<199,()=>Contact().maxDistance,x=>{
                distance.Sample(Mathf.RoundToInt(x));
                distance.NativeText=x>200 || x<1 || Math.Abs(x-distance.Original)>.00001f?x:(float?)null;
                return distance.Desired.HasValue?Math.Max(Contact().minDistance.value+1,distance.Desired.Value):x;
            });
        }
    }
}
