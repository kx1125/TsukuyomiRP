using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering.Editor.ShaderGUI
{
    // Only shared property-to-keyword mappings belong here. Each inspector
    // retains its own blending, queue ownership and emission GI policy.
    internal static class LitMaterialState
    {
        internal static float GetFloat(Material material, string name)
            => material.HasProperty(name) ? material.GetFloat(name) : 0f;

        internal static void SetFloat(Material material, string name, float value)
        {
            if (material.HasProperty(name))
                material.SetFloat(name, value);
        }

        internal static bool IsClipped(Material material) => GetFloat(material, "_AlphaClip") > 0.5f;
        internal static bool IsTransparent(Material material) => GetFloat(material, "_Surface") > 0.5f;
        internal static bool HasEmission(Material material)
            => material.HasProperty("_EmissionColor") && material.GetColor("_EmissionColor").maxColorComponent > 0f;

        internal static void SetOpaqueTag(Material material, bool clip)
            => material.SetOverrideTag("RenderType", clip ? "TransparentCutout" : "Opaque");

        internal static void SetSurfaceKeywords(Material material, bool transparent, bool clip)
        {
            CoreUtils.SetKeyword(material, "_SURFACE_TYPE_TRANSPARENT", transparent);
            SetFloat(material, "_AlphaToMask", clip && !transparent ? 1f : 0f);
        }

        // Fractional legacy values are intentional. OpenPBR treats < 0.5 as
        // off, while PBR, Glass and stylized materials only disable at zero.
        private static bool IsOff(Material material, string property, bool useThreshold)
        {
            if (!material.HasProperty(property))
                return false;
            float value = material.GetFloat(property);
            return useThreshold ? value < 0.5f : value == 0f;
        }

        internal static void SetLightingKeywords(Material material, bool useThreshold = false)
        {
            CoreUtils.SetKeyword(material, "_NORMALMAP",
                material.HasProperty("_BumpMap") && material.GetTexture("_BumpMap") != null);
            CoreUtils.SetKeyword(material, "_SPECULARHIGHLIGHTS_OFF", IsOff(material, "_SpecularHighlights", useThreshold));
            CoreUtils.SetKeyword(material, "_ENVIRONMENTREFLECTIONS_OFF", IsOff(material, "_EnvironmentReflections", useThreshold));
            CoreUtils.SetKeyword(material, "_RECEIVE_SHADOWS_OFF", IsOff(material, "_ReceiveShadows", useThreshold));
        }

        internal static bool SetRMOEKeywords(Material material, bool useThreshold = false)
        {
            SetLightingKeywords(material, useThreshold);
            CoreUtils.SetKeyword(material, "_ALPHATEST_ON", IsClipped(material));
            CoreUtils.SetKeyword(material, "_SCREENSPACEREFLECTIONS_OFF", IsOff(material, "_ScreenSpaceReflections", useThreshold));
            bool emission = HasEmission(material);
            CoreUtils.SetKeyword(material, "_EMISSION", emission);
            return emission;
        }

        internal static void SyncLegacyProperties(Material material)
        {
            if (material.HasProperty("_MainTex") && material.HasProperty("_BaseMap"))
            {
                material.SetTexture("_MainTex", material.GetTexture("_BaseMap"));
                material.SetTextureScale("_MainTex", material.GetTextureScale("_BaseMap"));
                material.SetTextureOffset("_MainTex", material.GetTextureOffset("_BaseMap"));
            }

            if (material.HasProperty("_Color") && material.HasProperty("_BaseColor"))
                material.SetColor("_Color", material.GetColor("_BaseColor"));
        }
    }
}
