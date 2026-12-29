using Tsukuyomi.Rendering.Editor.ShaderGUI;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering.Editor
{
    public sealed class TsukuyomiOpenPBRShaderGUI : UnityEditor.ShaderGUI
    {
        public override void ValidateMaterial(Material material)
        {
            bool emission = LitMaterialState.SetRMOEKeywords(material, useThreshold: true);
            bool clip = LitMaterialState.IsClipped(material);
            bool transparent = LitMaterialState.IsTransparent(material);
            LitMaterialState.SetSurfaceKeywords(material, transparent, clip);
            if (!transparent)
            {
                LitMaterialState.SetOpaqueTag(material, clip);
                if (material.rawRenderQueue == -1 || material.rawRenderQueue == (int)RenderQueue.AlphaTest ||
                    material.rawRenderQueue == (int)RenderQueue.Geometry)
                    material.renderQueue = clip ? (int)RenderQueue.AlphaTest : -1;
            }

            material.globalIlluminationFlags = emission
                ? material.globalIlluminationFlags & ~MaterialGlobalIlluminationFlags.EmissiveIsBlack
                : material.globalIlluminationFlags | MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }
    }
}
