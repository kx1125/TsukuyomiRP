#ifndef TSUKUYOMI_SSGI_SAMPLING_INCLUDED
#define TSUKUYOMI_SSGI_SAMPLING_INCLUDED

// Integer pixel centers. A ceil-half texel q represents full pixel 2q, including
// the final unpaired row/column. The color history is box-filtered separately.
uint SsgiPixelStride(float2 fullSize, float2 signalSize)
{
    return any(fullSize != signalSize) ? 2u : 1u;
}

uint2 SsgiReceiver(uint2 coord, uint stride)
{
    return coord * stride;
}

float2 SsgiSignalUv(float2 fullPixel, uint stride, float2 invSignalSize)
{
    return (fullPixel / stride + 0.5) * invSignalSize;
}

#endif
