// Phoenix Ultra GI marker / array view / additive composite / buffer view / GI composite / GI view.
// Contract 0.3.10-gi (0.3.10: exact-ratio trace resolution 50 / 75 / 100 % in PhoenixCommon.hlsl; 0.3.9: grazing-angle upsample fallback; passes unchanged since 0.6.5-t3).
// Original shader. It does not use or reference Hidden/Internal-Colored, UnityCG,
// HDRP ShaderVariables.hlsl or HDRP's global constant buffer.
// No keywords (no multi_compile / shader_feature): exactly one variant per pass,
// so stripping cannot silently drop a configuration.
Shader "Hidden/InferSSD/PhoenixUltraGI/Marker"
{
    Properties
    {
        // Defaults keep the marker visible and orientation-revealing even if the
        // caller sets nothing: a centred 192x192 px cyan square at 3840x2160 with a
        // magenta 64 px right triangle in its clip-space (+x, +y) corner. The
        // runtime recomputes both from the actual target size.
        _PhxRectNdc ("Marker rect NDC", Vector) = (-0.05, -0.0888889, 0.05, 0.0888889)
        _PhxIndicatorNdc ("Indicator legs NDC", Vector) = (0.0333333, 0.0592593, 0, 0)
        _PhxColor ("Marker color", Color) = (0, 1, 1, 1)
        _PhxIndicatorColor ("Indicator color", Color) = (1, 0, 1, 1)
        _PhxFlipY ("Flip Y", Float) = 1
        _PhxClipZ ("Clip Z", Float) = 0.5
        _PhxViewParams ("View params", Vector) = (0, 0, 1, 1)
        _PhxSourceInfo ("Source info", Vector) = (1, 1, 0, 0)
        _PhxViewScale ("View scale", Vector) = (1, 1, 1, 1)
        _PhxViewBias ("View bias", Vector) = (0, 0, 0, 0)
        _PhxUseExposure ("Use exposure", Float) = 0
        _PhxIntensity ("Intensity", Float) = 0
        // T2 buffer view. Defaults: 4K panel, D3D sign, nothing available. The runtime
        // always sets every value from a MaterialPropertyBlock before drawing.
        _PhxPanelRectNdc ("Panel rect NDC", Vector) = (-0.975, -0.9555556, 0.3583333, -0.2888889)
        _PhxBufferInfo ("Buffer info", Vector) = (3840, 2160, -1, 32)
        _PhxBufferFlags ("Buffer flags", Vector) = (0, 0, 1, 64)
        _PhxCameraPosWS ("Camera position", Vector) = (0, 0, 0, 1)
        _PhxColorCopy ("Colour copy", 2DArray) = "" {}
        _PhxDepth ("Depth", 2DArray) = "" {}
        _PhxNormal ("Normal", 2DArray) = "" {}
        _PhxMotion ("Motion", 2DArray) = "" {}
        _PhxVolume ("Volume", 3D) = "" {}
        _PhxSliceTest ("Slice test", 2DArray) = "" {}
        // T3 GI composite. Defaults draw nothing (intensity 0); the runtime sets every
        // value and both structured buffers from a MaterialPropertyBlock.
        _PhxGiOrigin ("GI window origin", Vector) = (0, 0, 0, 1)
        _PhxGiWrap ("GI window wrap", Vector) = (0, 0, 0, 128)
        _PhxGiExtent ("GI trace extent", Vector) = (1920, 1080, 2, 0)
        _PhxGiView ("GI view", Vector) = (32, 44, 0, 0)
        _PhxGiTrace ("GI trace", 2D) = "black" {}
        // 0.3.8: room-independent sun share and HDRP receiver albedo.
        _PhxGiSun ("GI suppressed sun", Vector) = (0, 0, 0, 0)
        _PhxGiAlbedoMode ("GI albedo mode", Vector) = (0, 0, 0, 0)
        _PhxGiSunTrace ("GI sun trace", 2D) = "black" {}
        _PhxGiBase ("GI GBuffer0", 2DArray) = "" {}
    }

    SubShader
    {
        // No RenderPipeline tag: the subshader is valid for whatever pipeline is
        // active. Passes are only ever drawn with CommandBuffer.DrawProcedural.

        Pass
        {
            Name "PhoenixMarker"
            Tags { "LightMode" = "PhoenixMarker" }
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan
            #pragma vertex PhxMarkerVert
            #pragma fragment PhxMarkerFrag
            #include "PhoenixMarker.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "PhoenixArrayView"
            Tags { "LightMode" = "PhoenixArrayView" }
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One Zero
            ColorMask RGBA

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan
            #pragma vertex PhxArrayViewVert
            #pragma fragment PhxArrayViewFrag
            #include "PhoenixMarker.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "PhoenixAdditiveComposite"
            Tags { "LightMode" = "PhoenixAdditiveComposite" }
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One One
            BlendOp Add
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan
            #pragma vertex PhxCompositeVert
            #pragma fragment PhxCompositeFrag
            #include "PhoenixMarker.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "PhoenixBufferView"
            Tags { "LightMode" = "PhoenixBufferView" }
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan
            #pragma vertex PhxBufferViewVert
            #pragma fragment PhxBufferViewFrag
            #include "PhoenixMarker.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "PhoenixGIComposite"
            Tags { "LightMode" = "PhoenixGIComposite" }
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One One
            BlendOp Add
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan
            #pragma vertex PhxGiCompositeVert
            #pragma fragment PhxGiCompositeFrag
            #include "PhoenixMarker.hlsl"
            ENDHLSL
        }
        Pass
        {
            // 0.6.5 temporary development views: the same GI programs replacing the colour
            // (indirect lighting only / final GI contribution), destination alpha preserved.
            Name "PhoenixGIView"
            Tags { "LightMode" = "PhoenixGIView" }
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan
            #pragma vertex PhxGiCompositeVert
            #pragma fragment PhxGiCompositeFrag
            #include "PhoenixMarker.hlsl"
            ENDHLSL
        }
    }

    Fallback Off
}
