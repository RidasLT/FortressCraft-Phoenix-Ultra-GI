using System;
using Astra.ControlCenter;
using Astra.ReflectionTest;

// The player pass receives immutable HDRP rows. Only the private copy may be changed.
namespace Astra.ControlCenter
{
    internal static class SpotIntegration
    {
        internal static bool Suppress(Reflections section) =>
            !section.Settings.Spot && section.Softness.Ready && section.Settings.Spec &&
            section.Targets.Sampled && section.Targets.SpecEffective;

        internal static bool Visit(in SpotRecord row, SpotRecord[] scratch, int i, Softness state,
            Intensity spots, bool suppress, bool apply, int request, ref int sample)
        {
            if(row.lightType!=2)return false;
            // 0.2.2 SoftnessPass.Run: use native roughness and dimmer, before level scaling.
            if(Softness.Eligible(row))
            {
                if(sample<0)sample=i;
                state.Count++;
                if(apply)scratch[i].minRoughness=Softness.Adjust(row,request);
            }
            bool scaled=spots.Visit(row,scratch,i);
            // A newly visible light may have missed the scene scan at BeginLights.
            if(suppress && row.specularDimmer>0 && row.specularDimmer<=float.MaxValue)
            {
                scratch[i].specularDimmer=0;
                return true;
            }
            return scaled;
        }
    }
}
