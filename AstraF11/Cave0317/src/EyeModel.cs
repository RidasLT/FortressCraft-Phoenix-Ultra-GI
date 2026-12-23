using System;
using System.Collections.Generic;

namespace Astra.ControlCenter
{
    // 0.3.14 Eye Adaptation, engine-free part. HDRP 17.2 (HistogramExposure.compute, remapped) evaluates
    //   exposure = clamp(adapt(curve(avgEV) - compensation), limitMin(avgEV), limitMax(avgEV)),
    //   adapt    = previous + (target - previous) * (1 - 2^(-dt * speed)).
    // The game ships Automatic / Average metering, limits -5..0 EV100, light to dark speed 0.1, dark to light 5.
    // Exposure scales the finished image only: it never enters the GI caches, and black times any scale is black.
    internal static class EyeModel
    {
        // Metered range. The minimum is the floor of HDRP's own Automatic pass: log2(1e-4 * 100 / 12.5).
        internal const float MeterMin = -10.28771f, MeterMax = 12f;
        // Symmetric trimmed mean: lamps, muzzle flashes or black gaps below 10 % of the image do not move it.
        internal const float LowPercent = 10, HighPercent = 90;
        internal const int CurveTexels = 128;
        // 0.3.16 return to light: the exposure may trail a brighter scene by at most this many EV. Beyond it the image is
        // washed out and shows little, so that part is skipped; the rest still fades with Dark to Light Time.
        // Lamps that change the metered image by less than this are never affected.
        internal const float Lag = 2;

        internal readonly struct Key
        {
            internal readonly float Time, Value;
            internal Key(float time, float value) { Time = time; Value = value; }
        }
        // UI times are the time to 90 % of a change. HDRP's speed is halvings per second.
        internal static float Speed(float seconds) => (float)(Math.Log(10, 2) / Math.Max(.01f, seconds));

        // Exposure target (EV100) for a metered image. Inside the native limits this is exactly the native target,
        // so Exposure comp. keeps its meaning. Below the native dark limit the eye follows the missing light by
        // strength, up to boost. The boost depends on the scene only, never on the compensation.
        internal static float Target(float average, float compensation, float low, float high, float strength, float boost)
        {
            float native = Math.Max(low, Math.Min(high, average - compensation));
            return native - Math.Min(boost, strength * Math.Max(0, low - average));
        }

        // Piecewise linear curve for Exposure.curveMap. HDRP subtracts the compensation after the curve, so it is
        // added here. Times are shifted because HDRP bakes texel j at min + j/127 but samples it at (j + 0.5)/128.
        internal static List<Key> Curve(float compensation, float low, float high, float strength, float boost)
            => Keys(compensation, low, high, strength, boost, compensation);
        // Curve for Exposure.limitMinCurveMap: target - Lag. HDRP applies it after the compensation.
        internal static List<Key> Floor(float compensation, float low, float high, float strength, float boost)
            => Keys(compensation, low, high, strength, boost, -Lag);
        static List<Key> Keys(float compensation, float low, float high, float strength, float boost, float add)
        {
            const float range = MeterMax - MeterMin;
            float At(float average) => Target(average, compensation, low, high, strength, boost) + add;
            float Shift(float average) => MeterMin + ((average - MeterMin) / range * CurveTexels - .5f) / (CurveTexels - 1) * range;
            float Unshift(float time) => MeterMin + ((time - MeterMin) / range * (CurveTexels - 1) + .5f) / CurveTexels * range;
            var knees = new List<float> { low + compensation, high + compensation, low };
            if (strength > 0) knees.Add(low - boost / strength);
            knees.Sort();
            var keys = new List<Key> { new Key(MeterMin, At(Unshift(MeterMin))) };
            foreach (float knee in knees)
            {
                float time = Shift(knee);
                if (time > keys[keys.Count - 1].Time + .001f && time < MeterMax - .001f) keys.Add(new Key(time, At(knee)));
            }
            keys.Add(new Key(MeterMax, At(Unshift(MeterMax))));
            return keys;
        }
    }
}
