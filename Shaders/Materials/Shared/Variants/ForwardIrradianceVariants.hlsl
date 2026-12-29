// Only forward outputs that can write the diffuse history target use this group.
#pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
#pragma multi_compile_fragment _ _EXPOSURE
#pragma multi_compile_fragment _ _TSUKUYOMI_SCREEN_SPACE_GLOBAL_ILLUMINATION _TSUKUYOMI_DIFFUSE_MRT
#pragma require mrt4 : _TSUKUYOMI_DIFFUSE_MRT
