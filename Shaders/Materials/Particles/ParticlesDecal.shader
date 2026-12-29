Shader "TsukuyomiRP/Particles/Particles_Decal"
{
    Properties
    {
        [HDR] _MainColor ("Main Color", Color) = (1,1,1,1)
        _MainTex ("Main Texture", 2D) = "white" {}
        _MainTex_MoveCenter ("Main Texture Move & Center", Vector) = (0,0,0.5,0.5)
        [KeywordEnum(Rotate_MainTex,Move_MainTex)] _MainTex_Rotator ("Main Texture UV Animation", Float) = 0
        _MainTex_Rota ("Main Texture Rotation Speed", Float) = 0
        [Toggle] _ClampMainUV ("Clamp Main UV", Float) = 0

        _NoiseTex ("Noise Texture", 2D) = "white" {}
        [Enum(R,0,G,1,B,2,A,3)] _NoiseTex_Channel ("Noise Channel", Float) = 0
        _NoiseTex_MoveCenter ("Noise Texture Move & Center", Vector) = (0,0,0.5,0.5)
        [KeywordEnum(Rotate_NoiseTex,Move_NoiseTex)] _NoiseTex_Rotator ("Noise Texture UV Animation", Float) = 0
        _NoiseTex_Rota ("Noise Texture Rotation Speed", Float) = 0
        [Toggle] _NoiseMask ("Noise Mask", Float) = 0
        _NoiseMaskInt ("Noise Mask Intensity", Range(0,1)) = 0
        [Toggle] _NoiseDistortion ("Noise Distortion", Float) = 0
        _NoiseDistortionInt ("Noise Distortion Intensity", Range(0,1)) = 0
        [Toggle] _NoiseDissolve ("Noise Dissolve", Float) = 0
        _NoiseDissolveInt ("Noise Dissolve Intensity", Range(0,1)) = 0

        _MaskTex ("Mask Texture", 2D) = "white" {}
        [Enum(R,0,G,1,B,2,A,3)] _MaskTex_Channel ("Mask Channel", Float) = 0
        _MaskTex_MoveCenter ("Mask Texture Move & Center", Vector) = (0,0,0.5,0.5)
        [KeywordEnum(Rotate_MaskTex,Move_MaskTex)] _MaskTex_Rotator ("Mask Texture UV Animation", Float) = 0
        _MaskTex_Rota ("Mask Texture Rotation Speed", Float) = 0
        _MaskPower ("Mask Power", Float) = 1

        _DistortionTex ("Distortion Texture", 2D) = "black" {}
        [Enum(R,0,G,1,B,2,A,3)] _DistortionTex_Channel ("Distortion Channel", Float) = 0
        _Distortion ("Distortion", Range(0,1)) = 0
        _DistortionTex_MoveCenter ("Distortion Texture Move & Center", Vector) = (0,0,0.5,0.5)
        [KeywordEnum(Rotate_DistortionTex,Move_DistortionTex)] _DistortionTex_Rotator ("Distortion Texture UV Animation", Float) = 0
        _DistortionTex_Rota ("Distortion Texture Rotation Speed", Float) = 0

        [Toggle(_USEDISSOLVE)] _UseDissolve ("Use Dissolve", Float) = 0
        _DissolveTex ("Dissolve Texture", 2D) = "white" {}
        [Enum(R,0,G,1,B,2,A,3)] _DissolveTex_Channel ("Dissolve Channel", Float) = 0
        _DissolveProgress ("Dissolve Progress", Range(0,1)) = 0
        [Toggle(_USECUSTOMDATA)] _UseCustomData ("Use Custom1.x", Float) = 0
        [HDR] _DissolveColor ("Dissolve Edge Color", Color) = (1,1,1,1)
        _DissolveRange ("Dissolve Edge Range", Range(0,1)) = 0.5
        _DissolveControl ("Dissolve Direction Strength", Range(0,3)) = 0.5
        [Toggle] _DissolveAlphaControl ("Dissolve Controls Alpha", Float) = 0
        [Toggle] _CenterDissolve ("Center Dissolve", Float) = 0
        _DissolveMoveSmooth ("Dissolve Edge Smoothness", Range(0,1)) = 1
        [Toggle] _DissolveFlip ("Flip Dissolve Progress", Float) = 0
        _DissolveAxisDir ("Dissolve Axis Direction", Vector) = (0,0,0,0)
        _DissolveTex_MoveCenter ("Dissolve Texture Move & Center", Vector) = (0,0,0.5,0.5)
        [KeywordEnum(Rotate_DissolveTex,Move_DissolveTex)] _DissolveTex_Rotator ("Dissolve Texture UV Animation", Float) = 0
        _DissolveTex_Rota ("Dissolve Texture Rotation Speed", Float) = 0

        [HDR] _GlowColor ("Emission Color", Color) = (0,0,0,0)
        _Glow ("Emission Intensity", Range(0,100)) = 0

        _AngleFadeStart ("Angle Fade Start", Range(0,89)) = 60
        _AngleFadeEnd ("Angle Fade End", Range(1,90)) = 90

        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        [Enum(UnityEngine.Rendering.StencilOp)] _StencilOp ("Stencil Pass Operation", Float) = 0
        [Enum(UnityEngine.Rendering.StencilOp)] _StencilFailOp ("Stencil Fail Operation", Float) = 0
    }

    SubShader
    {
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
            Name "ParticleDecal"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile_fragment _ _EXPOSURE
            #pragma vertex vertParticleDecal
            #pragma fragment fragParticleDecal
            #pragma multi_compile_instancing
            #pragma instancing_options procedural:ParticleInstancingSetup

            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Particles/ParticleUVVariants.hlsl"
            #pragma shader_feature_local_fragment _USEDISSOLVE
            #pragma shader_feature_local_fragment _USECUSTOMDATA

            #include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Particles/Passes/ParticlesDecalForwardPass.hlsl"
            ENDHLSL
        }
    }

    CustomEditor "ParticlesDecalGUI"
}
