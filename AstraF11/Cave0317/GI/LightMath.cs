using System;

namespace PhoenixUltraGI
{
    // HDRP 17.2 light conventions for PhxGiDirect, without any Unity dependency (offline tests compile
    // this file unchanged). Source inspection of the shipped Unity.RenderPipelines.HighDefinition.Runtime
    // (HDGpuLightsBuilder, Unity 6000.2.7f2):
    //   colour        VisibleLight.finalColor (Light.color.linear x Light.intensity, x colour temperature),
    //                 x lightDimmer, 0 when affectDiffuse is off; a directional light without
    //                 HDAdditionalLightData is multiplied by pi.
    //   units         Light.intensity is in the native unit: candela for point and spot, lux for directional.
    //   range         applyRangeAttenuation: scale 1 / r^2, bias 1; otherwise scale 4096 / r^2, bias 2^24.
    //   spot          cosOuter = cos(spotAngle / 2), cosInner = cos(spotAngle / 2 x innerSpotPercent / 100),
    //                 angleScale = 1 / max(1e-4, cosInner - cosOuter), angleOffset = -cosOuter x angleScale.
    //   distance fade 1 - saturate((d - 0.9 f) / (0.1 f)) with f = HDAdditionalLightData.fadeDistance.
    // Layout of one light (GiLightStride float4, PhoenixGI.hlsl header): see Pack.
    //   rectangle     (0.3.8) GPULightType.Rectangle: Light.intensity in nits (HDAdditionalLightData converts
    //                 the authored unit), finalColor = radiance L; size shapeWidth x shapeHeight, emitting along
    //                 forward, same range attenuation. PhxGiDirect uses I = L x width x height with one-sided
    //                 Lambert emission (far field of HDRP's LTC integration; near-field accuracy unverified).
    //   sun           (0.3.8) SunControl.UpdateSunLight (Assembly-CSharp, decompiled): target = SunAngle < 0 ?
    //                 Lerp(Twilight, Midnight, -SunAngle) : Lerp(Twilight, Midday, SunAngle); x mrLerpedDepth;
    //                 0 if CurrentRoomID != -1; Light.intensity = Lerp(current, target x IntensityScalar, dt).
    //                 SunUnsuppressed is the same formula without the depth and room factors.
    internal static class GiLightMath
    {
        internal const int Point = 0, Spot = 1, Directional = 2, Rect = 3;

        static float Lerp01(float a, float b, float t) => a + (b - a) * Math.Min(1f, Math.Max(0f, t));

        // Native sun intensity before SunControl's depth and room suppression (Light.intensity units).
        internal static float SunUnsuppressed(float sunAngle, float twilight, float midday, float midnight, float scalar)
        {
            float target = sunAngle < 0f ? Lerp01(twilight, midnight, -sunAngle) : Lerp01(twilight, midday, sunAngle);
            float v = target * scalar;
            return float.IsNaN(v) || float.IsInfinity(v) ? 0f : Math.Max(0f, v);
        }

        // Share of the unsuppressed sun that the native renderer does not draw this frame (0..1).
        internal static float SunMissing(float nativeIntensity, float unsuppressed)
        {
            if (!(unsuppressed > 1f)) return 0f;
            float n = float.IsNaN(nativeIntensity) || nativeIntensity < 0f ? 0f : nativeIntensity;
            return Math.Min(1f, Math.Max(0f, 1f - n / unsuppressed));
        }

        internal static float SpotAngleScale(float spotAngleDeg, float innerPercent, out float angleOffset)
        {
            double half = spotAngleDeg * 0.5 * Math.PI / 180.0;
            float cosOuter = (float)Math.Min(1.0, Math.Max(0.0, Math.Cos(half)));
            float cosInner = (float)Math.Min(1.0, Math.Max(0.0, Math.Cos(half * innerPercent / 100.0)));
            float scale = 1f / Math.Max(0.0001f, cosInner - cosOuter);
            angleOffset = -cosOuter * scale;
            return scale;
        }

        internal static float DistanceFade(float distanceToCamera, float fadeDistance)
        {
            if (!(fadeDistance > 0f)) return 1f;
            float near = 0.9f * fadeDistance;
            float t = (distanceToCamera - near) / (fadeDistance - near);
            return 1f - Math.Min(1f, Math.Max(0f, t));
        }

        // Packs one light into 16 floats (4 float4). position / direction in window cells; for a
        // directional light 'forward' is the light's forward and the stored vector points towards it.
        internal static float[] Pack(int type, float px, float py, float pz, float r, float g, float b, float range,
            float fx, float fy, float fz, float spotAngleDeg, float innerPercent, bool applyRange)
        {
            var d = new float[16];
            if (type == Directional)
            {
                float len = (float)Math.Sqrt(fx * fx + fy * fy + fz * fz);
                if (!(len > 1e-6f)) return null;
                d[0] = -fx / len; d[1] = -fy / len; d[2] = -fz / len;
            }
            else
            {
                d[0] = px; d[1] = py; d[2] = pz;
            }
            d[3] = type;
            d[4] = r; d[5] = g; d[6] = b; d[7] = type == Directional ? 0f : range;
            float flen = (float)Math.Sqrt(fx * fx + fy * fy + fz * fz);
            if (flen > 1e-6f) { d[8] = fx / flen; d[9] = fy / flen; d[10] = fz / flen; }
            float offset = 1f;
            d[11] = type == Spot ? SpotAngleScale(spotAngleDeg, innerPercent, out offset) : 0f;
            d[12] = type == Spot ? offset : 1f;
            if (type != Directional)
            {
                float r2 = Math.Max(range * range, 1e-6f);
                d[13] = applyRange ? 1f / r2 : 4096f / r2;
                d[14] = applyRange ? 1f : 16777216f;
            }
            return d;
        }

        // 0.3.9 stable selection. The game drives its native point lights from a pool (PointLightPool:
        // 16 / 32 / 64 / 512 slots by quality) that it reassigns by the player's look direction, room and
        // distance, and the GI keeps the GiMaxLights strongest by luminance / (1 + d^2). Two lights of
        // similar weight at the cap boundary used to swap with every small camera movement and the
        // bounce light followed. A light already selected keeps its place unless a newcomer's key is
        // more than KeepBoost times its own (hysteresis); the sun always ranks first.
        internal const float KeepBoost = 2f;
        internal static float SelectionKey(float key, bool selectedBefore)
        {
            if (float.IsNaN(key) || key <= 0f) return 0f;
            if (key == float.MaxValue || !selectedBefore) return key;
            return Math.Min(key * KeepBoost, float.MaxValue / 2f);
        }

        // Valid packed light with non-negative finite colour and (punctual) a positive range.
        internal static bool Usable(float[] d)
        {
            if (d == null) return false;
            foreach (float v in d) if (float.IsNaN(v) || float.IsInfinity(v)) return false;
            if (d[4] < 0f || d[5] < 0f || d[6] < 0f || d[4] + d[5] + d[6] <= 0f) return false;
            return d[3] == Directional || d[7] > 0f;
        }
    }
}
