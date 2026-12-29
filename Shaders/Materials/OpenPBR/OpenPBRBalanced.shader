Shader "TsukuyomiRP/OpenPBR/Balanced"
{
    Properties
    {
        [Toggle(_ALPHATEST_ON)] _AlphaClip("AlphaClip", Float) = 0.0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Render Face", Float) = 2.0
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1, 1, 1, 1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5

        _Roughness("Roughness", Range(0.0, 1.0)) = 0.5
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _OcclusionStrength("Occlusion Strength", Range(0.0, 1.0)) = 1.0
        [NoScaleOffset] _RMOE("RMOE (R Roughness, G Metallic, B AO, A Emission Mask)", 2D) = "white" {}

        _BumpScale("Normal Scale", Float) = 1.0
        [Normal] _BumpMap("Normal Map", 2D) = "bump" {}

        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 1)

        [Header(OpenPBR Surface)]
        _OpenPBRDiffuseRoughness("Diffuse Roughness", Range(0,1)) = 0.5
        _OpenPBRIOR("Specular IOR", Range(1,3)) = 1.5
        _OpenPBRAnisotropy("Anisotropy", Range(0,1)) = 0
        _OpenPBRCoatWeight("Coat Weight", Range(0,1)) = 0
        _OpenPBRCoatRoughness("Coat Roughness", Range(0,1)) = 0.15
        _OpenPBRCoatIOR("Coat IOR", Range(1,3)) = 1.6
        _OpenPBRCoatColor("Coat Color", Color) = (1,1,1,1)
        _OpenPBRCoatDarkening("Coat Darkening", Range(0,1)) = 1
        [Normal] _OpenPBRCoatNormalMap("Coat Normal", 2D) = "bump" {}
        _OpenPBRCoatNormalScale("Coat Normal Scale", Range(0,2)) = 1
        _OpenPBRFuzzWeight("Fuzz Weight", Range(0,1)) = 0
        _OpenPBRFuzzColor("Fuzz Color", Color) = (1,1,1,1)
        _OpenPBRFuzzRoughness("Fuzz Roughness", Range(0,1)) = 0.5

        [Header(Tsukuyomi Lighting)]
        _MicroShadowOpacity("Micro Shadow Opacity", Range(0.0, 1.0)) = 1.0
        _IndirectDiffuseIntensity("Indirect Diffuse Intensity", Range(0.0, 2.0)) = 1.0
        _IndirectSpecularIntensity("Indirect Specular Intensity", Range(0.0, 2.0)) = 1.0
        _HorizonOcclusionPower("Horizon Occlusion Power", Range(0.0, 4.0)) = 2.0

        [ToggleOff(_SPECULARHIGHLIGHTS_OFF)] _SpecularHighlights("Specular Highlights", Float) = 1.0
        [ToggleOff(_SCREENSPACEREFLECTIONS_OFF)] _ScreenSpaceReflections("Screen Space Reflections", Float) = 1.0
        [ToggleOff(_ENVIRONMENTREFLECTIONS_OFF)] _EnvironmentReflections("Environment Reflections", Float) = 1.0

        [HideInInspector] _ClearCoatMask("_ClearCoatMask", Float) = 0.0
        [HideInInspector] _ClearCoatSmoothness("_ClearCoatSmoothness", Float) = 0.0

        [HideInInspector]_Surface("__surface", Float) = 0.0
        [HideInInspector]_Blend("__blend", Float) = 0.0
        [HideInInspector] _SrcBlend("__src", Float) = 1.0
        [HideInInspector] _DstBlend("__dst", Float) = 0.0
        [HideInInspector] _SrcBlendAlpha("__srcA", Float) = 1.0
        [HideInInspector] _DstBlendAlpha("__dstA", Float) = 0.0
        [HideInInspector] _ZWrite("__zw", Float) = 1.0
        [HideInInspector] _BlendModePreserveSpecular("_BlendModePreserveSpecular", Float) = 1.0
        [HideInInspector] _AlphaToMask("__alphaToMask", Float) = 0.0
        [HideInInspector] _AddPrecomputedVelocity("_AddPrecomputedVelocity", Float) = 0.0
        [HideInInspector] _XRMotionVectorsPass("_XRMotionVectorsPass", Float) = 1.0

        [ToggleOff(_RECEIVE_SHADOWS_OFF)] _ReceiveShadows("Receive Shadows", Float) = 1.0
        _QueueOffset("Queue Offset", Float) = 0.0

        [Header(FSR3 Reactivity)]
        _Fsr3ReactiveScale("Reactive Scale", Range(0.0, 1.0)) = 0.9
        _Fsr3CompositionScale("Composition Scale", Range(0.0, 1.0)) = 0.0

        [HideInInspector] _MainTex("BaseMap", 2D) = "white" {}
        [HideInInspector] _Color("Base Color", Color) = (1, 1, 1, 1)
        [HideInInspector] _GlossMapScale("Smoothness", Float) = 0.0
        [HideInInspector] _Glossiness("Smoothness", Float) = 0.0
        [HideInInspector] _GlossyReflections("EnvironmentReflections", Float) = 0.0

        [HideInInspector][NoScaleOffset] unity_Lightmaps("unity_Lightmaps", 2DArray) = "" {}
        [HideInInspector][NoScaleOffset] unity_LightmapsInd("unity_LightmapsInd", 2DArray) = "" {}
        [HideInInspector][NoScaleOffset] unity_ShadowMasks("unity_ShadowMasks", 2DArray) = "" {}
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
            "IgnoreProjector" = "True"
        }
        LOD 300

        HLSLINCLUDE
        #define TSUKUYOMI_OPENPBR_SAMPLE_HIGH 0
        #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiOpenPBRInput.hlsl"
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }

            Blend[_SrcBlend][_DstBlend], [_SrcBlendAlpha][_DstBlendAlpha]
            ZWrite[_ZWrite]
            Cull[_Cull]
            AlphaToMask[_AlphaToMask]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TsukuyomiPBRForwardVertex
            #pragma fragment TsukuyomiPBRForwardFragment

            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ForwardSurfaceVariants.hlsl"
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ForwardSpecularVariants.hlsl"
            #pragma multi_compile_local_fragment _ _TSUKUYOMI_PLANAR_REFLECTION

            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ForwardLightingVariants.hlsl"
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ForwardSSRVariants.hlsl"
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ForwardIrradianceVariants.hlsl"
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ForwardDecalVariants.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ForwardGIVariants.hlsl"

            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/OpenPBR/Passes/OpenPBRForwardPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "Fsr3Mask"
            Tags { "LightMode" = "TsukuyomiFsr3Mask" }

            Blend One One
            BlendOp Max
            ZWrite Off
            ZTest LEqual
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex TsukuyomiFsr3MaskVertex
            #pragma fragment TsukuyomiFsr3MaskFragment
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/Fsr3MaskVariants.hlsl"
            #include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Passes/Fsr3MaskPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ShadowCasterVariants.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/DepthOnlyVariants.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TsukuyomiPBRDepthNormalsVertex
            #pragma fragment TsukuyomiPBRDepthNormalsFragment

            #pragma shader_feature_local_fragment _NORMALMAP
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/DepthNormalsVariants.hlsl"

            #include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/PBR/Passes/PBRDepthNormalsPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "Meta"
            Tags { "LightMode" = "Meta" }

            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex UniversalVertexMeta
            #pragma fragment TsukuyomiPBRUniversalFragmentMeta

            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/MetaVariants.hlsl"

            #include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/PBR/Passes/PBRMetaPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            Cull[_Cull]
            ColorMask RG

            HLSLPROGRAM
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/MotionVectorsVariants.hlsl"

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/Utils/ObjectMotionVectors.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
    CustomEditor "Tsukuyomi.Rendering.Editor.TsukuyomiOpenPBRShaderGUI"
}
