using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using F=UnityEngine.Rendering.HighDefinition.FrameSettingsField;
using Fog=UnityEngine.Rendering.HighDefinition.Fog;

namespace Astra.ControlCenter
{
    internal sealed partial class GraphicsPanel
    {
        void Setup()
        {
            var colors=Page("Colors");
            bool Grade()=>Post(F.ColorGrading) && Get<ColorAdjustments>();
            Number(colors,"Saturation","Saturation",Grade,()=>Get<ColorAdjustments>().saturation,-100,100);
            Number(colors,"Contrast","Contrast",Grade,()=>Get<ColorAdjustments>().contrast,-100,100);
            Number(colors,"Temperature","Temperature",()=>Grade() && Get<WhiteBalance>(),()=>Get<WhiteBalance>().temperature,-100,100);
            Number(colors,"Tint","Tint",()=>Grade() && Get<WhiteBalance>(),()=>Get<WhiteBalance>().tint,-100,100);
            Number(colors,"Hue","Hue shift",Grade,()=>Get<ColorAdjustments>().hueShift,-180,180,1,"°");
            var light=Page("Lighting");
            Number(light,"Exposure","Exposure comp.",()=>Flag(F.ExposureControl) && Get<Exposure>(),()=>Get<Exposure>().compensation,-50,50,10," EV");
            Number(light,"Ambient","Indirect diffuse",()=>Get<IndirectLightingController>(),()=>Get<IndirectLightingController>().indirectDiffuseLightingMultiplier,0,200,100,"%");
            bool AO()=>Flag(F.SSAO) && Get<ScreenSpaceAmbientOcclusion>() && !Get<ScreenSpaceAmbientOcclusion>().rayTracing.value;
            Number(light,"AO","AO intensity",AO,()=>Get<ScreenSpaceAmbientOcclusion>().intensity,0,400,100);
            Number(light,"AO","AO radius",()=>AO() && Get<ScreenSpaceAmbientOcclusion>().intensity.value>0,()=>Get<ScreenSpaceAmbientOcclusion>().radius,25,500,100," m");
            bool Sun()=>sunData && sunData.enabled && sun.intensity>0;
            var power=Add(light,"Sun","Sun intensity",0,100,"%");
            Bind<float>(new[]{power},()=>Sun() && sunData.lightDimmer>0,()=>sunData.lightDimmer,v=>sunData.lightDimmer=v,x=>x*(power.Sample(100)/100f),true);
            Picker(light,"Sun color",Sun,null,true);
            var shadows=Page("Shadows");
            var shade=Add(light,"Sun shadows","Sun shadows",0,100,"%");
            Bind<float>(new[]{shade},()=>Sun() && Flag(F.ShadowMaps) && sun.shadows!=LightShadows.None && sunData.shadowDimmer>0,
                ()=>sunData.shadowDimmer,v=>sunData.shadowDimmer=v,x=>x*(shade.Sample(100)/100f),true);

            light.Items.Remove(shade.UI);
            shadows.Items.Add(shade.UI);
            ShadowOptions(shadows,Sun);
            EyeSetup();
            var air=Page("Atmosphere");
            Fog Air()=>Get<Fog>();
            bool FogOn()=>Flag(F.AtmosphericScattering) && Air() && Air().enabled.value;
            // Never create volumetric history after HDCamera has sized it.
            Density(air,FogOn,()=>Air().enabled,()=>Air().meanFreePath);
            Switch(air,"Volumetric","Volumetric fog",()=>FogOn() && Flag(F.Volumetrics) && Air().enableVolumetricFog.value,()=>Air().enableVolumetricFog);
            Picker(air,"Fog color",()=>FogOn() && Air().colorMode.value==FogColorMode.ConstantColor,()=>Air().color);
            Picker(air,"Sky fog tint",()=>FogOn() && Air().colorMode.value==FogColorMode.SkyColor,()=>Air().tint);

            var post=Page("Post Processing");
            bool BloomOn()=>Post(F.Bloom) && Get<Bloom>();
            Number(post,"Bloom","Bloom intensity",BloomOn,()=>Get<Bloom>().intensity,0,100,100,"%",25);
            Number(post,"Bloom","Bloom threshold",()=>BloomOn() && Get<Bloom>().intensity.value>0,()=>Get<Bloom>().threshold,0,200,10);
            bool Grain()=>Post(F.FilmGrain) && Get<FilmGrain>() && (Get<FilmGrain>().type.value!=FilmGrainLookup.Custom || Get<FilmGrain>().texture.value);
            Number(post,"Film grain","Grain intensity",Grain,()=>Get<FilmGrain>().intensity,0,100,100,"%",15);
            bool GrainOn()=>Grain() && Get<FilmGrain>().intensity.value>0;
            Number(post,"Film grain","Grain response",GrainOn,()=>Get<FilmGrain>().response,0,100,100,"%");
            Number(post,"Chromatic aberration","Aberration",()=>Post(F.ChromaticAberration) && Get<ChromaticAberration>(),()=>Get<ChromaticAberration>().intensity,0,100,100,"%",10);
            bool Dof()=>Post(F.DepthOfField) && Get<DepthOfField>() && Get<DepthOfField>().IsActive();
            var focus=Add(post,"Depth of field","Depth of field");
            Volume<DepthOfFieldMode>(new[]{focus},Dof,()=>Get<DepthOfField>().focusMode,x=>focus.Sample(1)==0?DepthOfFieldMode.Off:x);
            Number(post,"Depth of field","Focus distance",()=>Dof() && Get<DepthOfField>().focusMode.value==DepthOfFieldMode.UsePhysicalCamera &&
                Get<DepthOfField>().focusDistanceMode.value==FocusDistanceMode.Volume,()=>Get<DepthOfField>().focusDistance,1,1000,10," m");
            Choice(post,"Tone","Tonemapping",()=>Post(F.Tonemapping) && Get<Tonemapping>() && !HDROutputSettings.main.active,
                ()=>Get<Tonemapping>().mode,new[]{TonemappingMode.None,TonemappingMode.Neutral,TonemappingMode.ACES});
        }
    }
}
