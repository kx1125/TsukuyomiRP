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
            if (!EditorGUI.EndChangeCheck()) return;
            foreach (Material material in editor.targets)
                ValidateMaterial(material);
        }

        public override void ValidateMaterial(Material material)
        {
            TsukuyomiPBRShaderGUI.SetupKeywords(material);
            MaterialEditor.FixupEmissiveFlag(material);
            if (material.GetFloat("_Surface") > 0.5f) return;
            bool clip = material.GetFloat("_AlphaClip") > 0.5f;
            material.SetOverrideTag("RenderType", clip ? "TransparentCutout" : "Opaque");
            int offset = Mathf.Clamp(Mathf.RoundToInt(material.GetFloat("_QueueOffset")), -50, 50);
            int queue = (int)(clip ? RenderQueue.AlphaTest : RenderQueue.Geometry) + offset;
            // Respect explicitly sorted queues outside the managed opaque ranges.
            int current = material.renderQueue;
            if (current != queue && (Mathf.Abs(current - (int)RenderQueue.Geometry) <= 50
                || Mathf.Abs(current - (int)RenderQueue.AlphaTest) <= 50))
                material.renderQueue = queue;
            if (material.HasProperty("_SpecularRemap"))
                CoreUtils.SetKeyword(material, "SPECULAR_REMAP", material.GetFloat("_SpecularRemap") > 0.5f);
        }
    }
}
