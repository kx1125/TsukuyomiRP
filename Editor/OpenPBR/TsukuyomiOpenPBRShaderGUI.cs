using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering.Editor
{
    public sealed class TsukuyomiOpenPBRShaderGUI : UnityEditor.ShaderGUI
    {
        public override void ValidateMaterial(Material material)
        {
            CoreUtils.SetKeyword(material, "_NORMALMAP", material.GetTexture("_BumpMap") != null);
            bool clip = material.GetFloat("_AlphaClip") > 0.5f;
            bool transparent = material.GetFloat("_Surface") > 0.5f;
            CoreUtils.SetKeyword(material, "_ALPHATEST_ON", clip);
            CoreUtils.SetKeyword(material, "_SURFACE_TYPE_TRANSPARENT", transparent);
            CoreUtils.SetKeyword(material, "_SCREENSPACEREFLECTIONS_OFF", material.GetFloat("_ScreenSpaceReflections") < 0.5f);
            CoreUtils.SetKeyword(material, "_RECEIVE_SHADOWS_OFF", material.GetFloat("_ReceiveShadows") < 0.5f);
            CoreUtils.SetKeyword(material, "_SPECULARHIGHLIGHTS_OFF", material.GetFloat("_SpecularHighlights") < 0.5f);
            CoreUtils.SetKeyword(material, "_ENVIRONMENTREFLECTIONS_OFF", material.GetFloat("_EnvironmentReflections") < 0.5f);
            material.SetFloat("_AlphaToMask", clip && !transparent ? 1f : 0f);
            if (!transparent)
            {
                material.SetOverrideTag("RenderType", clip ? "TransparentCutout" : "Opaque");
                if (material.rawRenderQueue == -1 || material.rawRenderQueue == (int)RenderQueue.AlphaTest ||
                    material.rawRenderQueue == (int)RenderQueue.Geometry)
                    material.renderQueue = clip ? (int)RenderQueue.AlphaTest : -1;
            }

            Color emission = material.GetColor("_EmissionColor");
            CoreUtils.SetKeyword(material, "_EMISSION", emission.maxColorComponent > 0);
            material.globalIlluminationFlags = emission.maxColorComponent > 0
                ? material.globalIlluminationFlags & ~MaterialGlobalIlluminationFlags.EmissiveIsBlack
                : material.globalIlluminationFlags | MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }
    }
}
