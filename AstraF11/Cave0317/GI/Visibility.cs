using System;
using UnityEngine;

namespace PhoenixUltraGI
{
    // Native gameplay visibility gate, Stage 0.6-T0-B.
    //
    // Source inspection of installed Assembly-CSharp (Phoenix 1.00d), not live evidence:
    //  - WorldScript.UpdateNonPlaying: WaitForPlayerStart -> (LoadingScreen absent or the
    //    player dismisses it) -> WaitForLoadingFade; ScreenFade.SetColor(white) sets
    //    mrFadeLevel = 1; LoadingScreen.FinishLoading starts the loading-volume fade.
    //  - LoadingScreen.Update raises its own fade to 1, then clears instance and destroys
    //    itself together with its child "Loading Camera" and the order-90 UI surface.
    //  - With instance == null, WorldScript sets mrFadeLevel = 1 again, calls
    //    FadeFromBlack and NotifyPlayerSpawned (WorldLoadState = Playing, PlayerSpawned).
    //  - ScreenFade.Update then lowers mrFadeLevel to 0 over about 1 s and mirrors it into
    //    SurvivalAtmospherics.mFade.intensity (FullScreenFadePP, AfterPostProcess). It does
    //    nothing while SurvivalAtmospherics or its fade component is missing.
    //  - Survival arrival enables ControlTeleportVisuals (cyan dissolve, ~1.5 s), flagged
    //    by the public static TeleportEffectActive.
    // GameState.Playing is set long before all of this, so it proves nothing about pixels.
    //
    // Rules: read public fields and side-effect-free properties only. Never call
    // LoadingScreen.CanDismiss (it consumes input and claims the gamepad), never call
    // ScreenFade or LoadingScreen methods, never use reflection on private state.
    // Anything unreadable, missing or NaN is "not visible". A fixed delay or an observed
    // FadeFromBlack call is never sufficient on its own.
    // Latches "presentable" only after every rule held for StableUpdates consecutive
    // Update ticks spanning at least StableSeconds of real time. Any failure resets it.
    internal sealed class VisibilityGate
    {
        internal const int StableUpdates = 30;
        internal const double StableSeconds = 0.5;
        private int stable;
        private double since;
        internal string Reason { get; private set; } = "Unobserved";
        internal int Stable => stable;
        internal bool Ready { get; private set; }

        // Returns true when Reason or Ready changed (callers log transitions only).
        internal bool Observe(in VisibilityInput input, double now)
        {
            string before = Reason;
            bool wasReady = Ready;
            Reason = VisibilityRules.Evaluate(input);
            if (Reason != null || double.IsNaN(now))
            {
                stable = 0;
                Ready = false;
            }
            else
            {
                if (stable == 0) since = now;
                if (stable < int.MaxValue) stable++;
                Ready = stable >= StableUpdates && now - since >= StableSeconds;
            }
            return before != Reason || wasReady != Ready;
        }

        internal void Reset()
        {
            stable = 0;
            Ready = false;
            Reason = "Unobserved";
        }
    }

    public sealed partial class NativeObserver
    {
        private const string LoadingCameraName = "Loading Camera";
        private readonly Camera[] scan = new Camera[Capacity];
        private readonly VisibilityGate gate = new VisibilityGate();
        private int gateLines;

        // Main thread only. Reads public game state; mutates nothing outside this plugin.
        private VisibilityInput CaptureVisibility(string identityFailure)
        {
            try
            {
                var game = GameState.State;
                var load = WorldLoadState.State;
                bool spawned = GameState.PlayerSpawned, updates = GameState.PlayerSpawnedAndHadUpdates;
                bool screen = LoadingScreen.instance != null;
                bool scanOk = false, loadingCamera = false;
                int count = Camera.allCamerasCount;
                if (count <= Capacity)
                {
                    int layer = LayerMask.NameToLayer("OrbitalLoading");
                    int n = Camera.GetAllCameras(scan);
                    try
                    {
                        for (int k = 0; k < n; k++)
                        {
                            var c = scan[k];
                            if (c == null || !c.isActiveAndEnabled) continue;
                            if (c.name == LoadingCameraName || (layer >= 0 && c.cullingMask == 1 << layer))
                                loadingCamera = true;
                        }
                        scanOk = true;
                    }
                    finally { Array.Clear(scan, 0, Capacity); }
                }
                var atmos = SurvivalAtmospherics.instance;
                var fade = atmos == null ? null : atmos.mFade;
                bool known = fade != null && fade.intensity != null && fade.backgroundBrightness != null;
                return new VisibilityInput(game, load, spawned, updates, screen, loadingCamera, scanOk, known,
                    ScreenFade.mrFadeLevel,
                    known ? fade.intensity.value : float.NaN,
                    known ? fade.backgroundBrightness.value : float.NaN,
                    ControlTeleportVisuals.TeleportEffectActive, identityFailure, null);
            }
            catch (Exception e) { return VisibilityInput.Unreadable(e.GetType().Name); }
        }

        private void ObserveVisibility(string identityFailure)
        {
            var input = CaptureVisibility(identityFailure);
            if (!gate.Observe(input, Time.realtimeSinceStartupAsDouble)) return;
            if (gateLines >= 24 || lines >= 110) return;
            gateLines++;
            Log(FormattableString.Invariant($"gate ready={gate.Ready} reason={gate.Reason ?? "none"} stable={gate.Stable} frame={Time.frameCount} ") +
                FormattableString.Invariant($"load={input.Load} fade={input.FadeLevel:F3}/{input.FadeIntensity:F3}/{input.FadeBackground:F3} ") +
                FormattableString.Invariant($"screen={input.LoadingScreenPresent} loadingCam={input.LoadingCameraActive} teleport={input.Teleport}"));
        }
    }
}
