#ifndef VOLUMETRIC_VARIABLES_INCLUDED
#define VOLUMETRIC_VARIABLES_INCLUDED

#if defined(UNITY_STEREO_INSTANCING_ENABLED) || defined(UNITY_STEREO_MULTIVIEW_ENABLED)
    #define RW_TEXTURE2D_X(type, name) RWTexture2DArray<type> name
    #define COORD_TEXTURE2D_X(coord) uint3(coord, SLICE_ARRAY_INDEX)
#else
    #define RW_TEXTURE2D_X(type, name) RWTexture2D<type> name
    #define COORD_TEXTURE2D_X(coord) coord
#endif

CBUFFER_START(ShaderVariablesVolumetricFog)
int _FrameCount;
uint _CustomAdditionalLightsCount;
float _Distance;
float _BaseHeight;

float _MaximumHeight;
float _GroundHeight;
float _Density;
float _Absortion;

float _ProbeVolumeContributionWeight;
float3 _Tint;

// x anisotropy, y scattering, z squared source radius. Slot indices match ForwardLights.
float4 _MainFogLight;
float4 _FogLights[MAX_VISIBLE_LIGHTS];

int _MaxSteps;
float _TransmittanceThreshold;
CBUFFER_END

#endif
