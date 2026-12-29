using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering.Editor.ShaderGUI
{
    // Keep the default property drawers: the Toon colour bands, rim and outline
    // controls and the character's opaque-only UI are different from Lit/PBR.
    public sealed class TsukuyomiStylizedShaderGUI : UnityEditor.ShaderGUI
    {
        public override void OnGUI(MaterialEditor editor, MaterialProperty[] properties)
        {
            EditorGUI.BeginChangeCheck();
            base.OnGUI(editor, properties);
            if (!EditorGUI.EndChangeCheck())
                return;

            MaterialInspector.ValidateTargets(editor, this);
        }

        public override void ValidateMaterial(Material material)
        {
            LitMaterialState.SetRMOEKeywords(material);
            LitMaterialState.SyncLegacyProperties(material);
            MaterialEditor.FixupEmissiveFlag(material);

            bool environment = material.HasProperty("_UseBurleyDiffuse");
            if (environment)
                CoreUtils.SetKeyword(material, "_DISNEY_DIFFUSE_BURLEY", material.GetFloat("_UseBurleyDiffuse") > 0.5f);
            if (material.HasProperty("_SpecularRemap"))
                CoreUtils.SetKeyword(material, "SPECULAR_REMAP", material.GetFloat("_SpecularRemap") > 0.5f);

            int offset = Mathf.Clamp(Mathf.RoundToInt(material.GetFloat("_QueueOffset")), -50, 50);
            int current = material.renderQueue;
            if (LitMaterialState.IsTransparent(material))
            {
                // Leave explicit sorting and the authored transparent blend state intact.
                int transparent = (int)RenderQueue.Transparent;
                if (environment && Mathf.Abs(current - transparent) <= 50 && current != transparent + offset)
                    material.renderQueue = transparent + offset;

                return;
            }

            bool clip = LitMaterialState.IsClipped(material);
            LitMaterialState.SetOpaqueTag(material, clip);
            int queue = (int)(clip ? RenderQueue.AlphaTest : RenderQueue.Geometry) + offset;
            // Respect explicitly sorted queues outside the managed opaque ranges.
            if (current != queue && (Mathf.Abs(current - (int)RenderQueue.Geometry) <= 50
                || Mathf.Abs(current - (int)RenderQueue.AlphaTest) <= 50))
                material.renderQueue = queue;
        }
    }
}
