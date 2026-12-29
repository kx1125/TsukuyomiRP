// Depth normals with optional smoothness. CharacterStandard deliberately omits smoothness.
#pragma shader_feature_local_fragment _ALPHATEST_ON
#pragma multi_compile _ LOD_FADE_CROSSFADE
#pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
#pragma multi_compile_fragment _ _WRITE_SMOOTHNESS
#pragma shader_feature_local_fragment _SCREENSPACEREFLECTIONS_OFF
#define TSUKUYOMI_DEPTH_NORMALS_SMOOTHNESS 1
#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
#pragma multi_compile_instancing
#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
