using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace PhoenixUltraGI
{
    public sealed partial class NativeObserver
    {
        private GameObject host;
        private CustomPassVolume volume;
        private Diagnostic pass;
        private Exception fault;
        // During Update retain the original non-Playing fast exit. Only callbacks
        // need the other identities while a transition is in progress.
        private readonly struct View
        {
            internal readonly GameStateEnum State;
            internal readonly WorldScript World;
            internal readonly Camera Player, Main;
            internal readonly HDRenderPipelineAsset Asset;
            internal readonly string Failure, IdentityFailure;

            internal View(GameStateEnum state, bool callback = false)
            {
                this = default;
                State = state;
                if (state != GameStateEnum.Playing && !callback)
                {
                    Failure = "State";
                    return;
                }
                World = WorldScript.instance;
                var local = World == null ? null : World.localPlayerInstance;
                Player = local == null ? null : local.PlayerCamera;
                Main = Camera.main;
                Asset = GraphicsSettings.currentRenderPipeline as HDRenderPipelineAsset;
                IdentityFailure = World == null ? "NoWorld" :
                    local == null ? "NoLocal" :
                    Player == null ? "NoPlayerCamera" :
                    !Player.isActiveAndEnabled ? "Inactive" :
                    Player.cameraType != CameraType.Game ? "PlayerType" :
                    Player.targetTexture != null ? "Offscreen" :
                    Player != Main ? "MainMismatch" :
                    Asset == null ? "NoHDRP" :
                    !Asset.currentPlatformRenderPipelineSettings.supportCustomPass ? "Unsupported" : null;
                Failure = state != GameStateEnum.Playing ? "State" : IdentityFailure;
            }
        }
        partial void SyncPass()
        {
            if (fault != null) throw new InvalidOperationException("pass " + fault);
            var view = new View(GameState.State);
            var camera = view.Failure == null ? view.Player : null;
            var world = view.World;
            var asset = view.Asset;
            if (camera != null && pass != null && pass.Matches(camera, world, asset) &&
                host != null && volume != null && volume.isActiveAndEnabled && volume.targetCamera == camera &&
                volume.customPasses.Count == 1 && volume.customPasses[0] == pass) return;
            DropPass();
            if (camera == null || !Allowed(world)) return;
            host = new GameObject("Phoenix Ultra GI 0.3.4");
            host.SetActive(false);
            volume = host.AddComponent<CustomPassVolume>();
            volume.isGlobal = false;
            volume.targetCamera = camera;
            // T3: after opaque lighting and sky, before fog, transparents and post-processing, so the
            // indirect term is lit like the surfaces it belongs to and fogged with them.
            volume.injectionPoint = CustomPassInjectionPoint.AfterOpaqueAndSky;
            pass = new Diagnostic(this, camera, world, asset);
            gate.Reset(); // A new binding never inherits readiness from an earlier one.
            volume.customPasses.Add(pass);
            if (!Allowed(world)) { DropPass(); return; }
            host.SetActive(true);
            pass.Arm();
            Log($"bind world={Id(world)} camera={Id(camera)} asset={asset.name}#{Id(asset)} armed={pass.Armed}");
        }

        partial void DropPass()
        {
            var old = pass;
            pass = null; // Fence queued graph callbacks before unregistering.
            var go = host;
            host = null;
            volume = null;
            try
            {
                if (go != null)
                {
                    try { go.SetActive(false); }
                    finally { UnityEngine.Object.Destroy(go); }
                }
            }
            finally { old?.EndWindow("detach"); }
            if (old != null) Log($"detach {old.Summary} fault={fault?.Message}");
        }

        private sealed partial class Diagnostic : CustomPass
        {
            private readonly NativeObserver plugin;
            private readonly Camera camera;
            private readonly WorldScript world;
            private readonly HDRenderPipelineAsset asset;
            private int executed, rejected, duplicates, expected, unexpected, details;
            private int last = -1;
            private readonly int boundWorld, boundCamera, boundAsset;
            internal string Summary => $"camera={boundCamera} execute={executed} visible={visible} rejected={rejected} sameFrame={duplicates} drawn={draws} expected={expected} unexpected={unexpected} details={details}";

            internal Diagnostic(NativeObserver p, Camera c, WorldScript w, HDRenderPipelineAsset a)
            {
                plugin = p;
                boundWorld = Id(w);
                boundCamera = Id(c);
                boundAsset = Id(a);
                camera = c;
                world = w;
                asset = a;
                name = "Phoenix GI 0.3.4";
                targetColorBuffer = targetDepthBuffer = TargetBuffer.None;
                clearFlags = ClearFlag.None;
            }

            internal bool Matches(Camera c, WorldScript w, HDRenderPipelineAsset a) =>
                camera == c && world == w && asset == a;

            private static void CountOne(ref int n) { if (n < int.MaxValue) n++; }


            private void Reject(in View v, Camera incoming, string mismatch)
            {
                CountOne(ref rejected);
                var volume = plugin.volume;
                bool attached = volume != null && volume.isActiveAndEnabled &&
                    volume.targetCamera == camera && volume.customPasses.Count == 1 &&
                    volume.customPasses[0] == this;
                bool unloading = v.State == GameStateEnum.LeavingWorld && mismatch == null &&
                    attached && plugin.registered && owner == plugin && plugin.state == GameStateEnum.Playing;
                if (unloading) CountOne(ref expected); else CountOne(ref unexpected);
                if (details >= 8 || plugin.lines >= 120) return;
                details++;
                var type = incoming == null ? "none" : incoming.cameraType.ToString();
                plugin.Log($"reject n={rejected} class={(unloading ? "ExpectedExit" : "Unexpected")} " +
                    $"reason={v.Failure ?? mismatch} mismatch={mismatch ?? "none"} frame={Time.frameCount} " +
                    $"state={v.State} lastUpdate={plugin.state} world={Id(v.World)} boundWorld={boundWorld} " +
                    $"incoming={Id(incoming)} type={type} player={Id(v.Player)} main={Id(v.Main)} bound={boundCamera} " +
                    $"asset={Id(v.Asset)} assetName={v.Asset?.name} boundAsset={boundAsset} " +
                    $"pass=Executing attached={attached} registered={plugin.registered} owner={owner == plugin} " +
                    $"running={plugin.running} cleanup={(plugin.pass == this ? "NotStarted" : "Fenced")}");
            }

            protected override void Execute(CustomPassContext ctx)
            {
                // Detached or faulted passes stay inert, outside the rejection counters.
                if (!plugin.giEnabled || plugin.pass != this || !plugin.running || plugin.fault != null) return;
                try
                {
                    var v = new View(GameState.State, true);
                    var incoming = ctx.hdCamera?.camera;
                    string mismatch = !Allowed(v.World) ? "WorldIdentity" : v.IdentityFailure ??
                        (world != v.World ? "WorldChanged" :
                         camera != v.Player ? "CameraChanged" :
                         asset != v.Asset ? "AssetChanged" :
                         incoming == null ? "NoIncoming" :
                         incoming != v.Player ? "WrongCamera" : null);
                    if (v.Failure != null || mismatch != null)
                    {
                        Reject(v, incoming, mismatch);
                        EndWindow("rejected");
                        return;
                    }
                    if (last == Time.frameCount) { CountOne(ref duplicates); EndWindow("duplicate"); return; }
                    last = Time.frameCount;
                    CountOne(ref executed);
                    if (executed == 1 || executed == 120 || executed == 600)
                        plugin.Log($"pass {Summary} color={ctx.cameraColorBuffer != null} depth={ctx.cameraDepthBuffer != null} normal={ctx.cameraNormalBuffer != null}");
                    DrawGi(ctx);
                }
                catch (Exception e) { plugin.fault = e; EndWindow("fault"); }
            }
        }
    }
}


