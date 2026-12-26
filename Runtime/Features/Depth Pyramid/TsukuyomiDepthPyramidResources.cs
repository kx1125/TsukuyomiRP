using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace Tsukuyomi.Rendering
{
    internal static class TsukuyomiDepthPyramidResources
    {
        public const int MaxMipCount = 15;
        public const string DepthPyramid = "_TsukuyomiDepthPyramid";
        public const string DepthPyramidMipLevelOffsets = "_TsukuyomiDepthPyramidMipLevelOffsets";

        private const int LayoutCacheCapacity = 8;
        private static readonly System.Collections.Generic.Dictionary<Vector2Int, PackedMipChainInfo> Layouts = new();
        private static readonly System.Collections.Generic.Queue<Vector2Int> LayoutOrder = new();

        public static PackedMipChainInfo ComputePackedMipChainInfo(int width, int height)
        {
            width = Mathf.Max(1, width);
            height = Mathf.Max(1, height);

            var key = new Vector2Int(width, height);
            if (Layouts.TryGetValue(key, out var cached))
                return cached;

            Vector2Int[] mipSizes = new Vector2Int[MaxMipCount];
            Vector2Int[] mipOffsets = new Vector2Int[MaxMipCount];
            Vector2Int atlasSize = key;
            mipSizes[0] = key;

            // Pack odd levels below the previous mip and even levels to its right.
            // Keep the first reduction even for a 1x1 source, as in the original layout.
            int mipCount = 1;
            Vector2Int mipSize = key;
            do
            {
                Vector2Int offset = mipOffsets[mipCount - 1];
                if ((mipCount & 1) != 0) offset.y += mipSize.y;
                else offset.x += mipSize.x;

                mipSize.x = (mipSize.x + 1) >> 1;
                mipSize.y = (mipSize.y + 1) >> 1;
                mipSizes[mipCount] = mipSize;
                mipOffsets[mipCount] = offset;
                atlasSize = Vector2Int.Max(atlasSize, offset + mipSize);
                mipCount++;
            } while (mipCount < MaxMipCount && (mipSize.x > 1 || mipSize.y > 1));

            var result = new PackedMipChainInfo(atlasSize, mipSizes, mipOffsets, mipCount);
            if (Layouts.Count == LayoutCacheCapacity)
                Layouts.Remove(LayoutOrder.Dequeue());
            Layouts.Add(key, result);
            LayoutOrder.Enqueue(key);
            return result;
        }

        public static TextureSlot CreateDepthPyramidSlot(RenderTextureDescriptor cameraDescriptor, ResourceAccess access)
        {
            return CreateDepthPyramidSlot(access,
                ComputePackedMipChainInfo(cameraDescriptor.width, cameraDescriptor.height));
        }

        public static TextureSlot CreateDepthPyramidSlot(ResourceAccess access, PackedMipChainInfo mipInfo)
        {
            TextureDesc desc = TextureDescriptors.Color2D(mipInfo.TextureSize.x, mipInfo.TextureSize.y,
                GraphicsFormat.R32_SFloat, DepthPyramid, randomWrite: true);
            return access switch
            {
                ResourceAccess.Read => TextureSlot.Read(DepthPyramid, desc),
                ResourceAccess.Write => TextureSlot.Write(DepthPyramid, desc),
                ResourceAccess.ReadWrite => TextureSlot.ReadWrite(DepthPyramid, desc),
                _ => TextureSlot.Read(DepthPyramid, desc)
            };
        }

        public static BufferSlot CreateDepthPyramidMipLevelOffsetsBufferSlot(ResourceAccess access)
        {
            BufferDesc desc = new(MaxMipCount, sizeof(int) * 2, GraphicsBuffer.Target.Structured)
            {
                name = DepthPyramidMipLevelOffsets
            };

            return access switch
            {
                ResourceAccess.Read => BufferSlot.Read(DepthPyramidMipLevelOffsets, desc),
                ResourceAccess.Write => BufferSlot.Write(DepthPyramidMipLevelOffsets, desc),
                ResourceAccess.ReadWrite => BufferSlot.ReadWrite(DepthPyramidMipLevelOffsets, desc),
                _ => BufferSlot.Read(DepthPyramidMipLevelOffsets, desc)
            };
        }

        internal readonly struct PackedMipChainInfo
        {
            public readonly Vector2Int TextureSize;
            public readonly Vector2Int[] MipSizes;
            public readonly Vector2Int[] MipOffsets;
            public readonly int MipCount;

            public Vector4 FirstTwoDepthMipOffsets
            {
                get
                {
                    Vector2Int first = MipCount > 1 ? MipOffsets[1] : Vector2Int.zero;
                    Vector2Int second = MipCount > 2 ? MipOffsets[2] : first;
                    return new Vector4(first.x, first.y, second.x, second.y);
                }
            }

            public PackedMipChainInfo(
                Vector2Int textureSize,
                Vector2Int[] mipSizes,
                Vector2Int[] mipOffsets,
                int mipCount)
            {
                TextureSize = textureSize;
                MipSizes = mipSizes;
                MipOffsets = mipOffsets;
                MipCount = mipCount;
            }
        }
    }
}
