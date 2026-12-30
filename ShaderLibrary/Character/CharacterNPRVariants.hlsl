#ifndef TSUKUYOMI_CHARACTER_NPR_VARIANTS_INCLUDED
#define TSUKUYOMI_CHARACTER_NPR_VARIANTS_INCLUDED

// Character and Fringe share the same model and light loop. Auxiliary passes
// read _ShadingModel directly and need neither set of variants.
#pragma shader_feature_local_fragment _ _NPR_FACE _NPR_HAIR

// URP ForwardLights disables both additional-light keywords in Forward+.
// Core.hlsl enables the pixel loop internally when _CLUSTER_LIGHT_LOOP is set.
#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS _CLUSTER_LIGHT_LOOP

#pragma multi_compile _ LOD_FADE_CROSSFADE
#pragma multi_compile_fragment _ _EXPOSURE
#pragma instancing_options renderinglayer
#pragma multi_compile_instancing
#pragma multi_compile_fog
#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
#pragma multi_compile_fragment _ _SHADOWS_SOFT
#pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
#pragma multi_compile_fragment _ _LIGHT_COOKIES
#pragma multi_compile _ _LIGHT_LAYERS
#endif
