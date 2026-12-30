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
        [Header(Character Layers)]
        [Enum(Tsukuyomi.Rendering.CharacterNPR.CharacterShadingModel)] _ShadingModel ("Shading Model", Float) = 0
        _DiffuseOffset ("Diffuse Offset", Range(-1,1)) = 0

        [NoScaleOffset] _EmotionMap ("Expression Atlas (2 x 2)", 2D) = "black" {}
        [IntRange] _EmotionIndex ("Expression Tile", Range(0,3)) = 0
        _EmotionBlend ("Expression Blend", Range(0,1)) = 0
        _SDFRimColor ("Skin Rim Tint", Color) = (1,1,1,1)
        _FaceRimOffScale ("Face Rim Scale", Range(0,4)) = 1
        _SkinRimOffScale ("Skin Rim Scale", Range(0,4)) = 0.5

        _AnisotropyDirX ("Strand Reference X", Range(-2,2)) = 0
        _AnisotropyEdgeFade ("Strand Edge Exponent", Range(0.01,8)) = 1
        _LineMap ("Hair Lines (R)", 2D) = "black" {}
        [ToggleUI] _UseLineMap ("Use Line Texture", Float) = 0
        _LineAmount ("Procedural Line Count", Range(1,1000)) = 300
        _LineIntensity ("Line Intensity", Range(0,1)) = 0
        _LineRange ("Line Range", Range(0,1)) = 0.9
        _LineValue ("Line Shift", Range(0,1)) = 0.55
        _LineSaturation ("Line Saturation", Range(0,3)) = 1

        [Enum(Tsukuyomi.Rendering.CharacterPart)] _CharacterPart ("Character Part", Float) = 0
        _HairPeakScale ("Hair Peak Multiplier", Range(0,3)) = 1
        [ToggleUI] _WriteMotionVectors ("Write Motion Vectors", Float) = 1
        _HairBaseTintColor ("Hair Tint at Alpha 1", Color) = (1,1,1,1)
        _HairAddTintColor ("Hair Tint at Alpha 0", Color) = (1,1,1,1)
        _Fsr3ReactiveScale ("FSR3 Reactive Scale", Range(0,1)) = 0
        _Fsr3CompositionScale ("FSR3 Composition Scale", Range(0,1)) = 0
        [Toggle(_ADD_PRECOMPUTED_VELOCITY)] _AddPrecomputedVelocity ("Precomputed Velocity", Float) = 0
        [HideInInspector] _XRMotionVectorsPass ("XR Motion Vectors", Float) = 1
        [HideInInspector] _DepthColorMask ("Depth Color Mask", Float) = 8
        [NoScaleOffset] _PaletteLut ("Palette LUT",2D)="white" {}
        _PaletteStrength ("Palette strength",Range(0,1))=0
        _HairShadowColor ("Shadow transmission", Vector) = (.54,.36,.38,1)
        [NoScaleOffset] _HairShadowMask ("Hair shadow mask (R)", 2D) = "white" {}
        _HairShadowStrength ("Shadow strength", Range(0,1)) = .68
        _HairShadowLength ("Projection length", Range(0,.15)) = .024
        _HairShadowVertical ("Vertical projection scale", Range(-1,1)) = 1
        _HairShadowDepth ("Maximum depth gap", Range(.001,.5)) = .145
        [IntRange] _HairStencilBit ("Receiver stencil bit", Range(1,255)) = 4
        _FringeOpacity ("Front opacity", Range(0,1)) = .66
        _ScreenRimStrength ("Strength", Range(0,2)) = .68
        _ScreenRimWidth ("Width", Range(0,.05)) = .0027
        _ScreenRimDepth ("Depth threshold", Range(0,.5)) = .015
        _ScreenRimSoftness ("Softness", Range(.0001,.5)) = .065
        _ScreenRimLight ("Light influence", Range(0,1)) = 1
        _ScreenRimFade ("Fade distance (0 disables)", Float) = 0
        _OutlineLight ("Directional outline", Range(0,1)) = 1
        _EyeContrast ("Iris contrast", Range(0,1)) = 1
        _LayerRimTint ("Edge tint",Color)=(1,1,1,1)
        [Header(Pipeline Lighting)]
        [Enum(Off,0,Screen,1,Direct,2)] _ObjectShadowMode ("Character shadows", Float)=1
        [Enum(Tsukuyomi.Rendering.CharacterNPR.CharacterLightingView)] _LightingView ("Pipeline debug", Float)=0
        _ObjectShadowStrength ("Character shadow strength", Range(0,1))=.72
        _ScreenAOStrength ("Screen AO strength", Range(0,1))=.5694
        _LayerShadowTint ("Shadow absorption",Vector)=(.52,.5,.44,0)
        [IntRange] _DepthRef ("Reference", Range(0,255)) = 0
        [IntRange] _DepthReadMask ("Read Mask", Range(0,255)) = 255
        [IntRange] _DepthWriteMask ("Write Mask", Range(0,255)) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _DepthComp ("Comparison", Float) = 8
        [Enum(UnityEngine.Rendering.StencilOp)] _DepthPass ("Pass Operation", Float) = 0
        [IntRange] _ColorRef ("Reference", Range(0,255)) = 0
        [IntRange] _ColorReadMask ("Read Mask", Range(0,255)) = 255
        [IntRange] _ColorWriteMask ("Write Mask", Range(0,255)) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ColorComp ("Comparison", Float) = 8
        [Enum(UnityEngine.Rendering.StencilOp)] _ColorPass ("Pass Operation", Float) = 0
        [IntRange] _LineRef ("Reference", Range(0,255)) = 0
        [IntRange] _LineReadMask ("Read Mask", Range(0,255)) = 255
        [IntRange] _LineWriteMask ("Write Mask", Range(0,255)) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _LineComp ("Comparison", Float) = 8
        [Enum(UnityEngine.Rendering.StencilOp)] _LinePass ("Pass Operation", Float) = 0
        [IntRange] _FringeRef ("Reference", Range(0,255)) = 2
        [IntRange] _FringeReadMask ("Read Mask", Range(0,255)) = 2
        [IntRange] _FringeWriteMask ("Write Mask", Range(0,255)) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _FringeComp ("Comparison", Float) = 3
        [Enum(UnityEngine.Rendering.StencilOp)] _FringePass ("Pass Operation", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _VeilSrc ("Source Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _VeilDst ("Destination Blend", Float) = 10
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="Lit" }
        Cull [_Cull]
        HLSLINCLUDE
        #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterNPRCommon.hlsl"
        #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/TsukuyomiCharacter.hlsl"
        TEXTURE2D(_PaletteLut);

        float ObjectVisibility(float3 positionWS, float2 uv, bool direct)
        {
            if (_ObjectShadowMode < .5 || _TsukuyomiEnablePerObjectShadow < .5) return 1;
            if (_ObjectShadowMode < 1.5 && !direct) return TsukuyomiScreenShadowRG(uv).g;
            return TsukuyomiSamplePerObjectShadow(positionWS);
        }

        float3 ObjectTransmission(float visibility)
        {
            return saturate(1 - _LayerShadowTint.rgb * ((1 - visibility) * _ObjectShadowStrength));
        }
        ENDHLSL

        Pass
        {
            Name "Contour"
            Tags { "LightMode"="ObjectOutline" }
            Cull Front ZWrite Off
            Stencil
            {
                Ref [_LineRef]
                ReadMask [_LineReadMask]
                WriteMask [_LineWriteMask]
                Comp [_LineComp]
                Pass [_LinePass]
            }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex NPRContour
            #pragma fragment LayeredContour
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            half4 LayeredContour(NPRVaryings v):SV_Target
            {
                if (!NPRUsesCharacterLayers())
                    return NPRContourPixel(v);
                if (_LightingView > 0) discard;
                half4 c = NPRContourPixel(v);
                float nl = saturate(dot(normalize(-v.normalWS), _MainLightPosition.xyz));
                c.rgb *= lerp(1, .83 + .76 * nl, _OutlineLight);
                return c;
            }
            ENDHLSL
        }
        Pass
        {
            Name "Character"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend [_SrcBlend] [_DstBlend], [_SrcBlendAlpha] [_DstBlendAlpha]
            ZWrite [_ZWrite]
            Stencil
            {
                Ref [_ColorRef]
                ReadMask [_ColorReadMask]
                WriteMask [_ColorWriteMask]
                Comp [_ColorComp]
                Pass [_ColorPass]
            }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex NPRVertex
            #pragma fragment NPRForward
            // Keep LOD in both stages. Instanced cross-fade changes Unity's per-draw array layout.
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterNPRVariants.hlsl"
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterNPRLighting.hlsl"
            #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/LayeredLighting.hlsl"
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask [_DepthColorMask]
            Stencil
            {
                Ref [_DepthRef]
                ReadMask [_DepthReadMask]
                WriteMask [_DepthWriteMask]
                Comp [_DepthComp]
                Pass [_DepthPass]
            }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex NPRVertex
            #pragma fragment NPRDepthPixel
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            ZWrite On
            Stencil
            {
                Ref [_DepthRef]
                ReadMask [_DepthReadMask]
                WriteMask [_DepthWriteMask]
                Comp [_DepthComp]
                Pass [_DepthPass]
            }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex NPRVertex
            #pragma fragment NPRDepthNormalPixel
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            ENDHLSL
        }
        Pass
        {
            Name "Hair shadow"
            Tags { "LightMode"="TsukuyomiHairShadow" }
            ZTest LEqual ZWrite Off ColorMask RGB
            Blend DstColor Zero
            Stencil
            {
                Ref [_HairStencilBit]
                ReadMask [_HairStencilBit]
                WriteMask [_HairStencilBit]
                Comp Equal
                Pass Zero
            }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ProjectHair
            #pragma fragment HairProjection
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            ENDHLSL
        }
        Pass
        {
            Name "Fringe"
            Tags { "LightMode"="TsukuyomiCharacterFringe" }
            Cull Back ZWrite Off ZTest LEqual
            Blend [_VeilSrc] [_VeilDst], Zero One
            Stencil
            {
                Ref [_FringeRef]
                ReadMask [_FringeReadMask]
                WriteMask [_FringeWriteMask]
                Comp [_FringeComp]
                Pass [_FringePass]
            }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex NPRVertex
            #pragma fragment HairOverEyes
            #include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterNPRVariants.hlsl"
            #include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterNPRLighting.hlsl"
            half4 HairOverEyes(NPRVaryings v, FRONT_FACE_TYPE side : FRONT_FACE_SEMANTIC):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v);
                if (_LightingView > 0 || _CharacterPart != TS_PART_HAIR || _FringeOpacity <= 0) discard;
                NPRLodFade(v.clip);
                float3 transmission;
                half4 col = NPRFragment(v, side, true, transmission);
                col.rgb *= transmission;
                float3 eye=GetWorldSpaceNormalizeViewDir(v.positionWS);
                float faceOn=smoothstep(.32,.88,dot(eye,_NprHeadForward.xyz));
                col.a=lerp(1,_FringeOpacity,faceOn)*NPRBase(v.uv).a;
                return col;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Fsr3Mask"
            Tags { "LightMode"="TsukuyomiFsr3Mask" }
            Blend One One
            BlendOp Max
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TsukuyomiFsr3MaskVertex
            #pragma fragment TsukuyomiFsr3MaskFragment
            #pragma multi_compile_instancing
            half NPRMaskCoverage(float2 uv)
            {
                return NPRAlpha(NPRClippedBase(uv));
            }
            #define TSUKUYOMI_FSR3_COVERAGE NPRMaskCoverage
            #include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Passes/Fsr3MaskPass.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "Meta"
            Tags { "LightMode"="Meta" }
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex UniversalVertexMeta
            #pragma fragment NPRMetaFragment
            #pragma shader_feature EDITOR_VISUALIZATION
            #include "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Character/Passes/CharacterNPRMetaPass.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode"="MotionVectors" }
            ColorMask RG
            HLSLPROGRAM
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local_vertex _ADD_PRECOMPUTED_VELOCITY
            // URP needs the alpha test hook to pass UVs for our uniform-driven cutouts.
            #define _ALPHATEST_ON 1
            half4 SampleBaseMap(float2 uv)
            {
                NPRSolidCoverage(uv);
                return 1;
            }
            // The common coverage function has already applied channel, opacity and tint.
            #define _Cutoff -1.0
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/Utils/ObjectMotionVectors.hlsl"
            ENDHLSL
        }
    }
    Fallback Off
    CustomEditor "Tsukuyomi.Rendering.Editor.ShaderGUI.CharacterNPRGUI"
}
