using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Astra.ReflectionTest;

namespace Astra.ControlCenter
{
    // Only the active game camera is eligible. Never mutate the pipeline's NativeArray or GPU buffer.
    internal sealed partial class SoftnessPass : IDisposable
    {
        const string Hash="C25AAFFCC126FC9D3119E9E24338562A62BFCB4786D135B30CB15CEC0B527E00";
        const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        sealed class Hook:CustomPass
        {
            readonly SoftnessPass owner;
            readonly bool finish;
            internal Hook(SoftnessPass owner,bool finish)
            {
                this.owner=owner; this.finish=finish;
                name=finish?"Astra restore native lights":"Astra spotlight softness";
                targetColorBuffer=TargetBuffer.None;
                targetDepthBuffer=TargetBuffer.None;
            }
            protected override void Execute(CustomPassContext ctx)=>owner.Run(ctx,finish);
        }
        readonly Softness state;
        readonly Intensity points,spots;
        readonly Hook before,after;
        readonly Camera camera;
        readonly int property=Shader.PropertyToID("_LightDatas");
        FieldInfo builder,loop;
        PropertyInfo lights,count,buffer;
        MethodInfo reinterpret;
        GraphicsBuffer native,copy;
        SpotRecord[] scratch;
        bool failed,bound,disposed,prepared;
        int preparedFrame,lastComplete=-1,lastRequest=-1,lastCount=-1;
        internal SoftnessPass(Reflections section,Camera camera)
        {
            this.section=section; state=section.Softness; points=section.Points; spots=section.Spots; this.camera=camera;
            before=new Hook(this,false); after=new Hook(this,true);
            try
            {
                Validate();
                CustomPassVolume.RegisterGlobalCustomPass(CustomPassInjectionPoint.BeforeRendering,before);
                CustomPassVolume.RegisterGlobalCustomPass(CustomPassInjectionPoint.AfterPostProcess,after);
            }
            catch(Exception e){Block(e);}
        }

