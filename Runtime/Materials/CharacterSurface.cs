using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering.CharacterNPR
{
    // Keep these values in sync with the ShaderLab _Surface enum.
    public enum SurfaceMode { Opaque = 0, Cutout = 1, Alpha = 2, Multiply = 3, Additive = 4 }

    public static class CharacterSurface
    {
        public const string ShaderName = "TsukuyomiRP/Lit/Character/CharacterNPR";

        /// <summary>Synchronize blend, pass and queue state after editing _Surface or _SortingOffset.</summary>
        public static void Apply(Material material)
        {
            if (!material || !material.shader || material.shader.name != ShaderName)
                return;

            var mode = (SurfaceMode)Mathf.RoundToInt(material.GetFloat("_Surface"));
            bool cutout = mode == SurfaceMode.Cutout;
            bool transparent = mode is SurfaceMode.Alpha or SurfaceMode.Multiply or SurfaceMode.Additive;
            var src = BlendMode.One;
            var dst = BlendMode.Zero;
            switch (mode)
            {
                case SurfaceMode.Alpha:
                    src = BlendMode.SrcAlpha;
                    dst = BlendMode.OneMinusSrcAlpha;
                    break;
                case SurfaceMode.Multiply:
                    src = BlendMode.DstColor;
                    break;
                case SurfaceMode.Additive:
                    src = BlendMode.SrcAlpha;
                    dst = BlendMode.One;
                    break;
            }

            material.SetFloat("_SrcBlend", (int)src);
            material.SetFloat("_DstBlend", (int)dst);
            // Multiplication and additive light change RGB without covering the background.
            bool preserveAlpha = mode is SurfaceMode.Multiply or SurfaceMode.Additive;
            material.SetFloat("_SrcBlendAlpha", (int)(preserveAlpha ? BlendMode.Zero : BlendMode.One));
            material.SetFloat("_DstBlendAlpha", (int)(preserveAlpha ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_ZWrite", transparent ? 0 : 1);
            var queue = transparent ? RenderQueue.Transparent : cutout ? RenderQueue.AlphaTest : RenderQueue.Geometry;
            var offset = Mathf.Clamp(Mathf.RoundToInt(material.GetFloat("_SortingOffset")), -50, 50);
            material.renderQueue = (int)queue + offset;
            material.SetOverrideTag("RenderType", transparent ? "Transparent" : cutout ? "TransparentCutout" : "Opaque");
            material.SetShaderPassEnabled("ObjectOutline", !transparent);
            material.SetShaderPassEnabled("ShadowCaster", !transparent);
            material.SetShaderPassEnabled("DepthOnly", !transparent);
            material.SetShaderPassEnabled("DepthNormalsOnly", !transparent);
        }
    }
}
