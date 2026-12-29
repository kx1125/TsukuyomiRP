Shader "TsukuyomiRP/Lit/Character/CharacterNPR"
{
    Properties
    {
        [Enum(Opaque,0,Cutout,1,Alpha,2,Multiply,3,Additive,4)] _Surface ("Surface", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        _Gain ("Brightness", Range(0,5)) = 1
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
        _Opacity ("Opacity", Range(0,1)) = 1
        [Enum(R,0,G,1,B,2,A,3)] _OpacityChannel ("Opacity Channel", Float) = 3
        [ToggleUI] _TintOnly ("Use Tint Only", Float) = 0
        _Unlit ("Unlit Blend", Range(0,1)) = 0
        [IntRange] _SortingOffset ("Queue Offset", Range(-50,50)) = 0
        [HideInInspector] _SrcBlend ("Source Blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination Blend", Float) = 0
        [HideInInspector] _SrcBlendAlpha ("Source Alpha Blend", Float) = 1
        [HideInInspector] _DstBlendAlpha ("Destination Alpha Blend", Float) = 10
        [HideInInspector] _ZWrite ("Depth Write", Float) = 1
        _ShadowColor ("Shadow Color", Color) = (1,1,1,1)
        _ShadowFloor ("Shadow Floor", Range(0,1)) = 0.46
        _ShadowSaturation ("Shadow Saturation", Range(0,2)) = 1
        _BandCenter ("Band Center", Range(-1,1)) = 0
        _BandWidth ("Band Softness", Range(0.001,1)) = 0.23
        _SunGain ("Main Light", Range(0,3)) = 1
        _DiffuseShape ("Lambert Weight", Range(0,1)) = 0.55
        _Receive ("Receive Shadows", Range(0,1)) = 1
        _Ambient ("Ambient Intensity", Range(0,4)) = 1
        [HDR] _Fill ("Fill Color", Color) = (0,0,0,1)
        _Additional ("Additional Lights", Range(0,3)) = 1
        [NoScaleOffset] _DiffuseRamp ("Diffuse Ramp", 2D) = "white" {}
        _RampWeight ("Ramp Weight", Range(0,1)) = 0
        _RampRow ("Ramp Row", Range(0,1)) = 0.5
        _RampAlpha ("Ramp Alpha Weight", Range(0,1)) = 0
        [NoScaleOffset] _NormalMap ("Normal Map", 2D) = "bump" {}
        [Enum(UnityNormal,0,LinearRG,1,AG,2,SplitRG_BA,3)] _NormalLayout ("Normal Layout", Float) = 0
        _NormalScale ("Diffuse Normal Strength", Range(0,2)) = 0
        _SpecNormalScale ("Specular Normal Strength", Range(0,2)) = 0
        [ToggleUI] _FlipGreen ("Invert Green", Float) = 0
        [NoScaleOffset] _MaskMap ("Mask Map", 2D) = "white" {}
        _MaskWeight ("Mask Weight", Range(0,1)) = 0
        [Enum(R,0,G,1,B,2,A,3)] _MetalChannel ("Metallic Channel", Float) = 0
        [Enum(R,0,G,1,B,2,A,3)] _SpecChannel ("Specular Channel", Float) = 1
        [Enum(R,0,G,1,B,2,A,3)] _AOChannel ("Occlusion Channel", Float) = 2
        [Enum(R,0,G,1,B,2,A,3)] _GlossChannel ("Smoothness Channel", Float) = 3
        [ToggleUI] _InvertGloss ("Invert Smoothness", Float) = 0
        _Occlusion ("Occlusion Strength", Range(0,1)) = 1
        _MaskReflectance ("Specular Mask Weight", Range(0,1)) = 1
        _Metallic ("Metallic", Range(0,1)) = 0
        _Smoothness ("Smoothness", Range(0,1)) = 0.5
        _Specular ("Specular Strength", Range(0,4)) = 0.15
        _SpecColor ("Specular Color", Color) = (1,1,1,1)
        _BroadPower ("Broad Lobe Exponent", Range(1,128)) = 8
        _NarrowPower ("Narrow Lobe Exponent", Range(8,1024)) = 128
        [NoScaleOffset] _SpecRamp ("Specular Ramp", 2D) = "white" {}
        _SpecRampWeight ("Specular Ramp Weight", Range(0,1)) = 0
        [NoScaleOffset] _Matcap ("MatCap", 2D) = "black" {}
        _MatcapGain ("MatCap Strength", Range(0,4)) = 0
        _MatcapTint ("MatCap Tint", Color) = (1,1,1,1)
        _MatcapMetal ("Metallic Influence", Range(0,1)) = 0
        _MatcapScale ("MatCap Scale", Range(0.1,2)) = 1
        _FaceWeight ("Face SDF Weight", Range(0,1)) = 0
        [NoScaleOffset] _FaceSDF ("Face SDF", 2D) = "white" {}
        [NoScaleOffset] _FaceMask ("Face Mask", 2D) = "white" {}
        _FaceMaskWeight ("Regular Shading in Green Channel", Range(0,1)) = 0
        [Enum(R,0,G,1,AverageRG,2,A,3)] _SDFChannels ("SDF Channel", Float) = 2
        [ToggleUI] _InvertSDF ("Invert SDF", Float) = 0
        [ToggleUI] _MirrorSDF ("Swap Sides", Float) = 0
        _SDFFeather ("Shadow Feather", Range(0.001,0.5)) = 0.09
        _SDFBias ("Shadow Bias", Range(-1,1)) = 0
        _FaceFill ("Shadow Fill", Range(0,1)) = 0.2
        _FaceSculpt ("Normal Influence", Range(0,1)) = 0.2
        _FaceForward ("Local Forward", Vector) = (0,0,1,0)
        _FaceRight ("Local Right", Vector) = (1,0,0,0)
        [NoScaleOffset] _FaceHighlight ("Face Highlight Mask", 2D) = "black" {}
        _FaceHighlightGain ("Highlight Strength", Range(0,2)) = 0
        _HighlightShift ("Highlight Shift (XY)", Vector) = (0,0,0,0)
        _Parallax ("Iris Parallax", Range(-0.15,0.15)) = 0
        _EyeCenter ("Iris Center (XY)", Vector) = (.5,.5,0,0)
        _EyeRatio ("Parallax Scale (XY)", Vector) = (1,1,0,0)
        _EyeRadius ("Parallax Radius", Range(0.01,1)) = 0.5
        _EyeReflection ("Reflection Strength", Range(0,3)) = 0
        [HDR] _EyeGlow ("Iris Glow", Color) = (0,0,0,1)
        [Enum(R,0,G,1,B,2,A,3)] _EyeMaskChannel ("Glow Mask Channel", Float) = 3
        _Anisotropy ("Anisotropy", Range(0,1)) = 0
        _FiberAngle ("Fiber Angle (Degrees)", Range(-180,180)) = 0
        [NoScaleOffset] _StrokeMap ("Strand Map", 2D) = "gray" {}
        [Enum(R,0,G,1,B,2,A,3)] _StrokeChannel ("Strand Channel", Float) = 0
        _StrokeST ("Strand Tiling and Offset", Vector) = (1,1,0,0)
        _StrokeStrength ("Strand Shift", Range(-1,1)) = 0
        _StrandShade ("Strand Shading", Range(0,1)) = 0
        _StrandChroma ("Strand Saturation", Range(0,3)) = 1
        _LobeShift ("Primary Shift", Range(-1,1)) = 0
        _LobePower ("Primary Exponent", Range(1,512)) = 48
        _SecondShift ("Secondary Shift", Range(-1,1)) = 0
        _SecondPower ("Secondary Exponent", Range(1,512)) = 14
        _SecondGain ("Secondary Strength", Range(0,2)) = 0
        _SecondColor ("Secondary Color", Color) = (1,1,1,1)
        _FiberEdge ("Grazing Attenuation", Range(0,1)) = 0.2
        _FabricLuster ("Fabric Sheen", Range(0,3)) = 0
        _FabricPower ("Sheen Exponent", Range(1,256)) = 16
        _FabricFresnel ("Sheen Fresnel", Range(0,2)) = 0
        [NoScaleOffset] _EmissionMap ("Emission Map", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (1,1,1,1)
        _EmissionPower ("Emission Strength", Range(0,20)) = 0
        _UsePackedEmission ("Use Packed Emission", Range(0,1)) = 0
        [Enum(R,0,G,1,B,2,A,3)] _EmissionChannel ("Emission Channel", Float) = 3
        _RimPower ("Rim Exponent", Range(0.1,12)) = 3
        _RimGain ("Rim Strength", Range(0,3)) = 0
        [HDR] _RimColor ("Rim Color", Color) = (1,1,1,1)
        _RimLit ("Main Light Influence", Range(0,1)) = 1
        _Outline ("Outline Width (Pixels)", Range(0,6)) = 0
        _OutlineColor ("Outline Color", Color) = (0.2,0.2,0.2,1)
        _OutlineMix ("Base Color Blend", Range(0,1)) = 0.5
        _OutlineDepth ("Depth Offset", Range(0,0.001)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="Lit" }
        Cull [_Cull]
        HLSLINCLUDE
        #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterNPRCommon.hlsl"
        ENDHLSL
        Pass
        {
            Name "Contour"
            // Draw after opaque depth priming, outside URP's ZTest Equal override.
            Tags { "LightMode"="ObjectOutline" }
            Cull Front ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex NPRContour
            #pragma fragment NPRContourPixel
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            ENDHLSL
        }
        Pass
        {
            Name "Character"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend [_SrcBlend] [_DstBlend], [_SrcBlendAlpha] [_DstBlendAlpha]
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex NPRVertex
            #pragma fragment NPRFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterNPRLighting.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex NPRShadow
            #pragma fragment NPRDepthPixel
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex NPRVertex
            #pragma fragment NPRDepthPixel
            #pragma multi_compile_instancing
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex NPRVertex
            #pragma fragment NPRDepthNormalPixel
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            ENDHLSL
        }
    }
    Fallback Off
    CustomEditor "Tsukuyomi.Rendering.Editor.ShaderGUI.CharacterNPRGUI"
}
