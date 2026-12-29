using static Tsukuyomi.Rendering.Editor.ShaderGUI.LitMaterialState;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering.Editor.ShaderGUI
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class TsukuyomiPBRShaderGUI : UnityEditor.ShaderGUI
    {
        private static bool surfaceOptionsFoldout = true;
        private static bool surfaceInputsFoldout = true;
        private static bool lightingFoldout = true;
        private static bool advancedFoldout;

        private MaterialInspector ui;

        public override void OnGUI(MaterialEditor editor, MaterialProperty[] materialProperties)
        {
            ui = new MaterialInspector(editor, materialProperties);

            EditorGUI.BeginChangeCheck();
            DrawSurfaceOptions();
            DrawSurfaceInputs();
            DrawTsukuyomiLighting();
            DrawAdvancedOptions();

            if (EditorGUI.EndChangeCheck())
                MaterialInspector.ValidateTargets(editor, this);
        }

        private void DrawSurfaceOptions()
        {
            surfaceOptionsFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(surfaceOptionsFoldout, "Surface Options");
            if (surfaceOptionsFoldout)
            {
                MaterialProperty surface = ui.Popup("Surface Type", "_Surface", new[] { "Opaque", "Transparent" });
                if (surface != null && surface.floatValue > 0.5f)
                {
                    ui.Popup("Blending Mode", "_Blend", new[] { "Alpha", "Premultiply", "Additive", "Multiply" });
                    ui.Property("_Fsr3ReactiveScale", "FSR3 Reactive Scale");
                    ui.Property("_Fsr3CompositionScale", "FSR3 Composition Scale");
                }

                ui.Popup("Render Face", "_Cull", new[] { "Both", "Front", "Back" });
                ui.Property("_AlphaClip", "Alpha Clipping");

                MaterialProperty alphaClip = ui.Find("_AlphaClip");
                if (alphaClip != null && alphaClip.floatValue > 0.5f)
                {
                    EditorGUI.indentLevel++;
                    ui.Property("_Cutoff", "Threshold");
                    EditorGUI.indentLevel--;
                }

                ui.Property("_ReceiveShadows", "Receive Shadows");
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawSurfaceInputs()
        {
            surfaceInputsFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(surfaceInputsFoldout, "Surface Inputs");
            if (surfaceInputsFoldout)
            {
                ui.BaseMap("Base Map");

                MaterialProperty rmoe = ui.Find("_RMOE");
                if (rmoe != null)
                {
                    ui.Editor.TexturePropertySingleLine(
                        new GUIContent("RMOE Map", "R: Roughness, G: Metallic, B: Ambient Occlusion, A: Emission Mask"),
                        rmoe);
                }

                ui.Property("_Roughness", "Roughness");
                ui.Property("_Metallic", "Metallic");
                ui.Property("_OcclusionStrength", "Occlusion Strength");

                ui.NormalMap();

                MaterialProperty emissionColor = ui.Find("_EmissionColor");
                if (emissionColor != null)
                {
                    ui.Editor.ShaderProperty(emissionColor,
                        new GUIContent("Emission", "Emission Color multiplied by the alpha channel of the RMOE map."));
                    ui.Editor.LightmapEmissionProperty();
                }
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawTsukuyomiLighting()
        {
            lightingFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(lightingFoldout, "Tsukuyomi Lighting");
            if (lightingFoldout)
            {
                ui.Property("_MicroShadowOpacity", "Micro Shadow Opacity");
                ui.Property("_RoughDiffuseStrength", "Rough Diffuse Strength");
                ui.Property("_IndirectDiffuseIntensity", "Indirect Diffuse Intensity");
                ui.Property("_IndirectSpecularIntensity", "Indirect Specular Intensity");
                ui.Property("_IndirectSpecularFGDStrength", "Indirect Specular FGD Strength");
                ui.Property("_HorizonOcclusionPower", "Horizon Occlusion Power");
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawAdvancedOptions()
        {
            advancedFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(advancedFoldout, "Advanced Options");
            if (advancedFoldout)
            {
                ui.Property("_SpecularHighlights", "Specular Highlights");
                ui.Property("_EnvironmentReflections", "Environment Reflections");
                ui.Property("_ScreenSpaceReflections", "Screen Space Reflections");
                ui.Property("_QueueOffset", "Sorting Priority");
                ui.AdvancedFields();
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        public override void ValidateMaterial(Material material)
        {
            MaterialEditor.FixupEmissiveFlag(material);
            SetRMOEKeywords(material);
            SyncLegacyProperties(material);
            SetupSurface(material);
        }

        public override void AssignNewShaderToMaterial(Material material, Shader oldShader, Shader newShader)
        {
            base.AssignNewShaderToMaterial(material, oldShader, newShader);

            if (HasEmission(material))
            {
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmission;
            }

            ValidateMaterial(material);
        }

        private static void SetupSurface(Material material)
        {
            bool alphaClip = IsClipped(material);
            bool transparent = IsTransparent(material);
            int queueOffset = Mathf.Clamp((int)GetFloat(material, "_QueueOffset"), -50, 50);

            SetSurfaceKeywords(material, transparent, alphaClip);

            if (transparent)
            {
                material.SetOverrideTag("RenderType", "Transparent");
                material.renderQueue = (int)RenderQueue.Transparent + queueOffset;
                SetFloat(material, "_ZWrite", 0.0f);
                SetupTransparentBlend(material);
            }
            else
            {
                SetOpaqueTag(material, alphaClip);
                material.renderQueue = (alphaClip ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry) + queueOffset;
                SetBlend(material, BlendMode.One, BlendMode.Zero, BlendMode.One, BlendMode.Zero);
                SetFloat(material, "_ZWrite", 1.0f);
                CoreUtils.SetKeyword(material, "_ALPHAPREMULTIPLY_ON", false);
                CoreUtils.SetKeyword(material, "_ALPHAMODULATE_ON", false);
            }
        }

        private static void SetupTransparentBlend(Material material)
        {
            int blendMode = Mathf.RoundToInt(GetFloat(material, "_Blend"));
            CoreUtils.SetKeyword(material, "_ALPHAPREMULTIPLY_ON", blendMode == 1);
            CoreUtils.SetKeyword(material, "_ALPHAMODULATE_ON", blendMode == 3);

            switch (blendMode)
            {
                case 1:
                    SetBlend(material, BlendMode.One, BlendMode.OneMinusSrcAlpha, BlendMode.One, BlendMode.OneMinusSrcAlpha);
                    break;
                case 2:
                    SetBlend(material, BlendMode.SrcAlpha, BlendMode.One, BlendMode.One, BlendMode.One);
                    break;
                case 3:
                    SetBlend(material, BlendMode.DstColor, BlendMode.Zero, BlendMode.Zero, BlendMode.One);
                    break;
                default:
                    SetBlend(material, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, BlendMode.One, BlendMode.OneMinusSrcAlpha);
                    break;
            }
        }

        private static void SetBlend(Material material, BlendMode src, BlendMode dst, BlendMode srcAlpha, BlendMode dstAlpha)
        {
            SetFloat(material, "_SrcBlend", (float)src);
            SetFloat(material, "_DstBlend", (float)dst);
            SetFloat(material, "_SrcBlendAlpha", (float)srcAlpha);
            SetFloat(material, "_DstBlendAlpha", (float)dstAlpha);
        }
    }
}
