#ifndef TSUKUYOMI_CHARACTER_PALETTE_INCLUDED
#define TSUKUYOMI_CHARACTER_PALETTE_INCLUDED

// Horizontal N x N x N strip. Interpolate between adjacent blue slices.
bool NPRReadPalette(float3 coordinate, out float3 graded)
{
    graded = 0;
    uint width,height;
    _PaletteLut.GetDimensions(width,height);
    if (height < 2 || width != height*height) return false;
    float3 v = saturate(coordinate)*(height-1);
    float slice = floor(v.z);
    float2 uv = (float2(slice*height,0)+v.xy+.5)/float2(width,height);
    float3 a = SAMPLE_TEXTURE2D_LOD(_PaletteLut,sampler_LinearClamp,uv,0).rgb;
    float3 b = SAMPLE_TEXTURE2D_LOD(_PaletteLut,sampler_LinearClamp,uv+float2(1.0/height,0),0).rgb;
    graded = lerp(a,b,frac(v.z));
    return true;
}

#endif
