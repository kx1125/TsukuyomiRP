// SSR needs both the camera switch and the material opt-out. Water only uses the camera switch.
#pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
#pragma shader_feature_local_fragment _SCREENSPACEREFLECTIONS_OFF
