namespace PhoenixUltraGI
{
    // HDRP uses ceil for hardware-scaled sizes. Do not infer the draw viewport
    // from the global scale: a camera may opt out. RTHandle must agree.
    internal static class GiViewport
    {
        internal static bool Axis(int actual, int viewport, int native, float scale, bool dynamicTarget)
        {
            if (!(scale > 0 && scale <= 1) || actual < 256 || actual != viewport || actual > native)
                return false;
            return !dynamicTarget || actual <= (int)System.Math.Ceiling(native * scale);
        }
    }
    internal readonly struct VisibilityInput
    {
        internal readonly GameStateEnum Game;
        internal readonly WorldLoadStateEnum Load;
        internal readonly bool Spawned, HadUpdates;
        internal readonly bool LoadingScreenPresent, LoadingCameraActive, CameraScanOk;
        internal readonly bool FadeKnown;
        internal readonly float FadeLevel, FadeIntensity, FadeBackground;
        internal readonly bool Teleport;
        internal readonly string IdentityFailure, ReadFailure;

        internal VisibilityInput(GameStateEnum game, WorldLoadStateEnum load, bool spawned, bool hadUpdates,
            bool loadingScreen, bool loadingCamera, bool scanOk, bool fadeKnown, float level, float intensity,
            float background, bool teleport, string identityFailure, string readFailure)
        {
            Game = game; Load = load; Spawned = spawned; HadUpdates = hadUpdates;
            LoadingScreenPresent = loadingScreen; LoadingCameraActive = loadingCamera; CameraScanOk = scanOk;
            FadeKnown = fadeKnown; FadeLevel = level; FadeIntensity = intensity; FadeBackground = background;
            Teleport = teleport; IdentityFailure = identityFailure; ReadFailure = readFailure;
        }

        internal static VisibilityInput Unreadable(string why) => new VisibilityInput(
            default, default, false, false, true, true, false, false, float.NaN, float.NaN, float.NaN, true, null, why);
    }

    internal static class VisibilityRules
    {
        // First failing condition, or null when the world is presentable. Order is fixed so
        // logs are comparable across runs. NaN compares false and therefore fails closed.
        internal static string Evaluate(in VisibilityInput i)
        {
            if (i.ReadFailure != null) return "Unknown/" + i.ReadFailure;
            if (i.Game != GameStateEnum.Playing) return "GameState";
            if (i.IdentityFailure != null) return "Camera/" + i.IdentityFailure;
            if (i.Load != WorldLoadStateEnum.Playing) return "WorldLoad/" + i.Load;
            if (!i.Spawned) return "NotSpawned";
            if (!i.HadUpdates) return "NoSpawnUpdate";
            if (i.LoadingScreenPresent) return "LoadingScreen";
            if (!i.CameraScanOk) return "Unknown/CameraScan";
            if (i.LoadingCameraActive) return "LoadingCamera";
            if (!i.FadeKnown) return "Unknown/Fade";
            if (!(i.FadeLevel <= 0f)) return "ScreenFade";
            if (!(i.FadeIntensity <= 0f)) return "FadeIntensity";
            // SurvivalAtmospherics suppresses only the cavern backdrop at 0.
            // Screen fade, loading and teleport still block the pass.
            if (!(i.FadeBackground >= 0f && i.FadeBackground <= 1f)) return "FadeBackground";
            if (i.Teleport) return "Teleport";
            return null;
        }
    }

}
