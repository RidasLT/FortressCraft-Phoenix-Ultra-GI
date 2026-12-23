using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using Astra.ReflectionTest;

namespace Astra.ControlCenter
{
    // No material, light intensity, exposure, bloom or camera frame setting writes.
    internal sealed class Highlights
    {
        readonly Controls controls;
        readonly Preferences prefs;
        readonly List<Light> candidates = new List<Light>();
        readonly List<HDAdditionalLightData> changed = new List<HDAdditionalLightData>();
        readonly HashSet<PlanarReflectionProbe> filtered = new HashSet<PlanarReflectionProbe>();
        readonly List<PlanarReflectionProbe> retired = new List<PlanarReflectionProbe>();
        int eligible, filterable, lastApplied = -1, depth;
        int loggedSoftness=-1;
        bool logRestore;
        float nextScan;
        internal Highlights(Controls controls, Preferences prefs)
        {
            this.controls = controls; this.prefs = prefs;
        }
        internal bool Active => !prefs.Spot || prefs.Filter;
        internal Reading SpotReading() => new Reading(eligible > 0, true, prefs.Spot ? 1 : 0,
            eligible == 0 ? "No active spots" : $"All views · {eligible}");
        internal Reading FilterReading() => new Reading(filterable > 0,
            prefs.Filter || (controls.Ground && controls.Percent > 0), prefs.Filter ? 1 : 0,
            filterable == 0 ? "No target" : $"Planar · {filterable}");

        static bool Spot(Light l, out HDAdditionalLightData data)
        {
            data = null;
            return l && l.isActiveAndEnabled && l.type == LightType.Spot && l.intensity > 0 &&
                l.bakingOutput.lightmapBakeType != LightmapBakeType.Baked && l.TryGetComponent(out data) &&
                data.isActiveAndEnabled && data.lightDimmer > 0 && data.affectSpecular;
        }

        internal void Sync(float now, bool menuOpen = true)
        {
            if (!menuOpen && prefs.Spot) { SyncFilter(); return; }
            if (now >= nextScan)
            {
                nextScan = now + 1;
                candidates.Clear();
                foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l && l.type == LightType.Spot) candidates.Add(l);
            }
            int count = 0;
            foreach (var l in candidates)
            {
                if(!Spot(l,out var data))continue;
                if(count==0 && loggedSoftness!=prefs.Softness)
                {
                    Controls.Log($"native spotlight sample shapeRadius={data.shapeRadius:G6} softnessScale={data.softnessScale:G6} requestedSoftness={prefs.Softness}% unchanged");
                    loggedSoftness=prefs.Softness;
                }
                count++;
            }
            if (eligible != count)
            {
                Controls.Log($"active HDRP spotlights with specular={count}");
                if (!prefs.Spot && count > 0) Refresh();
            }
            eligible = count;
            SyncFilter();
        }

        internal void SetSpot(int value)
        {
            prefs.Spot = value != 0; prefs.Dirty = true; lastApplied = -1;
            Controls.Log($"spot specular requested={(prefs.Spot ? "GAME" : "OFF")} eligible={eligible} scope=player-render-context");
            if (prefs.Spot) Finish();
            Refresh();
        }
        internal void SetFilter(int value)
        {
            prefs.Filter = value != 0; prefs.Dirty = true;
            Controls.Log($"floor rough filtering requested={prefs.Filter}");
            SyncFilter();
        }
        void Refresh()
        {
            foreach (var p in controls.ActiveFloors)
                if (Realtime(p)) p.RequestRenderNextUpdate();
        }

        // Phoenix reuses lights. Scope the override to HDRP render work, never to the pooled
        // component's lifetime. Recheck the type and original flag for every render context.
        internal void Begin()
        {
            if (prefs.Spot || depth++ != 0) return;
            foreach (var l in candidates)
            {
                if (!Spot(l, out var data)) continue;
                changed.Add(data);
                data.affectSpecular = false;
                if (data.affectSpecular) throw new InvalidOperationException("Spotlight specular readback failed");
            }
            if (lastApplied != changed.Count)
            {
                logRestore = changed.Count > 0;
                Controls.Log(changed.Count == 0 ? "spot specular requested=OFF no eligible target" :
                    $"spot specular requested=OFF applied=OFF count={changed.Count} original=ON");
                lastApplied = changed.Count;
            }
        }
        internal void End()
        {
            if (depth > 0 && --depth == 0) RestoreLights();
        }
        void RestoreLights()
        {
            int restored = 0;
            for (int i = changed.Count - 1; i >= 0; i--)
            {
                var data = changed[i];
                if (!data || data.affectSpecular) continue;
                data.affectSpecular = true;
                if (!data.affectSpecular) Controls.Log("ERROR spotlight specular restore failed");
                else restored++;
            }
            if (logRestore) Controls.Log($"spot specular context ended restored={restored} changed={changed.Count}");
            logRestore = false;
            changed.Clear();
        }
        internal void Finish()
        {
            depth = 0;
            RestoreLights();
        }

        static bool Realtime(PlanarReflectionProbe p) => p && p.mode == ProbeSettings.Mode.Realtime;
        static void WriteFilter(PlanarReflectionProbe p, bool value)
        {
            p.settingsRaw.roughReflections = value;
            bool applied = p.settings.roughReflections;
            Controls.Log($"{p.name}#{p.GetInstanceID()} roughReflections requested={value} applied={applied}");
            if (applied != value) throw new InvalidOperationException("Probe filter readback failed");
            if (Realtime(p)) p.RequestRenderNextUpdate();
        }
        void SyncFilter()
        {
            // Drop this override if Phoenix changed one of our active probes.
            foreach (var p in filtered)
                if (prefs.Filter && Realtime(p) && controls.HasFloor(p) && !p.settings.roughReflections)
                {
                    prefs.Filter = false;
                    prefs.Dirty = true;
                    Controls.Log("rough filter released: external probe change");
                    break;
                }
            retired.Clear();
            foreach (var p in filtered)
                if (!prefs.Filter || !Realtime(p) || !controls.HasFloor(p) || !p.settings.roughReflections)
                    retired.Add(p);
            foreach (var p in retired)
            {
                if (p && p.settings.roughReflections) WriteFilter(p, false);
                filtered.Remove(p);
            }
            filterable = 0;
            foreach (var p in controls.ActiveFloors)
            {
                if (!Realtime(p)) continue;
                if (filtered.Contains(p)) { filterable++; continue; }
                // Don't offer to enable a filter that is already in the game's defaults.
                if (p.settings.roughReflections) continue;
                filterable++;
                if (prefs.Filter) { filtered.Add(p); WriteFilter(p, true); }
            }
        }
        internal void Release()
        {
            Finish();
            foreach (var p in filtered) if (p && p.settings.roughReflections) WriteFilter(p, false);
            filtered.Clear(); retired.Clear(); candidates.Clear();
            loggedSoftness=-1; nextScan = 0; eligible = filterable = 0; lastApplied = -1;
        }
        internal void Reset()
        {
            Finish();
            SyncFilter();
            Refresh();
            lastApplied = -1;
            Controls.Log("spot specular requested=GAME; render override released");
        }
    }
}

