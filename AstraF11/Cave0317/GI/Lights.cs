using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using C = InferSSD.PhoenixUltraGI.Shaders.PhoenixShaderContract;

namespace PhoenixUltraGI
{
    // The native sun as the GI sees it this frame (main thread, Update). Unsuppressed = SunControl's own
    // formula without the depth and room factors; Native = what HDRP draws (Light.intensity while enabled).
    internal struct GiSun
    {
        internal bool Valid;            // the game's sun light exists and contributes diffuse light
        internal bool Up;               // unsuppressed intensity above the native 1.0 cut-off
        internal float SunAngle, Target, Current, LightIntensity, Unsuppressed, Native, Missing, Dimmer, Scalar;
        internal bool LightEnabled;
        internal Vector3 TowardSun;     // unit vector from the scene towards the sun (Unity world)
        internal Vector3 Rgb;           // lux at the unsuppressed intensity, x lightDimmer (HDRP diffuse colour)
        internal string Why;            // why the sun is not used, or null
    }

    // Light sources of PhxGiDirect: the game's own UnityEngine.Light components (sun, ARTHER lamps,
    // machine and player lights), read on the main thread in Update only. Nothing is written to any
    // light. Point, spot, directional and (0.3.8) rectangle lights are used with HDRP's own conventions
    // (GiLightMath); disc, tube, box and pyramid lights are counted as skipped with their names.
    // 0.3.8: the game's sun (SunControl.mLight) enters the transport at its unsuppressed intensity, also
    // while SunControl has switched it off for the player's room or depth; the voxel rays and the game's
    // depth rule at the exit height (PhoenixGI.hlsl PhxGiSkyFactor) decide where it arrives.
    internal sealed class GiLights
    {
        internal readonly Vector4[] Data = new Vector4[C.GiMaxLights * C.GiLightStride];
        internal int Count, Found, Skipped, Culled, Directional, Rectangles, OverCap, Kept;
        internal string Summary = "none", SkippedNames = "none", Groups = "none";
        internal GiSun Sun;
        internal readonly List<(int id, float[] packed)> Used = new List<(int, float[])>(); // 0.3.12: this frame's lights (GiChangeTracker)
        Light[] cache = Array.Empty<Light>();
        double nextScan;
        readonly List<(float key, float[] packed, string name, int id, bool shadow)> candidates = new List<(float, float[], string, int, bool)>();
        readonly Dictionary<string, (int n, int shadows, float lum, float range, float r, float g, float b)> groups = new Dictionary<string, (int, int, float, float, float, float, float)>();
        readonly List<KeyValuePair<string, (int n, int shadows, float lum, float range, float r, float g, float b)>> groupList = new List<KeyValuePair<string, (int, int, float, float, float, float, float)>>();
        HashSet<int> selected = new HashSet<int>(), selectedNext = new HashSet<int>();
        readonly List<string> skipped = new List<string>();

        static Color Linear(Light light, float intensity)
        {
            Color c = GraphicsSettings.lightsUseLinearIntensity ? light.color.linear * intensity : (light.color * intensity).linear;
            if (GraphicsSettings.lightsUseColorTemperature && light.useColorTemperature)
                c *= Mathf.CorrelatedColorTemperatureToRGB(light.colorTemperature);
            return c;
        }

        void Skip(Light light, string why)
        {
            Skipped++;
            if (skipped.Count < 8) skipped.Add(light.name + " " + light.type + " " + why);
        }

        // The game's sun, independent of the player's room and depth (see GiSun).
        internal static GiSun ReadSun(out Light sunLight)
        {
            var s = new GiSun();
            sunLight = null;
            var control = SunControl.instance;
            if (control == null) { s.Why = "no SunControl"; return s; }
            var light = control.mLight;
            if (!light) { s.Why = "no sun light"; return s; }
            sunLight = light;
            s.SunAngle = control.SunAngle; s.Target = control.TargetIntensity; s.Current = control.CurrentIntensity;
            s.Scalar = control.IntensityScalar;
            s.LightIntensity = light.intensity;
            s.LightEnabled = light.isActiveAndEnabled;
            s.Native = s.LightEnabled ? Mathf.Max(0f, light.intensity) : 0f;
            s.Unsuppressed = GiLightMath.SunUnsuppressed(control.SunAngle, control.TwilightIntensity, control.MiddayIntensity,
                control.MidnightIntensity, control.IntensityScalar);
            s.Up = s.Unsuppressed > 1f;
            if (light.type != LightType.Directional) { s.Why = "sun light is not directional"; return s; }
            light.TryGetComponent<HDAdditionalLightData>(out var hd);
            if (hd != null && !hd.affectDiffuse) { s.Why = "sun affectDiffuse off"; return s; }
            s.Dimmer = hd != null ? hd.lightDimmer : Mathf.PI;
            var fwd = light.transform.forward;
            if (!(fwd.sqrMagnitude > 1e-8f)) { s.Why = "sun direction undefined"; return s; }
            s.TowardSun = -fwd.normalized;
            var c = Linear(light, s.Unsuppressed) * s.Dimmer;
            s.Rgb = new Vector3(c.r, c.g, c.b);
            s.Missing = GiLightMath.SunMissing(s.Native, s.Unsuppressed);
            s.Valid = s.Up && c.r >= 0f && c.g >= 0f && c.b >= 0f && c.r + c.g + c.b > 0f &&
                !float.IsNaN(c.r + c.g + c.b) && !float.IsInfinity(c.r + c.g + c.b);
            if (!s.Valid) s.Why = s.Up ? "sun colour unusable" : "night (unsuppressed <= 1)";
            return s;
        }

