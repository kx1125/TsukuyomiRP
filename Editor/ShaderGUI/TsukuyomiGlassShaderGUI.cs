using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering.Editor.ShaderGUI
{
    public sealed class TsukuyomiGlassShaderGUI : UnityEditor.ShaderGUI
    {
        private static bool transmissionFoldout = true;
        private static bool refractionFoldout = true;
        private static bool matCapFoldout = true;
        private static bool lightingFoldout = true;
        private static bool advancedFoldout;

        private MaterialInspector ui;

        public override void OnGUI(MaterialEditor editor, MaterialProperty[] materialProperties)
        {
            ui = new MaterialInspector(editor, materialProperties);

            EditorGUI.BeginChangeCheck();
            DrawTransmission();
            DrawRefraction();
            DrawMatCap();
            DrawLighting();
            DrawAdvanced();

            if (EditorGUI.EndChangeCheck())
                MaterialInspector.ValidateTargets(editor, this);
        }

        private void DrawTransmission()
        {
            transmissionFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(transmissionFoldout, "Glass Surface");
            if (transmissionFoldout)
            {
                ui.BaseMap("Transmission");

                ui.Property("_Roughness", "Roughness");

                ui.NormalMap();
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawRefraction()
        {
            refractionFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(refractionFoldout, "Refraction");
            if (refractionFoldout)
            {
                MaterialProperty refraction = ui.Find("_RefractionEnabled");
                if (refraction != null)
                    ui.Editor.ShaderProperty(refraction, "Enable Refraction");

                bool disableRefractionSettings = refraction != null
                    && !refraction.hasMixedValue
                    && refraction.floatValue < 0.5f;
                using (new EditorGUI.DisabledScope(refraction != null && !refraction.hasMixedValue && !disableRefractionSettings))
                    ui.Property("_PreserveHighlights", "Independent Highlights");
                using (new EditorGUI.DisabledScope(disableRefractionSettings))
                {
                    ui.Property("_NoRefractionDepth", "No Depth Texture");
                    ui.Property("_IndexOfRefraction", "Index Of Refraction");
                    ui.Property("_Thickness", "Sphere Thickness (World Units)");
                    ui.Property("_Absorption", "Absorption");
                }
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawMatCap()
        {
            matCapFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(matCapFoldout, "MatCap");
            if (matCapFoldout)
            {
                MaterialProperty matCap = ui.Find("_MatCapMap");
                MaterialProperty intensity = ui.Find("_MatCapIntensity");
                if (matCap != null)
                    ui.Editor.TexturePropertySingleLine(new GUIContent("MatCap"), matCap, intensity);
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawLighting()
        {
            lightingFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(lightingFoldout, "Tsukuyomi Lighting");
            if (lightingFoldout)
            {
                ui.Property("_MicroShadowOpacity", "Micro Shadow Opacity");
                ui.Property("_IndirectSpecularIntensity", "Environment Reflection Intensity");
                ui.Property("_EnvironmentReflectionRange", "Environment Reflection Range");
                ui.Property("_EnvironmentReflectionSharpness", "Environment Reflection Sharpness");
                ui.Property("_HorizonOcclusionPower", "Horizon Occlusion Power");
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawAdvanced()
        {
            advancedFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(advancedFoldout, "Advanced Options");
            if (advancedFoldout)
            {
                ui.Property("_SpecularHighlights", "Specular Highlights");
                ui.Property("_EnvironmentReflections", "Environment Reflections");
                ui.Property("_ReceiveShadows", "Receive Shadows");
                ui.Popup("Render Face", "_Cull", new[] { "Both", "Front", "Back" });
                ui.Property("_QueueOffset", "Sorting Priority");
                ui.Property("_Fsr3ReactiveScale", "FSR3 Reactive Scale");
                ui.Property("_Fsr3CompositionScale", "FSR3 Composition Scale");
                ui.AdvancedFields();
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        public override void ValidateMaterial(Material material)
        {
            bool refractionEnabled = material.GetFloat("_RefractionEnabled") > 0.5f;
            LitMaterialState.SetLightingKeywords(material);
            bool highlights = !refractionEnabled && material.GetFloat("_PreserveHighlights") > 0.5f;
            CoreUtils.SetKeyword(material, "_REFRACTION_OFF", !refractionEnabled);
            CoreUtils.SetKeyword(material, "_GLASS_NO_DEPTH", refractionEnabled && material.GetFloat("_NoRefractionDepth") > 0.5f);
            CoreUtils.SetKeyword(material, "_GLASS_PRESERVE_HIGHLIGHTS", highlights);
            CoreUtils.SetKeyword(material, "_MATCAP_ON",
                material.GetTexture("_MatCapMap") != null && material.GetFloat("_MatCapIntensity") > 0.0f);

            material.SetOverrideTag("RenderType", "Transparent");
            material.SetFloat("_SrcBlend", refractionEnabled || highlights ? (float)BlendMode.One : (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", refractionEnabled ? (float)BlendMode.Zero : (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0.0f);
            material.renderQueue = (int)RenderQueue.Transparent + Mathf.Clamp((int)material.GetFloat("_QueueOffset"), -50, 50);

            LitMaterialState.SyncLegacyProperties(material);
        }

        public override void AssignNewShaderToMaterial(Material material, Shader oldShader, Shader newShader)
        {
            base.AssignNewShaderToMaterial(material, oldShader, newShader);
            ValidateMaterial(material);
        }
    }
}
