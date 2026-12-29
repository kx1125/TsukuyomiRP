Shader "TsukuyomiRP/Particles/Particles_Standard"
{
    Properties
    {
        [HDR] _MainColor ("MainColor", color) = (1,1,1,1)
        _MainTex ("MainTex", 2D) = "white" {}
        _MainTex_MoveCenter ("MainTex_Move&Center", Vector) = (0,0,0,0)
        [KeywordEnum(Rotate_MainTex,Move_MainTex)] _MainTex_Rotator ("MainTex_Rotator", Float) = 0
        _MainTex_Rota ("MainTex_Rota", Float) = 0
        // ParticlesStandardGUI sets the custom-data and soft-particle keywords. Other toggles are uniforms.
        [ToggleUI] _UseCustomData ("Use CustomData", Float) = 0
        [ToggleUI] _ClampMainUV ("Clamp MainUV", Float) = 0
        _NoiseTex ("NoiseTex", 2D) = "white" {}
        [Enum(R,0,G,1,B,2,A,3)] _NoiseTex_Channel ("NoiseTex Channel", Float) = 0
        _NoiseTex_MoveCenter ("NoiseTex_Move&Center", Vector) = (0,0,0.5,0.5)
        [KeywordEnum(Rotate_NoiseTex,Move_NoiseTex)] _NoiseTex_Rotator ("NoiseTex_Rotator", Float) = 0
        _NoiseTex_Rota ("NoiseTex_Rota", Float) = 0
        [ToggleUI] _NoiseMask("Noise_Mask", float) = 0
        _NoiseMaskInt("Noise_Mask Intensity", range(0,1)) = 0
        [ToggleUI] _NoiseDistortion("Noise_Distortion", float) = 0
        _NoiseDistortionInt("Noise_Distortion Intensity", range(0,1)) = 0
        [ToggleUI] _NoiseDissolve("Noise_Dissolve", float) = 0
        _NoiseDissolveInt("Noise_Dissolve Intensity", range(0,1)) = 0
        [ToggleUI] _NoiseFresnel("Noise_Fresnel", float) = 0
        _NoiseFresnelInt("Noise_Fresnel Intensity", range(0,1)) = 0
        _MaskTex ("MaskTex", 2D) = "white" {}
        [Enum(R,0,G,1,B,2,A,3)] _MaskTex_Channel ("MaskTex Channel", Float) = 0
        _MaskTex_MoveCenter ("MaskTex_Move&Center", Vector) = (0,0,0.5,0.5)
        [KeywordEnum(Rotate_MaskTex,Move_MaskTex)] _MaskTex_Rotator ("MaskTex_Rotator", Float) = 0
        _MaskTex_Rota ("Mask_Rota", Float) = 0
        _MaskPower ("MaskPower", Float) = 1
        _DistortionTex ("DistortionTex", 2D) = "black" {}
        [Enum(R,0,G,1,B,2,A,3)] _DistortionTex_Channel ("DistortionTex Channel", Float) = 0
        _Distortion ("Distortion", Range(0, 1)) = 0
        _DistortionTex_MoveCenter ("DistortionTex_Move&Center", Vector) = (0,0,0.5,0.5)
        [KeywordEnum(Rotate_DistortionTex,Move_DistortionTex)] _DistortionTex_Rotator ("DistortionTex_Rotator", Float) = 0
        _DistortionTex_Rota ("DistortionTex_Rota", Float) = 0
        _DissolveTex ("DissolveTex", 2D) = "white" {}
        [Enum(R,0,G,1,B,2,A,3)] _DissolveTex_Channel ("DissolveTex Channel", Float) = 0
        _DissolveProgress ("DissolveProgress", Range(0, 1)) = 0
        [HDR]_DissolveColor ("DissolveColor", color) = (1,1,1,1)
        _DissolveRange ("DissolveRange", Range(0, 1)) = 0.5
        _DissolveControl ("_DissolveControl", Range(0, 3)) = 0.5
        [ToggleUI] _DissolveAlphaControl ("_DissolveAlphaControl", Float) = 0
        [ToggleUI] _CenterDissolve ("Center Dissolve", Float) = 0
        _DissolveMoveSmooth ("Dissolve Move Smooth", Range(0,1)) = 1
        [ToggleUI] _DissolveFlip ("Dissolve Flip", Float) = 0
        _DissolveAxisDir ("Dissolve Axis Dir", Vector) = (0,0,0,0)
        _DissolveTex_MoveCenter ("DissolveTex_Move&Center", Vector) = (0,0,0.5,0.5)
        [KeywordEnum(Rotate_DissolveTex,Move_DissolveTex)] _DissolveTex_Rotator ("DistortionTex_Rotator", Float) = 0
        _DissolveTex_Rota ("DissolveTex_Rota", Float) = 0
        _GlowColor ("Glow Color", Color) = (0,0,0,0)
        _Glow ("Glow Color Intensity", Range(0, 100)) = 0

        [ToggleUI] _SoftParticlesEnabled ("Soft Particles", Float) = 0
        _SoftParticlesNearFadeDistance ("Soft Particles Near Fade", Float) = 0
        _SoftParticlesFarFadeDistance ("Soft Particles Far Fade", Float) = 1
        [HideInInspector] _SoftParticleFadeParams ("Soft Particle Fade Params", Vector) = (0,1,0,0)

        [Enum(Cull Off,0, Cull Front,1, Cull Back,2)] _CullMode ("Culling", Float) = 2
        [Enum(UnityEngine.Rendering.BlendMode)]_SrcBlend ("SrcBlend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)]_DstBlend ("DstBlend", Float) = 10

        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", float) = 0
        [Enum(UnityEngine.Rendering.StencilOp)] _StencilOp ("Stencil Pass Operation", Float) = 0
        [Enum(UnityEngine.Rendering.StencilOp)] _StencilFailOp ("Stencil Fail Operation", Float) = 0

        [ToggleUI] _FresnelAlphaControl("Fresnel Control Alpha", float) = 0
        _FresnelColor ("Fresnel Color", color) = (1,1,1,1)
        _FresnelRange ("Fresnel Range", Range(0,1)) = 0.5
        _FresnelSmooth ("Fresnel Smooth", Range(0,1)) = 0.1

    }

    SubShader{
        Tags
        {
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            Fail [_StencilFailOp]
        }

        Pass
        {
            Name "Particle"

            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull[_CullMode]

            HLSLPROGRAM
            #pragma target 2.0
            #pragma multi_compile_fragment _ _EXPOSURE
            #pragma vertex vertParticle
            #pragma fragment fragParticle

            #pragma multi_compile_instancing

            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Particles/ParticleUVVariants.hlsl"
            #pragma shader_feature_local _USEFRESNEL
            #pragma shader_feature_local_fragment _USEDISSOLVE
            #pragma shader_feature_local _USECUSTOMDATA
            #pragma shader_feature_local _SOFTPARTICLES_ON

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareExposureTexture.hlsl"
            #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/SkyAtmosphere/AerialPerspective.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRendering.hlsl"

            #include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Particles/Passes/ParticlesStandardForwardPass.hlsl"
            ENDHLSL
        }
    }
    CustomEditor "ParticlesStandardGUI"
}
