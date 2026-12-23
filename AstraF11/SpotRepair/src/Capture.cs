using System;
using System.Collections.Generic;
using System.Reflection;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Astra.ReflectionTest;

namespace Astra.ControlCenter
{
    internal sealed partial class SoftnessPass
    {
        readonly Reflections section;
        int lastPoint=-1;
        sealed class ProbeState
        {
            internal int Frame=-100,Count,Last=-1,LastCount=-1,Completed=-1;
            internal Camera Camera;
            internal bool Paired;
        }
        readonly Dictionary<PlanarReflectionProbe,ProbeState> probes=new Dictionary<PlanarReflectionProbe,ProbeState>();
        static readonly FieldInfo Pool=typeof(HDRenderPipeline).GetField("m_ProbeCameraCache",Flags);
        static readonly FieldInfo Map=Pool?.FieldType.GetField("m_Cache",Flags);
        GraphicsBuffer captureNative,captureCopy;
        SpotRecord[] captureRows;
        Camera pending;
        ProbeState current;
        bool captureBound,blocked;
        int lastDiagnostic=-1000, waiting;

        void CheckCapture()
        {
            if(current!=null)StopCapture("missing paired pass");
            int eligible=0;
            foreach(var pair in probes)
                if(pair.Key && section.Targets.HasFloor(pair.Key) && pair.Value.Paired && Time.frameCount-pair.Value.Frame<=2)
                    eligible+=pair.Value.Count;
            section.CaptureCount=eligible;
            if(eligible==0 && !blocked && section.Targets.Count>0 && Time.frameCount-lastDiagnostic>3)
            {
                if(++waiting==90)Controls.Log($"capture unavailable: no recent paired floor pass for player={camera.GetInstanceID()} probes={section.Targets.Count} requested={section.Settings.Capture}% applied=none");
            }
            else waiting=0;
            if(eligible>0)section.CaptureStatus=$"{eligible} light records";
            else if(!blocked && Time.frameCount-lastDiagnostic>3)section.CaptureStatus="No paired pass";
        }
        void StopCapture(string reason)
        {
            if(captureBound && captureNative!=null && captureNative.IsValid())Shader.SetGlobalBuffer(property,captureNative);
            pending=null;current=null;captureBound=false;blocked=true;
            probes.Clear();section.CaptureCount=0;section.CaptureStatus="Unavailable";
            Controls.Log("capture specular unavailable: "+reason);
        }
        void ReleaseCapture()
        {
            if(current!=null)StopCapture("released during capture");
            captureCopy?.Dispose();captureCopy=null;probes.Clear();
            section.CaptureCount=0;section.CaptureStatus="No paired pass";
        }
        void RunCapture(CustomPassContext ctx,bool finish)
        {
            var cam=ctx.hdCamera.camera;
            if(blocked || !cam || cam.cameraType!=CameraType.Reflection)return;
            try
            {
                if(finish)
                {
                    if(current==null || pending!=cam)return;
                    if(captureBound)ctx.cmd.SetGlobalBuffer(property,captureNative);
                    if(current.Last!=current.Completed)
                    {
                        Controls.Log($"capture end camera={cam.GetInstanceID()} paired={current.Frame==Time.frameCount} nativeRebindQueued={captureBound}");
                        current.Completed=current.Last;
                    }
                    captureBound=false;
                    current.Paired=current.Frame==Time.frameCount;
                    current=null;pending=null;
                    return;
                }
                if(failed || bound || camera!=Camera.main || GameState.State!=GameStateEnum.Playing)return;
                if(current!=null){StopCapture("overlapping captures");return;}
                var pipe=RenderPipelineManager.currentPipeline as HDRenderPipeline;
                if(pipe==null)return;
                var cache=Map?.GetValue(Pool.GetValue(pipe)) as Dictionary<(Transform,HDProbe,CubemapFace),(Camera,int)>;
                if(cache==null){StopCapture("probe cache layout");return;}
                PlanarReflectionProbe target=null;
                foreach(var item in cache)
                    if(item.Value.Item1==cam && item.Value.Item2==Time.frameCount && item.Key.Item1==camera.transform &&
                       item.Key.Item2 is PlanarReflectionProbe p && p && section.Targets.HasFloor(p) && p.mode==ProbeSettings.Mode.Realtime)
                    {target=p;break;}
                if(!target)return;
                if(!probes.TryGetValue(target,out var stateProbe))probes[target]=stateProbe=new ProbeState();
                bool paired=stateProbe.Paired && stateProbe.Camera==cam && Time.frameCount-stateProbe.Frame<=2;
                current=stateProbe;pending=cam;
                current.Paired=false;current.Frame=Time.frameCount;current.Camera=cam;current.Count=0;
                bool direct=ctx.hdCamera.frameSettings.IsEnabled(FrameSettingsField.DirectSpecularLighting);
                int request=section.Settings.Capture;
                bool apply=direct && paired && request<100 && section.Targets.Ground && section.Targets.Percent>0;
                int point=0,spot=0;
                float original=0,result=0;
                if(direct)
                {
                    var source=builder.GetValue(pipe);
                    int n=(int)count.GetValue(source);
                    captureNative=(GraphicsBuffer)buffer.GetValue(loop.GetValue(pipe));
                    if(captureNative==null || !captureNative.IsValid() || captureNative.stride!=SpotRecord.Bytes ||
                        n<0 || n>captureNative.count || captureNative.count>8192)throw new InvalidOperationException("capture bounds");
                    if(n>0)
                    {
                        var view=(NativeArray<SpotRecord>)reinterpret.Invoke(lights.GetValue(source),new object[]{SpotRecord.Bytes});
                        if(!view.IsCreated || n>view.Length)throw new InvalidOperationException("capture list");
                        if(apply)
                        {
                            if(captureCopy==null || captureCopy.count!=captureNative.count)
                            {
                                captureCopy?.Dispose();captureCopy=null;
                                captureCopy=new GraphicsBuffer(GraphicsBuffer.Target.Structured,captureNative.count,SpotRecord.Bytes);
                                captureRows=new SpotRecord[captureNative.count];
                            }
                            NativeArray<SpotRecord>.Copy(view,captureRows,n);
                        }
                        for(int i=0;i<n;i++)
                        {
                            var row=view[i];
                            if(!Reflections.ScaleCapture(ref row,apply?request:100))continue;
                            if(current.Count++==0){original=view[i].specularDimmer;result=row.specularDimmer;}
                            if(row.lightType==1)point++;else spot++;
                            if(apply)captureRows[i].specularDimmer=row.specularDimmer;
                        }
                        if(apply && current.Count>0)
                        {
                            ctx.cmd.SetBufferData(captureCopy,captureRows,0,0,n);
                            ctx.cmd.SetGlobalBuffer(property,captureCopy);
                            captureBound=true;
                        }
                    }
                }
                lastDiagnostic=Time.frameCount;
                if(current.Count==0)section.CaptureStatus=direct?"No eligible lights":"Direct specular off";
                int key=request+(paired?200:0)+(captureBound?400:0)+(direct?800:0);
                if(current.Last!=key || (current.LastCount>0)!=(current.Count>0))
                    Controls.Log($"floor={target.name}#{target.GetInstanceID()} camera={cam.GetInstanceID()} direct={direct} priorPair={paired} points={point} spots={spot} requested={request}% original={original:G6} appliedCPU={result:G6} queued={captureBound}");
                current.Last=key;current.LastCount=current.Count;
            }
            catch(Exception e){StopCapture(e.ToString());}
        }
    }
}
