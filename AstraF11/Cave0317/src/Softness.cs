using System;
using System.Runtime.InteropServices;
using Astra.ReflectionTest;

namespace Astra.ControlCenter
{
    // Exact HDRP 17.2 LightData record. Unnamed bytes are copied verbatim, never synthesized.
    [StructLayout(LayoutKind.Explicit, Size = Bytes)]
    internal struct SpotRecord
    {
        internal const int Bytes=224;
        [FieldOffset(48)] internal int lightType;
        [FieldOffset(152)] internal float minRoughness;
        [FieldOffset(176)] internal float radiusSquared;
        [FieldOffset(200)] internal float specularDimmer;
    }

    internal sealed class Softness
    {
        // Equivalent radius used ONLY to derive the upper limit for the roughness clamp.
        internal const float RadiusLimit=.5f;
        internal static readonly float MaxFloor=FloorForRadius(RadiusLimit);
        internal static float FloorForRadius(float radius)
        {
            double r=radius+.1;
            double rough=Math.Min(1,Math.Max(0,1.15-1.1725/(1.01+r*r)));
            return (float)(rough*rough);
        }
        internal static bool Eligible(in SpotRecord r) =>
            r.lightType==2 && r.specularDimmer>0 && r.specularDimmer<=float.MaxValue &&
            r.radiusSquared>=0 && r.radiusSquared<RadiusLimit*RadiusLimit &&
            r.minRoughness>=0 && r.minRoughness<MaxFloor &&
            Math.Abs(FloorForRadius((float)Math.Sqrt(r.radiusSquared))-r.minRoughness)<.00001f;
        internal static float Adjust(in SpotRecord r,int percent)
        {
            if(percent<=0 || !Eligible(r))return r.minRoughness;
            // Interpolate perceptual roughness. Never sharpen a native highlight.
            double start=Math.Sqrt(r.minRoughness);
            double value=start+(Math.Sqrt(MaxFloor)-start)*Math.Min(percent,100)/100.0;
            return Math.Max(r.minRoughness,Math.Min(MaxFloor,(float)(value*value)));
        }

        readonly Preferences prefs;
        readonly Controls controls;
        internal bool Ready;
        internal int Count;
        internal Softness(Preferences prefs,Controls controls){this.prefs=prefs;this.controls=controls;}
        internal int Requested=>prefs.Spot && prefs.Spec && controls.Sampled && controls.SpecEffective ? prefs.Softness : 0;
        internal Reading Read()=>new Reading(Ready && Count>0 && prefs.Spot && prefs.Spec &&
            controls.Sampled && controls.SpecEffective,true,prefs.Softness,"");
        internal void Set(int value)
        {
            prefs.Softness=Math.Max(0,Math.Min(100,value));
            prefs.Dirty=true;
            Controls.Log($"spot softness requested={prefs.Softness}%");
        }
        internal void Clear(){Ready=false;Count=0;}
    }
}
