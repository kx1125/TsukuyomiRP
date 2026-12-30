using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering
{
    public enum CharacterPart { Basic = 0, Face = 1, Eye, Hair, Skin, Cloth, Metal, Detail }
}

namespace Tsukuyomi.Rendering.CharacterNPR
{
    // Keep these values in sync with the ShaderLab _Surface enum.
    public enum SurfaceMode { Opaque = 0, Cutout = 1, Alpha = 2, Multiply = 3, Additive = 4 }

    // Shading is independent of the part used for depth, masks and compositing.
    public enum CharacterLightingView { Lit, SceneShadow, CharacterShadow, Occlusion, DirectCharacter, Parts }
    public enum CharacterShadingModel { Standard = 0, Face = 1, Hair = 2 }

    public static class CharacterSurface
    {
        public const string ShaderName = "TsukuyomiRP/Lit/Character/CharacterNPR";

        // Material-owned local keywords. The renderer owns the global light-loop selection.
        public const string FaceKeyword = "_NPR_FACE";
        public const string HairKeyword = "_NPR_HAIR";
        public const string PrecomputedVelocityKeyword = "_ADD_PRECOMPUTED_VELOCITY";

        static CharacterPart Part(Material material) =>
            (CharacterPart)Mathf.RoundToInt(material.GetFloat("_CharacterPart"));

        public static bool IsLayered(Material material) =>
            material && material.shader && material.shader.name == ShaderName && Part(material) != CharacterPart.Basic;

        /// <summary>Synchronize blend, pass and queue state after editing the surface, shading model, part or sorting offset.</summary>
        public static void Apply(Material material)
        {
            if (!material || !material.shader || material.shader.name != ShaderName) return;
            var model = (CharacterShadingModel)Mathf.RoundToInt(material.GetFloat("_ShadingModel"));
            SetKeyword(FaceKeyword, model == CharacterShadingModel.Face);
            SetKeyword(HairKeyword, model == CharacterShadingModel.Hair);
            SetKeyword(PrecomputedVelocityKeyword, material.GetFloat("_AddPrecomputedVelocity") > .5f);

            var part = Part(material);
            bool layered = part != CharacterPart.Basic;
            bool eye = part == CharacterPart.Eye, hair = part == CharacterPart.Hair;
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

            SetFloat("_SrcBlend", (int)src);
            SetFloat("_DstBlend", (int)dst);
            // Multiplication and additive light change RGB without covering the background.
            bool preserveAlpha = mode is SurfaceMode.Multiply or SurfaceMode.Additive;
            SetFloat("_SrcBlendAlpha", (int)(preserveAlpha ? BlendMode.Zero : BlendMode.One));
            SetFloat("_DstBlendAlpha", (int)(preserveAlpha ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            SetFloat("_ZWrite", transparent ? 0 : 1);
            // Layered cutouts participate in the same depth ordering as opaque parts.
            var queue = transparent ? RenderQueue.Transparent :
                cutout && !layered ? RenderQueue.AlphaTest : RenderQueue.Geometry;
            var offset = Mathf.Clamp(Mathf.RoundToInt(material.GetFloat("_SortingOffset")), -50, 50);
            if (!transparent && layered)
                offset += eye ? -1 : hair ? 1 : 0;
            if (material.renderQueue != (int)queue + offset)
                material.renderQueue = (int)queue + offset;
            string renderType = transparent ? "Transparent" : cutout ? "TransparentCutout" : "Opaque";
            if (material.GetTag("RenderType", false) != renderType)
                material.SetOverrideTag("RenderType", renderType);

            // Leave per-pass stencil and fringe blend settings under material control.
            SetFloat("_DepthColorMask", layered ? 0 : (int)ColorWriteMask.Red);
            SetPass("ObjectOutline", !transparent && (!layered || material.GetFloat("_Outline") > 0));
            SetPass("ShadowCaster", !transparent && !eye);
            SetPass("DepthOnly", !transparent);
            SetPass("MotionVectors", material.GetFloat("_WriteMotionVectors") > .5f);
            SetPass("DepthNormalsOnly", !transparent);
            SetPass("TsukuyomiHairShadow", hair && !transparent);
            SetPass("TsukuyomiCharacterFringe", hair && !transparent);

            // Validation also runs on import. Do not serialize unchanged shader defaults.
            void SetFloat(string name, int value)
            {
                if (material.GetFloat(name) != value)
                    material.SetFloat(name, value);
            }

            void SetKeyword(string name, bool enabled)
            {
                if (material.IsKeywordEnabled(name) != enabled)
                    CoreUtils.SetKeyword(material, name, enabled);
            }

            void SetPass(string name, bool enabled)
            {
                if (material.GetShaderPassEnabled(name) != enabled)
                    material.SetShaderPassEnabled(name, enabled);
            }
        }
    }
}
