using System;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using F = UnityEngine.Rendering.HighDefinition.FrameSettingsField;

namespace Astra.ReflectionTest
{
    internal sealed class Controls
    {
        static readonly FieldInfo RoomProbe = typeof(RoomController).GetField("mRP", BindingFlags.Instance | BindingFlags.NonPublic);
        internal static void Log(string s) => Debug.Log("[AstraReflections] " + s);
        internal sealed class Floor
        {
            internal readonly Override<float> weight, intensity;
            internal Floor(PlanarReflectionProbe p)
            {
                string id = p.name + "#" + p.GetInstanceID();
                weight = new Override<float>(() => p.weight, v => p.weight = v, s => Log(id + " weight " + s));
                intensity = new Override<float>(() => p.multiplier, v => p.multiplier = v, s => Log(id + " multiplier " + s));
            }
            internal void Restore() { weight.Restore(); intensity.Restore(); }
        }
        readonly Dictionary<PlanarReflectionProbe, Floor> floors = new Dictionary<PlanarReflectionProbe, Floor>();
        readonly HashSet<PlanarReflectionProbe> found = new HashSet<PlanarReflectionProbe>();
        readonly List<PlanarReflectionProbe> gone = new List<PlanarReflectionProbe>();
        HDAdditionalCameraData data;
        Override<int> ssr, spec;
        internal bool Ground = true, Ssr = true, Spec = true;
        internal int Percent = 100;
        internal bool SsrEffective, SpecEffective, Sampled;
        internal string Status = "Waiting for camera";
        internal int Count => floors.Count;
        internal bool HasFloor(PlanarReflectionProbe p) => floors.ContainsKey(p);
        internal Dictionary<PlanarReflectionProbe, Floor>.KeyCollection ActiveFloors => floors.Keys;
        internal bool Custom => data && data.customRenderingSettings;
        // Pack exactly one settings bit and its matching override bit.
        Override<int> Bit(F f)
        {
            return new Override<int>(
                () => (data.renderingPathCustomFrameSettings.IsEnabled(f) ? 1 : 0) |
                    (data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] ? 2 : 0),
                v =>
                {
                    data.renderingPathCustomFrameSettings.SetEnabled(f, (v & 1) != 0);
                    data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = (v & 2) != 0;
                }, s => Log(f + " (value=1 mask=2) " + s));
        }
        internal void Sample(Camera cam)
        {
            if (!data || data.gameObject != cam.gameObject) return;
            var hd = HDCamera.GetOrCreate(cam);
            var volume = hd.volumeStack?.GetComponent<ScreenSpaceReflection>();
            if (!Sampled)
            {
                var bloom = hd.volumeStack?.GetComponent<Bloom>();
                Log($"diagnostic camera={cam.GetInstanceID()} bloomFrame={hd.frameSettings.IsEnabled(F.Bloom)} bloomActive={bloom?.IsActive()} intensity={bloom?.intensity.value} threshold={bloom?.threshold.value}");
            }
            bool r = hd.frameSettings.IsEnabled(F.SSR) && volume != null && volume.active && volume.enabled.value;
            bool s = hd.frameSettings.IsEnabled(F.DirectSpecularLighting);
            if (!Sampled || r != SsrEffective || s != SpecEffective)
                Log($"camera={cam.GetInstanceID()} SSR frame={hd.frameSettings.IsEnabled(F.SSR)} volume={volume?.enabled.value} effectiveGate={r} directSpecular={s}");
            Sampled = true; SsrEffective = r; SpecEffective = s;
        }
        internal void Toggle(bool reflection)
        {
            if (!Sampled || !Custom) return;
            var bit = reflection ? ssr : spec;
            bool allow = reflection ? Ssr : Spec;
            if (allow && !(reflection ? SsrEffective : SpecEffective)) return;
            Log((reflection ? "SSR" : "DirectSpecular") + " requested=" + (allow ? "OFF" : "GAME"));
            if (allow) bit.Apply(2); else bit.Restore();
            if (reflection) Ssr = !allow; else Spec = !allow;
            Sampled = false;
        }
        internal void SetGround(bool enabled, int percent)
        {
            Ground = enabled; Percent = Mathf.Clamp(percent, 0, 100);
            Log($"floor requested={Ground} intensity={Percent}% probes={Count}");
            foreach (var f in floors.Values) Apply(f);
        }
        void Apply(Floor f)
        {
            if (Ground) f.weight.Restore(); else f.weight.Apply(0);
            if (Percent == 100) f.intensity.Restore();
            else f.intensity.Apply(Scale.At(f.intensity.Baseline, Percent));
        }
        void Add(PlanarReflectionProbe p)
        {
            if (p && p.isActiveAndEnabled) found.Add(p);
        }
        internal void Sync(HDAdditionalCameraData camera)
        {
            if (data != camera)
            {
                Release(); data = camera;
                ssr = Bit(F.SSR); spec = Bit(F.DirectSpecularLighting);
            }
            if (!ssr.Valid || !spec.Valid || (!Custom && (!Ssr || !Spec))) Reset();
            found.Clear();
            var b = UnityBaseManager.instance;
            if (b != null) { Add(b.mRP); Add(b.IntroFloorProbe); }
            var rooms = RoomController.mRoomControllers;
            if (rooms != null && RoomProbe != null)
                lock (rooms) foreach (var room in rooms)
                    if (room != null) Add(RoomProbe.GetValue(room) as PlanarReflectionProbe);
            gone.Clear();
            foreach (var pair in floors)
                if (!found.Contains(pair.Key)) gone.Add(pair.Key);
                else if (!pair.Value.weight.Valid || !pair.Value.intensity.Valid) { Reset(); break; }
            foreach (var p in gone) { if (p) floors[p].Restore(); floors.Remove(p); }
            Status = "No active floor probe";
            foreach (var p in found)
            {
                if (!floors.ContainsKey(p))
                {
                    var floor = new Floor(p); floors.Add(p, floor);
                    Log($"active={p.name} weight={p.weight} multiplier={p.multiplier} mode={p.mode} roughFilter={p.settings.roughReflections}");
                    Apply(floor);
                }
                Status = $"{Count} active  /  {p.name}    weight {p.weight:0.###}    × {p.multiplier:0.###}";
            }
        }
        internal void Reset()
        {
            foreach (var pair in floors) if (pair.Key) pair.Value.Restore();
            if (data) { ssr?.Restore(); spec?.Restore(); }
            Ground = Ssr = Spec = true; Percent = 100; Sampled = false;
            Log("Restore Game Defaults requested; overrides released");
        }
        internal void Release()
        {
            if (data != null || floors.Count > 0 || ssr != null) Reset();
            floors.Clear(); found.Clear(); gone.Clear(); data = null; ssr = spec = null;
        }
    }
}