        internal void Update(double now, Vector3 windowOrigin, Vector3 camera)
        {
            if (now >= nextScan)
            {
                cache = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                nextScan = now + 0.5;
            }
            candidates.Clear();
            skipped.Clear();
            Found = cache.Length; Skipped = Culled = Directional = Rectangles = 0;
            Sun = ReadSun(out var sunLight);
            if (Sun.Valid)
            {
                var d = GiLightMath.Pack(GiLightMath.Directional, 0, 0, 0, Sun.Rgb.x, Sun.Rgb.y, Sun.Rgb.z, 0,
                    -Sun.TowardSun.x, -Sun.TowardSun.y, -Sun.TowardSun.z, 0, 0, true);
                if (GiLightMath.Usable(d)) { candidates.Add((float.MaxValue, d, sunLight.name + "(sun)", sunLight.GetInstanceID(), sunLight.shadows != LightShadows.None)); Directional++; }
                else Sun.Valid = false;
            }
            float n = C.GiVolumeSize;
            foreach (var light in cache)
            {
                if (!light || (sunLight != null && ReferenceEquals(light, sunLight))) continue; // the sun is handled above
                if (!light.isActiveAndEnabled || !(light.intensity > 0f)) continue;
                int type = light.type == LightType.Point ? GiLightMath.Point : light.type == LightType.Spot ? GiLightMath.Spot :
                    light.type == LightType.Directional ? GiLightMath.Directional : light.type == LightType.Rectangle ? GiLightMath.Rect : -1;
                if (type < 0) { Skip(light, "unsupported type"); continue; }
                light.TryGetComponent<HDAdditionalLightData>(out var hd);
                if (hd != null && !hd.affectDiffuse) { Skip(light, "affectDiffuse off"); continue; }
                if (type == GiLightMath.Rect && hd == null) { Skip(light, "rectangle without HD data"); continue; }
                Color c = Linear(light, light.intensity);
                float scale = hd != null ? hd.lightDimmer : (type == GiLightMath.Directional ? Mathf.PI : 1f);
                if (type == GiLightMath.Rect) scale *= Mathf.Max(0f, hd.shapeWidth) * Mathf.Max(0f, hd.shapeHeight); // I = L x area
                var pos = light.transform.position;
                float toCamera = Vector3.Distance(pos, camera);
                if (hd != null && type != GiLightMath.Directional) scale *= GiLightMath.DistanceFade(toCamera, hd.fadeDistance);
                var local = pos - windowOrigin;
                float range = light.range;
                if (type != GiLightMath.Directional)
                {
                    // Cull lights whose range does not reach the window.
                    float dx = Mathf.Max(0f, Mathf.Max(-local.x, local.x - n)), dy = Mathf.Max(0f, Mathf.Max(-local.y, local.y - n)), dz = Mathf.Max(0f, Mathf.Max(-local.z, local.z - n));
                    if (dx * dx + dy * dy + dz * dz >= range * range) { Culled++; continue; }
                }
                var fwd = light.transform.forward;
                float inner = hd != null ? hd.innerSpotPercent : (light.spotAngle > 0f ? 100f * light.innerSpotAngle / light.spotAngle : 0f);
                var packed = GiLightMath.Pack(type, local.x, local.y, local.z, c.r * scale, c.g * scale, c.b * scale, range,
                    fwd.x, fwd.y, fwd.z, light.spotAngle, inner, hd == null || hd.applyRangeAttenuation);
                if (!GiLightMath.Usable(packed)) { Skip(light, "unusable colour or range"); continue; }
                float lum = 0.2126f * packed[4] + 0.7152f * packed[5] + 0.0722f * packed[6];
                // Directional lights first, then by luminance over squared distance to the camera.
                float key = type == GiLightMath.Directional ? float.MaxValue : lum / (1f + toCamera * toCamera);
                int id = light.GetInstanceID();
                key = GiLightMath.SelectionKey(key, selected.Contains(id)); // 0.3.9 hysteresis
                if (type == GiLightMath.Directional) Directional++;
                if (type == GiLightMath.Rect) Rectangles++;
                candidates.Add((key, packed, light.name, id, light.shadows != LightShadows.None));
            }
            candidates.Sort((a, b) => b.key.CompareTo(a.key));
            Count = Math.Min(candidates.Count, C.GiMaxLights);
            OverCap = candidates.Count - Count;        // 0.3.9: reported apart from the out-of-range culling
            selectedNext.Clear();
            Used.Clear();
            Kept = 0;
            for (int i = 0; i < Count; i++)
            {
                if (selected.Contains(candidates[i].id)) Kept++;
                selectedNext.Add(candidates[i].id);
                Used.Add((candidates[i].id, candidates[i].packed));
                var d = candidates[i].packed;
                for (int j = 0; j < C.GiLightStride; j++)
                    Data[i * C.GiLightStride + j] = new Vector4(d[j * 4], d[j * 4 + 1], d[j * 4 + 2], d[j * 4 + 3]);
            }
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < Math.Min(Count, 6); i++)
            {
                var d = candidates[i].packed;
                sb.Append(i == 0 ? "" : "; ").Append(candidates[i].name).Append(' ')
                    .Append(d[3] == GiLightMath.Directional ? "dir" : d[3] == GiLightMath.Spot ? "spot" : d[3] == GiLightMath.Rect ? "rect" : "point")
                    .Append(FormattableString.Invariant($" rgb={d[4]:G3},{d[5]:G3},{d[6]:G3}"));
                if (d[3] != GiLightMath.Directional) sb.Append(FormattableString.Invariant($" range={d[7]:G3}"));
            }
            (selected, selectedNext) = (selectedNext, selected);
            Summary = Count == 0 ? "none" : sb.ToString();
            // 0.3.10: every used light, grouped by name and type, strongest group first: count, how many cast
            // native shadows (HDRP shadows them by every mesh; the GI voxel rays see blocks only), summed
            // luminance (cd, lux for the sun), colour of the first and the largest range.
            groups.Clear();
            for (int i = 0; i < Count; i++)
            {
                var d = candidates[i].packed;
                string type = d[3] == GiLightMath.Directional ? "dir" : d[3] == GiLightMath.Spot ? "spot" : d[3] == GiLightMath.Rect ? "rect" : "point";
                string k = candidates[i].name + " " + type;
                float lum = 0.2126f * d[4] + 0.7152f * d[5] + 0.0722f * d[6];
                groups.TryGetValue(k, out var g);
                if (g.n == 0) { g.r = d[4]; g.g = d[5]; g.b = d[6]; }
                g.n++; g.shadows += candidates[i].shadow ? 1 : 0; g.lum += lum; g.range = Math.Max(g.range, d[3] == GiLightMath.Directional ? 0f : d[7]);
                groups[k] = g;
            }
            groupList.Clear();
            groupList.AddRange(groups);
            groupList.Sort((a, b) => b.Value.lum.CompareTo(a.Value.lum));
            var gb = new System.Text.StringBuilder();
            foreach (var e in groupList)
            {
                var g = e.Value;
                gb.Append(gb.Length == 0 ? "" : "; ").Append(e.Key)
                  .Append(FormattableString.Invariant($" x{g.n} shadowed={g.shadows} lum={g.lum:G4} rgb={g.r:G3},{g.g:G3},{g.b:G3} range={g.range:G3}"));
            }
            Groups = gb.Length == 0 ? "none" : gb.ToString();
            SkippedNames = skipped.Count == 0 ? "none" : string.Join("; ", skipped);
        }

        internal static string SunText(GiSun s)
        {
            return FormattableString.Invariant(
                $"sun valid={s.Valid} angle={s.SunAngle:F3} target={s.Target:G4} current={s.Current:G4} light={s.LightIntensity:G4} enabled={s.LightEnabled} ") +
                FormattableString.Invariant(
                $"scalar={s.Scalar:G4} unsuppressed={s.Unsuppressed:G4} native={s.Native:G4} missing={s.Missing:F3} dimmer={s.Dimmer:G4} ") +
                FormattableString.Invariant(
                $"rgbLux={s.Rgb.x:G4},{s.Rgb.y:G4},{s.Rgb.z:G4} toward={s.TowardSun.x:F3},{s.TowardSun.y:F3},{s.TowardSun.z:F3}") +
                (s.Why == null ? "" : " why=" + s.Why);
        }
    }
}
