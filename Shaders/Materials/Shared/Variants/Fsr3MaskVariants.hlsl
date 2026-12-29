// Alpha-tested reactive masks. Glass uses its own opaque mask variant.
#pragma shader_feature_local_fragment _ALPHATEST_ON
#pragma multi_compile_instancing
#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
