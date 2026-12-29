// Forward and skin lighting share the normal and cutout inputs. The mask has its own minimal set.
#pragma multi_compile_local_fragment _ _SSS_ON
#pragma shader_feature_local_fragment _NORMALMAP
#pragma shader_feature_local_fragment ENABLE_DETAIL_NORMALMAP
#pragma shader_feature_local _RECEIVE_SHADOWS_OFF
#pragma shader_feature_local_fragment _ALPHATEST_ON
#if !defined(TSUKUYOMI_DIFFUSE_ONLY)
#pragma shader_feature_local_fragment _EMISSION
#include_with_pragmas "Packages/tsukuyomi.render-pipelines.universal/Shaders/Materials/Shared/Variants/ForwardSpecularVariants.hlsl"
#endif
