using System;
using UnityEngine;
using C = InferSSD.PhoenixUltraGI.Shaders.PhoenixShaderContract;

namespace PhoenixUltraGI
{
    // Status is consumed by the existing Control Center.
    public sealed partial class NativeObserver
    {
        internal enum GiStatus { Hidden, Waiting, Active, Zero, Inconsistent, Off, Blocked }

        internal GiStatus IndicatorStatus { get; private set; }
        internal string IndicatorTitle { get; private set; } = "";
        internal string IndicatorDetail { get; private set; } = "";
        private double indicatorNext;
        // Update only, at most 4 times a second (no per-frame string building).
        private void UpdateIndicator(bool force = false)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (!force && now < indicatorNext) return;
            indicatorNext = now + 0.25;
            var status = EvaluateIndicator(now, out string detail);
            IndicatorStatus = status;
            IndicatorDetail = detail ?? "";
            IndicatorTitle = status switch
            {
                GiStatus.Active => "ULTRA GI: ACTIVE",
                GiStatus.Zero => "ULTRA GI: GPU ON / ZERO RADIANCE",
                GiStatus.Inconsistent => "ULTRA GI: GPU ON / CHECK COUNTERS",
                GiStatus.Off => "ULTRA GI: OFF",
                GiStatus.Waiting => "ULTRA GI: WAITING",
                GiStatus.Blocked => "ULTRA GI: BLOCKED",
                _ => "",
            };
        }

        private GiStatus EvaluateIndicator(double now, out string detail)
        {
            detail = null;
            if (!registered || GameState.State != GameStateEnum.Playing || !Allowed(WorldScript.instance)) return GiStatus.Hidden;
            if (blocked != null) { detail = Short(blocked); return GiStatus.Blocked; }
            if (!running) return GiStatus.Hidden;
            var p = pass;
            if (p == null) { detail = "player camera"; return GiStatus.Waiting; }
            if (!p.Armed) { detail = "arming"; return GiStatus.Waiting; }
            if (!p.Activated)
            {
                detail = gate.Ready ? "loading GI resources" : "world gate: " + (gate.Reason ?? "settling");
                return GiStatus.Waiting;
            }
            if (!giEnabled) { detail = "Disabled"; return GiStatus.Off; }
            bool confirmed = now - confirmedAt <= C.GiConfirmSeconds;
            if (!confirmed || p.Paused != null && p.Paused != "off")
            {
                detail = p.Waiting;
                return GiStatus.Waiting;
            }
            var g = gpuStats;
            uint rcv = g[C.GiStatReceivers], nz = g[C.GiStatNonZero];
            uint faces = g[C.GiStatFaces], lit = g[C.GiStatLit], any = g[C.GiStatAnyLit], gathered = g[C.GiStatGathered];
            bool mismatch = lit > faces || any > gathered || g[C.GiStatNewLit] > any || nz > rcv || g[C.GiStatShadowed] > g[C.GiStatLightPairs];
            string light = mismatch ? "inconsistent counters" :
                lights.Count == 0 ? "no light sources reach the window" :
                faces == 0 ? "no receiving faces" : lit == 0 ? "no directly lit faces" : nz == 0 ? "no indirect light on receivers" : null;
            string timing = lastOnMs > 0 && lastOffMs > 0
                ? FormattableString.Invariant($"  GPU frame ON {lastOnMs:F2} / OFF {lastOffMs:F2} ms") : "";
            detail = FormattableString.Invariant(
                $"{(light == null ? "" : light + "  |  ")}lights {lights.Count}  faces {faces}  lit {lit}  bounce-only {g[C.GiStatNewLit]}  receivers {rcv}  lit {(rcv == 0 ? 0 : 100.0 * nz / rcv):F0}%  mean {MeanTrace(g):F3}{timing}");
            if (mismatch || (light != null && nz > 0)) return GiStatus.Inconsistent;
            return light == null ? GiStatus.Active : GiStatus.Zero;
        }

        private static string Short(string s) => s.Length <= 72 ? s : s.Substring(0, 69) + "...";

    }
}
