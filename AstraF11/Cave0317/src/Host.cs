using System;
using System.IO;
using System.Collections.Generic;
using Astra.ControlCenter;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Astra.ReflectionTest
{
    public sealed partial class ReflectionMenu : FortressCraftMod
    {
        static ReflectionMenu owner;
        readonly Controls controls = new Controls();
        const KeyCode Key = KeyCode.KeypadDivide;
        bool registered, running, open, activated, closing, failed, visible;
        CursorLockMode previous;
        float next;
        Camera target;
        Preferences preferences;
        SoftnessPass softnessPass;
        Reflections section;
        Surface surface;
        GraphicsPanel graphics;
        ISection attached;
        PhoenixUltraGI.NativeObserver gi;
        SettingsShare share;
        public override ModRegistrationData Register()
        {
            registered = !Application.isBatchMode;
            OnEnable();
            return new ModRegistrationData();
        }
        void OnEnable()
        {
            if (!registered || failed || running || owner || !isActiveAndEnabled) return;
            var folder = Path.Combine(Application.persistentDataPath, "PhoenixUltraGI");
            var v2=Path.Combine(folder,"reflections-v2.cfg");
            var v3=Path.Combine(folder,"reflections-v3.cfg");
            var v4=Path.Combine(folder,"reflections-v4.cfg");
            preferences=new Preferences(Path.Combine(folder,"reflections-v5.cfg"),Controls.Log,File.Exists(v4)?v4:File.Exists(v3)?v3:
                File.Exists(v2)?v2:Path.Combine(folder,"reflections-v1.cfg"));
            section = new Reflections(controls, preferences);
            graphics=new GraphicsPanel(folder);
            try {
                gi=gameObject.AddComponent<PhoenixUltraGI.NativeObserver>();
                gi.Connect(folder);
            } catch(Exception e) { Debug.LogException(e); if(gi) Destroy(gi); gi=null; }
            ConnectLive(folder);
            share=ConnectShare(folder);
            RenderPipelineManager.beginCameraRendering+=BeginGraphics;
            owner = this; running = true;
            RenderPipelineManager.endCameraRendering += Rendered;
            RenderPipelineManager.beginContextRendering += BeginLights;
            RenderPipelineManager.endContextRendering += EndLights;
            Controls.Log("Control Center "+Release.Version+" experimental registered / Numpad Divide");
        }
        // 0.3.17. The list and its order are part of the settings schema: see ShareCode.
        SettingsShare ConnectShare(string folder)
        {
            try
            {
                var items=new List<ShareItem>();
                if(gi)items.AddRange(gi.ShareItems());
                items.AddRange(section.ShareItems());
                items.AddRange(graphics.ShareItems());
                bool Save()
                {
                    if(preferences.Dirty)preferences.Flush();
                    bool stored=!preferences.Dirty;
                    stored&=graphics.SaveNow();
                    return (!gi || gi.SaveNow()) && stored;
                }
                return new SettingsShare(items,gi,folder,()=>GUIUtility.systemCopyBuffer,text=>GUIUtility.systemCopyBuffer=text,Save,
                    scope=>scope==ShareScope.Eye || PhoenixUltraGI.NativeObserver.LocalWorld?null:"Global Illumination can only change in local single-player.",Controls.Log);
            }
            catch(Exception e){Controls.Log("share settings unavailable "+e);return null;}
        }
        void BeginGraphics(ScriptableRenderContext context,Camera cam)
        {
            if(!running || !activated || !target || cam!=target || cam!=Camera.main || cam.targetTexture || GameState.State!=GameStateEnum.Playing)return;
            graphics.Begin(cam);
        }
        void BeginLights(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!running || !activated || preferences.Spot || !target || !cameras.Contains(target)
                || GameState.State != GameStateEnum.Playing) return;
            try { section.Highlights.Begin(); } catch (Exception e) { Fail(e); }
        }
        void EndLights(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!running || !target || !cameras.Contains(target)) return;
            graphics.End();
            try { section.Highlights.End(); } catch (Exception e) { Fail(e); }
        }
        void Rendered(ScriptableRenderContext context, Camera cam)
        {
            if(running && cam==target)graphics.End();
            if (!running || !activated || !target || cam != target || (!open && softnessPass==null && !section.Pending && controls.Ssr && controls.Spec)) return;
            try { controls.Sample(cam); } catch (Exception e) { Fail(e); }
        }
        void Fail(Exception e) { failed = true; Debug.LogException(e); OnDisable(); }
        void OnDisable()
        {
            if (!running) return;
            running = false;
            live.Stop("shutdown");
            if(gi){ gi.Disconnect(); Destroy(gi); gi=null; }
            RenderPipelineManager.beginCameraRendering-=BeginGraphics;
            RenderPipelineManager.endCameraRendering -= Rendered;
            RenderPipelineManager.beginContextRendering -= BeginLights;
            RenderPipelineManager.endContextRendering -= EndLights;
            owner = null;
            try { Close(); } finally { preferences.Flush(); ReleaseGraphics(); target = null; activated = false; }
        }
        void ReleaseGraphics()
        {
            graphics.Release();
            try { try { softnessPass?.Dispose(); } finally { softnessPass=null; section.Highlights.Release(); } }
            finally { controls.Release(); }
        }
        void OnDestroy() => OnDisable();
        void OnApplicationFocus(bool focused)
        {
            if (!running) return;
            live.Focus(focused);
            if (!focused) Close("focus"); // the menu closes; an active or switched-on live session goes on
        }
        static bool Busy()
        {
            var snapshot = PhoenixInput.CreateBindingSnapshot();
            foreach (var binding in PhoenixInput.Bindings)
                for (int i = 0; i < 2; i++)
                {
                    var path = snapshot.Get(binding.Id, i) ?? "";
                    if (path.IndexOf("numpadDivide", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       path.IndexOf("KeypadDivide", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
            return false;
        }
        static bool Held() => PhoenixInput.PhysicalMouseButton(0, 0) ||
            PhoenixInput.PhysicalMouseButton(1, 0) || PhoenixInput.PhysicalMouseButton(2, 0);
        void Close(string reason = "shutdown")
        {
            if (!open) return;
            open = closing = false;
            if (ReferenceEquals(PhoenixInput.TextInputOwner, this))
            {
                PhoenixInput.EndTextInput(this);
                Cursor.lockState = previous; Cursor.visible = visible;
            }
            surface?.Dispose(); surface = null; attached = null;
            preferences.Flush(); graphics.Save();
            live.MenuClosed(reason, Time.realtimeSinceStartupAsDouble, DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Controls.Log($"menu closed reason={reason} frame={Time.frameCount}");
        }
        void LateUpdate()
        {
            if (!running) return;
            try { Tick(); } catch (Exception e) { Fail(e); }
        }
        void Tick()
        {
            graphics.Check();
            section.Highlights.Finish();
            var world = WorldScript.instance;
            var player = world == null ? null : world.localPlayerInstance;
            var cam = player == null ? null : player.PlayerCamera;
            if (GameState.State != GameStateEnum.Playing || !GameState.PlayerSpawnedAndHadUpdates ||
                !cam || !cam.isActiveAndEnabled || cam != Camera.main || cam.targetTexture ||
                !(GraphicsSettings.currentRenderPipeline is HDRenderPipelineAsset) ||
                !cam.TryGetComponent<HDAdditionalCameraData>(out var hd))
            {
                Close("game/camera gate"); live.Stop("game/camera gate"); ReleaseGraphics(); target = null;
                if (GameState.State != GameStateEnum.Playing) activated = false;
                return;
            }
            if (target != cam)
            {
                Close("camera changed"); live.Stop("camera changed"); ReleaseGraphics(); target = cam; next = 0;
                if (activated) section.Begin();
            }
            // Emergency STOP: the bare key, also while another game window is open or input is blocked after a window change.
            if (live.Active && Application.isFocused && PhoenixInput.PhysicalKey(Key, 1)) live.Stop("menu key");
            if (!open && Application.isFocused && Cursor.lockState == CursorLockMode.Locked &&
                PhoenixInput.GameplayInputAllowed && PhoenixInput.TextInputOwner == null &&
                PhoenixInput.GetKeyDown(Key) && !Held())
            {
                if (Busy()) { Controls.Log("key already bound; blocked"); return; }
                attached = Integration.Additional;
                surface = new Surface(graphics.Pages(section.Pages(attached)),share,()=>graphics.Timing,()=>{section.RestoreDefaults();graphics.Reset();live.Arm(false);if(gi)gi.RestoreDefaults();});
                try
                {
                    if (!surface.Open()) { Controls.Log("No active display panel with theme"); return; }
                    previous = Cursor.lockState; visible = Cursor.visible;
                    open = true; next = 0; controls.Sampled = false;
                    PhoenixInput.BeginTextInput(this);
                }
                finally { if (!open) { surface.Dispose(); surface = null; attached = null; } }
                Controls.Log($"Control Center open frame={Time.frameCount}");
            }
            else if (open && (PhoenixInput.TextKeyDown(Key, this) || PhoenixInput.TextKeyDown(KeyCode.Escape, this)))
                closing = true;
            if (open)
            {
                if (!PhoenixInput.OwnsTextInput(this)) Close("input ownership");
                else if (PhoenixInput.GameplayInputAllowed) Close("gameplay input");
                else if (!Application.isFocused) Close("focus");
                else if (!surface.Alive) Close("panel detached");
                else if (!ReferenceEquals(attached, Integration.Additional)) Close("module changed");
                else if (closing && !Held()) Close("user");
            }
            if (open && !activated) { activated = true; section.Begin(); }
            if (!activated) return;
            if (open || live.Active) exposure.Poll(cam);
            live.Tick(Time.realtimeSinceStartupAsDouble);
            if(open || !preferences.Spot || preferences.Softness>0 || preferences.PointPower<100 || preferences.SpotPower<100 || preferences.PointSoft>0 || preferences.Capture<100)
            {
                softnessPass ??= new SoftnessPass(section,target);
                softnessPass.Check();
            }
            else if(softnessPass!=null) { softnessPass.Dispose();softnessPass=null; }
            if ((open || preferences.Capture<100 || section.Pending || section.Highlights.Active || !controls.Ground || controls.Percent != 100 || !controls.Spec || !controls.Ssr)
                && Time.unscaledTime >= next)
            {
                controls.Sync(hd); next = Time.unscaledTime + 0.15f;
                section.ApplyPending();
                section.Highlights.Sync(Time.unscaledTime, open);
            }
            if (!open) return;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            var mouse = PhoenixInput.MousePosition;
            bool held = PhoenixInput.PhysicalMouseButton(0, 0);
            if (!closing && !surface.Update(new Vector2(mouse.x, Screen.height - mouse.y),
                PhoenixInput.PhysicalMouseButton(0, 1), held)) closing = true;
            if(!held)graphics.Save();
            if (!held && preferences.Dirty && !preferences.Failed) preferences.Flush();
        }
    }
}


