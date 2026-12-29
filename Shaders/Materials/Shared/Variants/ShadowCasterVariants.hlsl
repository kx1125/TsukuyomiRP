// Alpha clipping, instancing, LOD and punctual shadows for the standard shadow caster.
#pragma shader_feature_local _ALPHATEST_ON
#pragma multi_compile_instancing
#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
#pragma multi_compile _ LOD_FADE_CROSSFADE
#pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
