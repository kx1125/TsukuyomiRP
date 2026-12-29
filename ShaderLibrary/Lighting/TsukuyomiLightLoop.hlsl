#ifndef TSUKUYOMI_LIGHT_LOOP_INCLUDED
#define TSUKUYOMI_LIGHT_LOOP_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"

// Omit the branch entirely without light layers. An unconditional if (true)
// can still change instruction scheduling in the OpenPBR High variant.
#if defined(_LIGHT_LAYERS)
    #define TSUKUYOMI_IF_LIGHT_LAYER_MATCHES(light, layers) if (IsMatchingLightLayer(light.layerMask, layers))
#else
    #define TSUKUYOMI_IF_LIGHT_LAYER_MATCHES(light, layers)
#endif

// As in URP's LIGHT_LOOP_BEGIN, inputData is the caller's fragment input.
// Expand the same expression for clustered directional and regular lights.
// The caller owns accumulation (including MRT, split SSS and the Toon rim cache).
#define TSUKUYOMI_VISIT_LIGHT(light, mask, layers, evaluate) \
    Light light = GetAdditionalLight(lightIndex, inputData.positionWS, mask); \
    TSUKUYOMI_IF_LIGHT_LAYER_MATCHES(light, layers) { evaluate; }

#if USE_CLUSTER_LIGHT_LOOP
    #define TSUKUYOMI_CLUSTERED_DIRECTIONALS(light, mask, layers, evaluate) \
        [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex) \
        { \
            CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK \
            TSUKUYOMI_VISIT_LIGHT(light, mask, layers, evaluate) \
        }
#else
    #define TSUKUYOMI_CLUSTERED_DIRECTIONALS(light, mask, layers, evaluate)
#endif

#define TSUKUYOMI_ADDITIONAL_LIGHTS(light, mask, layers, evaluate) \
    { \
        uint pixelLightCount = GetAdditionalLightsCount(); \
        TSUKUYOMI_CLUSTERED_DIRECTIONALS(light, mask, layers, evaluate) \
        LIGHT_LOOP_BEGIN(pixelLightCount) \
            TSUKUYOMI_VISIT_LIGHT(light, mask, layers, evaluate) \
        LIGHT_LOOP_END \
    }

#endif
