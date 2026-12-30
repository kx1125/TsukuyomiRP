#ifndef TSUKUYOMI_CHARACTER_NPR_FACE_INCLUDED
#define TSUKUYOMI_CHARACTER_NPR_FACE_INCLUDED

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterPalette.hlsl"

float4 TsukuyomiFaceReadSdf(float2 uv)
{
    if (_MirrorSDF > 0) uv.x = 1 - uv.x;
    float4 field = SAMPLE_TEXTURE2D_LOD(_FaceSDF, sampler_LinearClamp, uv, 0);
    if (_InvertSDF > 0) field.rg = 1 - field.rg;
    field.rg = saturate(field.rg - _SDFBias);
    return field;
}

float4 TsukuyomiFaceSampleRamp(float coordinate)
{
    return NPRModelRamp(coordinate * .5 + .5);
}

float3 TsukuyomiFaceSampleHighlight(float2 uv, float2 headView)
{
    return SAMPLE_TEXTURE2D(_FaceHighlight, sampler_LinearRepeat, uv + headView * _HighlightShift.xy).rgb
        * _FaceHighlightGain;
}

#include "Packages/tsukuyomi.render-pipelines.universal/ShaderLibrary/Character/CharacterNPRFaceModel.hlsl"

struct NPRLightingContext
{
    TsukuyomiFaceSurface face;
    TsukuyomiFaceMainResponse main;
};

float3 NPRFaceLighting(NPRSurface s, NPRVaryings v, float alpha, Light key, out NPRLightingContext context)
{
    TsukuyomiFaceSurface face = (TsukuyomiFaceSurface)0;
    float3 positionWS = v.positionWS;
    face.albedo = NPRFaceAlbedo(s.base, s.uv);
    face.shadowAlbedo = NPRShadowAlbedo(face.albedo);
    // Only the shadow base uses the sRGB-indexed strip. Leave the lit side and highlights intact.
    if (_PaletteStrength > 0)
    {
        float3 graded;
        if (NPRReadPalette(LinearToSRGB(saturate(face.albedo)), graded))
            face.shadowAlbedo = lerp(face.shadowAlbedo, graded, _PaletteStrength);
    }
    face.alphaMask = alpha;
    face.objectTransmission = s.objectTransmission;
    face.mask = SAMPLE_TEXTURE2D(_FaceMask, sampler_BaseMap, s.uv);
    face.mask.g = lerp(1, face.mask.g * _FaceMaskWeight, _FaceWeight);

    float3 forward, right;
    FaceBasis(forward, right);
    float3x3 axes = transpose(float3x3(right, cross(forward, right), forward));
    float3 origin = _NprHeadPosition.w > 0 ? _NprHeadPosition.xyz : positionWS - forward;
    TsukuyomiFaceFrame frame = TsukuyomiFaceMakeFrame(axes, origin, positionWS, s.normal, face.mask,
        mul((float3x3)UNITY_MATRIX_I_V, float3(0, 0, 1)));
    float3 ambient = _Fill.rgb + NPRIndirect(frame.giNormalWS) * _Ambient;
    key = NPRModelLight(key, _SunGain);
    context.face = face;
    context.main = TsukuyomiFaceMainLight(face, frame, s.uv, s.normal, s.eye, key);
    return TsukuyomiFaceCompose(face, context.main, ambient, key.color * key.distanceAttenuation);
}

float3 NPRAdditionalLight(NPRSurface s, NPRLightingContext context, Light light)
{
    return TsukuyomiFaceAdditionalLight(context.face, context.main, s.normal, s.eye,
        NPRModelLight(light, _Additional));
}

#endif
