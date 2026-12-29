Shader "TsukuyomiRP/Lit/SpecularPBR"
{
    Properties
    {
        [Enum(Common,0,Skin,1)] _MaterialType("Material Type", Float) = 0
        [Toggle(_ALPHATEST_ON)] _AlphaClip("Alpha Clipping", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Render Face", Float) = 2
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0,1)) = 0.5
        [NoScaleOffset] _PBRMask("PBR Mask (R Specular G Roughness B Metallic A Skin)", 2D) = "white" {}
        _Roughness("Roughness", Range(0,1)) = 0.5
        _Metallic("Metallic", Range(0,1)) = 0
        [NoScaleOffset] _OcclusionMap("Occlusion", 2D) = "white" {}
        _OcclusionColor("Occlusion Color", Color) = (0,0,0,1)
        [Normal][NoScaleOffset] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Range(0,2)) = 1
        _BumpTile("Normal Tile", Range(1,20)) = 1
        [Toggle(ENABLE_DETAIL_NORMALMAP)] _DetailNormal("Detail Normal", Float) = 0
        [Normal][NoScaleOffset] _DetailNormalMap("Detail Normal Map", 2D) = "bump" {}
        _DetailNormalMapScale("Detail Normal Scale", Range(0,2)) = 1
        _DetailNormalMapTile("Detail Normal Tile", Float) = 1
        [NoScaleOffset] _EmissionMap("Emission Map", 2D) = "white" {}
        [HDR] _EmissionColor("Emission Color", Color) = (0,0,0,1)
        [Toggle(TRANSMISSION)] _Transmission("Transmission", Float) = 0
        [NoScaleOffset] _TransmissionMap("Transmission Map", 2D) = "white" {}
        _TransmissionColor("Transmission Color", Color) = (0.2,0.2,0.2,1)
        TransmissionOcc("Transmission Occlusion", Range(0,1)) = 1
        TransmissionShadows("Transmission Shadows", Range(0,1)) = 1
        TransmissionRange("Transmission Range", Range(0,5)) = 0.5
        DynamicPassTransmission("Dynamic Pass Transmission", Range(0,1)) = 1
        _MicroShadowOpacity("Micro Shadow Opacity", Range(0,1)) = 1
        _IndirectDiffuseIntensity("Indirect Diffuse Intensity", Range(0,2)) = 1
        _IndirectSpecularIntensity("Indirect Specular Intensity", Range(0,2)) = 1
        _HorizonOcclusionPower("Horizon Occlusion Power", Range(0,4)) = 2
        [ToggleOff(_SPECULARHIGHLIGHTS_OFF)] _SpecularHighlights("Specular Highlights", Float) = 1
        [ToggleOff(_SCREENSPACEREFLECTIONS_OFF)] _ScreenSpaceReflections("Screen Space Reflections", Float) = 1.0
        [ToggleOff(_ENVIRONMENTREFLECTIONS_OFF)] _EnvironmentReflections("Environment Reflections", Float) = 1
        [ToggleOff(_RECEIVE_SHADOWS_OFF)] _ReceiveShadows("Receive Shadows", Float) = 1
        _QueueOffset("Queue Offset", Float) = 0
        [HideInInspector] _Surface("Surface", Float) = 0
        [HideInInspector] _AlphaToMask("Alpha To Mask", Float) = 0
        [HideInInspector] _AddPrecomputedVelocity("Add Precomputed Velocity", Float) = 0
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

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }

            ZWrite On
            Cull[_Cull]
            AlphaToMask[_AlphaToMask]

            HLSLPROGRAM
            #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSpecularPBRInput.hlsl"
            #pragma target 4.5
            #pragma vertex TsukuyomiSpecularPBRForwardVertex
            #pragma fragment TsukuyomiSpecularPBRForwardFragment
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/PBR/SpecularPBRVariants.hlsl"

            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ForwardLightingVariants.hlsl"
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ForwardSSRVariants.hlsl"
            #pragma multi_compile_local_fragment _ _TSUKUYOMI_PLANAR_REFLECTION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile_fragment _ _EXPOSURE
            #pragma multi_compile_fragment _ _TSUKUYOMI_SCREEN_SPACE_GLOBAL_ILLUMINATION
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ForwardDecalVariants.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ForwardGIVariants.hlsl"

            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/PBR/Passes/SpecularPBRForwardPass.hlsl"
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
            #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSpecularPBRInput.hlsl"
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
            #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSpecularPBRInput.hlsl"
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
            #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSpecularPBRInput.hlsl"
            #pragma target 4.5
            #pragma vertex TsukuyomiSpecularPBRDepthNormalsVertex
            #pragma fragment TsukuyomiSpecularPBRDepthNormalsFragment

            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local ENABLE_DETAIL_NORMALMAP
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/DepthNormalsVariants.hlsl"

            #include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/PBR/Passes/SpecularPBRDepthNormalsPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "Meta"
            Tags { "LightMode" = "Meta" }

            Cull Off

            HLSLPROGRAM
            #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSpecularPBRInput.hlsl"
            #pragma target 4.5
            #pragma vertex UniversalVertexMeta
            #pragma fragment TsukuyomiSpecularPBRMetaFragment

            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/MetaVariants.hlsl"

            #include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/PBR/Passes/SpecularPBRMetaPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            Cull[_Cull]
            ColorMask RG

            HLSLPROGRAM
            #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSpecularPBRInput.hlsl"
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/MotionVectorsVariants.hlsl"

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/Utils/ObjectMotionVectors.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "SSSSkinMask"
            Tags { "LightMode" = "SSSSkinMask" }
            ZWrite On
            ZTest LEqual
            Cull[_Cull]
            ColorMask R
            HLSLPROGRAM
            #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSpecularPBRInput.hlsl"
            #pragma target 4.5
            #pragma vertex TsukuyomiMaskVertex
            #pragma fragment TsukuyomiSpecularPBRMaskFragment

            // Skin participation can change at runtime. No lighting is evaluated here.
            #pragma multi_compile_local_fragment _ _SSS_ON
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            // URP AlphaDiscard checks the scene override in debug views.
            #pragma multi_compile_fragment _ DEBUG_DISPLAY
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/PBR/Passes/SpecularPBRMaskPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "SSSSkinLighting"
            Tags { "LightMode" = "SSSSkinLighting" }
            ZWrite Off
            ZTest LEqual
            Cull[_Cull]

            HLSLPROGRAM
            #define TSUKUYOMI_SPECULAR_PBR_SSS_LIGHTING_PASS 1
            // The blur source contains diffuse lighting and transmission only.
            #define TSUKUYOMI_DIFFUSE_ONLY 1
            #pragma shader_feature_local_fragment TRANSMISSION
            #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Material/TsukuyomiSpecularPBRInput.hlsl"
            #pragma target 4.5
            #pragma vertex TsukuyomiSpecularPBRForwardVertex
            #pragma fragment TsukuyomiSpecularPBRSSSLightingFragment
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/PBR/SpecularPBRVariants.hlsl"

            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ForwardLightingVariants.hlsl"
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile_fragment _ _EXPOSURE
            #pragma multi_compile_fragment _ _TSUKUYOMI_SCREEN_SPACE_GLOBAL_ILLUMINATION
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ForwardDecalVariants.hlsl"

            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ForwardGIVariants.hlsl"

            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/PBR/Passes/SpecularPBRForwardPass.hlsl"

            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
    CustomEditor "Tsukuyomi.Rendering.Editor.ShaderGUI.TsukuyomiSpecularPBRShaderGUI"
}