        void Validate()
        {
            var type=typeof(HDRenderPipeline);
            var assembly=type.Assembly;
            using(var sha=SHA256.Create())
            using(var stream=File.OpenRead(assembly.Location))
                if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")!=Hash)
                    throw new InvalidOperationException("HDRP binary mismatch");
            var record=assembly.GetType(type.Namespace+".LightData",true);
            if(Marshal.SizeOf(record)!=SpotRecord.Bytes || Marshal.SizeOf<SpotRecord>()!=SpotRecord.Bytes ||
               Marshal.OffsetOf(record,"lightType").ToInt32()!=48 ||
               Marshal.OffsetOf(record,"minRoughness").ToInt32()!=152 ||
               Marshal.OffsetOf(record,"size").ToInt32()!=176 ||
               Marshal.OffsetOf(record,"specularDimmer").ToInt32()!=200 ||
               Convert.ToInt32(Enum.Parse(record.GetField("lightType",Flags).FieldType,"Point"))!=1 ||
               Convert.ToInt32(Enum.Parse(record.GetField("lightType",Flags).FieldType,"Spot"))!=2)
                throw new InvalidOperationException("LightData layout mismatch");
            builder=type.GetField("m_GpuLightsBuilder",Flags);
            loop=type.GetField("m_LightLoopLightData",Flags);
            buffer=loop.FieldType.GetProperty("lightData",Flags);
            lights=builder.FieldType.GetProperty("lights",Flags);
            count=builder.FieldType.GetProperty("lightsCount",Flags);
            if(lights.PropertyType!=typeof(NativeArray<>).MakeGenericType(record) ||
               count.PropertyType!=typeof(int) || buffer.PropertyType!=typeof(GraphicsBuffer))
                throw new InvalidOperationException("Missing HDRP light data");
            reinterpret=lights.PropertyType.GetMethod("Reinterpret",new[]{typeof(int)}).MakeGenericMethod(typeof(SpotRecord));
        }
        void Block(Exception e)
        {
            if(!failed)Controls.Log("softness unavailable: "+e.GetType().Name+" "+e.Message);
            failed=true; state.Clear(); ReleaseCapture();
        }
        internal void Check()
        {
            CheckCapture();
            if(bound || prepared)
            {
                RestoreFallback();
                Block(new InvalidOperationException("missing paired pass"));
            }
            if(Time.frameCount-lastComplete>2)state.Clear();
        }
        void RestoreFallback()
        {
            if(bound && native!=null && native.IsValid())Shader.SetGlobalBuffer(property,native);
            prepared=bound=false;
        }
        void Run(CustomPassContext ctx,bool finish)
        {
            if(disposed || !camera || (failed && !finish))return;
            if(ctx.hdCamera.camera!=camera){RunCapture(ctx,finish);return;}
            try
            {
                if(finish)
                {
                    if(bound)ctx.cmd.SetGlobalBuffer(property,native);
                    bound=false;
                    if(!failed && prepared && preparedFrame==Time.frameCount)
                    {lastComplete=Time.frameCount;state.Ready=true;}
                    prepared=false;
                    return;
                }
                if(failed)return;
                if(prepared || bound)throw new InvalidOperationException("overlapping render requests");
                if(camera.cameraType!=CameraType.Game || camera!=Camera.main || camera.targetTexture ||
                   GameState.State!=GameStateEnum.Playing || !ctx.hdCamera.frameSettings.IsEnabled(FrameSettingsField.DirectSpecularLighting))
                {state.Clear();return;}
                var pipe=RenderPipelineManager.currentPipeline as HDRenderPipeline;
                if(pipe==null)throw new InvalidOperationException("pipeline changed");
                var source=builder.GetValue(pipe);
                int n=(int)count.GetValue(source);
                native=(GraphicsBuffer)buffer.GetValue(loop.GetValue(pipe));
                if(native==null || !native.IsValid() || native.stride!=SpotRecord.Bytes ||
                   n<0 || n>native.count || native.count>8192)
                    throw new InvalidOperationException("light buffer bounds");
                prepared=true; preparedFrame=Time.frameCount;
                state.Count=0; section.PointCount=0;
                bool pointRequested=points.Begin();
                bool spotRequested=spots.Begin();
                bool suppress=SpotIntegration.Suppress(section);
                if(n==0){lastPoint=-1;points.Report();spots.Report();return;}
                var view=(NativeArray<SpotRecord>)reinterpret.Invoke(lights.GetValue(source),new object[]{SpotRecord.Bytes});
                if(!view.IsCreated || n>view.Length)throw new InvalidOperationException("CPU light list bounds");
                int request=state.Requested;
                bool apply=state.Ready && request>0;
                int pointSoft=state.Ready && section.Settings.Spec && section.Targets.Sampled && section.Targets.SpecEffective?section.Settings.PointSoft:0;
                if(apply || suppress || pointRequested || spotRequested || pointSoft>0)
                {
                    if(copy==null || copy.count!=native.count)
                    {
                        copy?.Dispose();
                        copy=new GraphicsBuffer(GraphicsBuffer.Target.Structured,native.count,SpotRecord.Bytes);
                        scratch=new SpotRecord[native.count];
                    }
                    NativeArray<SpotRecord>.Copy(view,scratch,n);
                }
                int sample=-1,pointSample=-1;
                bool changed=false;
                for(int i=0;i<n;i++)
                {
                    var row=view[i];
                    if(row.lightType==1)
                    {
                        changed |= points.Visit(row,scratch,i);
                        if(Reflections.PointFloor(row,pointSoft,out float resultPoint))
                        {
                            if(pointSample<0)pointSample=i;
                            section.PointCount++;
                            if(pointSoft>0){scratch[i].minRoughness=resultPoint;changed=true;}
                        }
                    }
                    else if(row.lightType==2)
                        changed |= SpotIntegration.Visit(row,scratch,i,state,spots,suppress,apply,request,ref sample);
                }
                if(changed || (sample>=0 && apply))
                {
                    ctx.cmd.SetBufferData(copy,scratch,0,0,n);
                    ctx.cmd.SetGlobalBuffer(property,copy);
                    bound=true;
                }
                points.Report();spots.Report();
                if(pointSample<0)lastPoint=-1;
                else if(state.Ready && lastPoint!=pointSoft)
                {
                    float initial=view[pointSample].minRoughness;
                    Controls.Log($"Point softness camera={camera.GetInstanceID()} requested={pointSoft}% eligible={section.PointCount} sample={pointSample} original={initial:G6} appliedCPU={(pointSoft>0?scratch[pointSample].minRoughness:initial):G6} queued={pointSoft>0}");
                    lastPoint=pointSoft;
                }
                if(sample<0){lastCount=0;return;}
                if((apply || request==0) && (lastRequest!=request || lastCount!=state.Count))
                {
                    var original=view[sample];
                    float result=apply?scratch[sample].minRoughness:original.minRoughness;
                    Controls.Log($"softness requested={request}% eligible={state.Count} sample={sample} radius={Math.Sqrt(original.radiusSquared):G5} minRoughness original={original.minRoughness:G6} appliedCPU={result:G6} queued={apply} shadowParameters=unchanged");
                    lastCount=state.Count; lastRequest=request;
                }
            }
            catch(Exception e){Block(e);}
        }
        public void Dispose()
        {
            if(disposed)return;
            disposed=true;state.Clear(); ReleaseCapture();
            CustomPassVolume.UnregisterGlobalCustomPass(CustomPassInjectionPoint.BeforeRendering,before);
            CustomPassVolume.UnregisterGlobalCustomPass(CustomPassInjectionPoint.AfterPostProcess,after);
            RestoreFallback();
            copy?.Dispose();copy=null;native=null;scratch=null;
        }
    }
}
