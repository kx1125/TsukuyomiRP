using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using Tsukuyomi.Rendering.CharacterNPR;

namespace Tsukuyomi.Rendering.Editor.ShaderGUI
{
    public sealed class CharacterNPRGUI : UnityEditor.ShaderGUI
    {
        private Material source;
        private static void ApplyStyle(Material destination, Material preset)
        {
            // Copy the numeric settings only. Preserve every destination texture and its UV transform.
            var shader = destination.shader;
            for (int i = 0; i < shader.GetPropertyCount(); i++)
            {
                string property = shader.GetPropertyName(i);
                switch (shader.GetPropertyType(i))
                {
                    case ShaderPropertyType.Color:
                        destination.SetColor(property, preset.GetColor(property));
                        break;
                    case ShaderPropertyType.Vector:
                        destination.SetVector(property, preset.GetVector(property));
                        break;
                    case ShaderPropertyType.Float:
                    case ShaderPropertyType.Range:
                        destination.SetFloat(property, preset.GetFloat(property));
                        break;
                }
            }
            CharacterSurface.Apply(destination);
            EditorUtility.SetDirty(destination);
        }
        public override void ValidateMaterial(Material m) => CharacterSurface.Apply(m);
        public override void OnGUI(MaterialEditor editor, MaterialProperty[] properties)
        {
            int index = 0;
            void Group(string title, params string[] keys)
            {
                string id = "Tsukuyomi/CharacterNPR/" + title;
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    bool open = SessionState.GetBool(id, index < 2);
                    bool next = EditorGUILayout.Foldout(open, title, true, EditorStyles.foldoutHeader);
                    if (open != next)
                        SessionState.SetBool(id, next);
                    ++index;
                    if (!next)
                        return;
                    EditorGUI.indentLevel++;
                    foreach (var key in keys)
                    {
                        var prop = FindProperty(key, properties);
                        if (prop.propertyType == UnityEngine.Rendering.ShaderPropertyType.Texture)
                        {
                            editor.TexturePropertySingleLine(new GUIContent(prop.displayName), prop);
                            if (key == "_BaseMap")
                                editor.TextureScaleOffsetProperty(prop);
                        }
                        else
                            editor.ShaderProperty(prop, prop.displayName);
                    }
                    EditorGUI.indentLevel--;
                }
            }
            EditorGUILayout.LabelField("Character NPR", EditorStyles.boldLabel);
            source = (Material)EditorGUILayout.ObjectField("Source Material", source, typeof(Material), false);
            using (new EditorGUI.DisabledScope(!source || source.shader != ((Material)editor.target).shader))
            {
                if (GUILayout.Button("Copy Settings and Keep Textures"))
                {
                    Undo.RecordObjects(editor.targets, "Apply character material parameters");
                    foreach (var item in editor.targets)
                        ApplyStyle((Material)item, source);
                    editor.PropertiesChanged();
                }
            }
            if (source && source.shader != ((Material)editor.target).shader)
                EditorGUILayout.HelpBox("Select another material that uses CharacterNPR.", MessageType.Info);
            EditorGUI.BeginChangeCheck();
            Group("Surface and Albedo", "_Surface", "_Cull", "_BaseMap", "_BaseColor", "_Gain", "_Cutoff", "_Opacity",
                  "_OpacityChannel", "_TintOnly", "_Unlit", "_SortingOffset");
            Group("Lighting and Bands", "_ShadowColor", "_ShadowFloor", "_ShadowSaturation", "_BandCenter",
                  "_BandWidth", "_SunGain", "_DiffuseShape", "_Receive", "_Ambient", "_Fill", "_Additional",
                  "_DiffuseRamp", "_RampWeight", "_RampRow", "_RampAlpha");
            Group("Normals and Packed Channels", "_NormalMap", "_NormalLayout", "_NormalScale", "_SpecNormalScale",
                  "_FlipGreen", "_MaskMap", "_MaskWeight", "_MetalChannel", "_SpecChannel", "_AOChannel",
                  "_GlossChannel", "_InvertGloss", "_Occlusion", "_MaskReflectance");
            Group("Specular and Metallic", "_Metallic", "_Smoothness", "_Specular", "_SpecColor", "_BroadPower",
                  "_NarrowPower", "_SpecRamp", "_SpecRampWeight", "_Matcap", "_MatcapGain", "_MatcapTint",
                  "_MatcapMetal", "_MatcapScale");
            Group("Face Shading", "_FaceWeight", "_FaceSDF", "_FaceMask", "_FaceMaskWeight", "_SDFChannels",
                  "_InvertSDF", "_MirrorSDF", "_SDFFeather", "_SDFBias", "_FaceFill", "_FaceSculpt", "_FaceForward",
                  "_FaceRight", "_FaceHighlight", "_FaceHighlightGain", "_HighlightShift");
            Group("Eyes and Parallax", "_Parallax", "_EyeCenter", "_EyeRatio", "_EyeRadius", "_EyeReflection",
                  "_EyeGlow", "_EyeMaskChannel");
            Group("Hair and Fabric", "_Anisotropy", "_FiberAngle", "_StrokeMap", "_StrokeChannel", "_StrokeST",
                  "_StrokeStrength", "_StrandShade", "_StrandChroma", "_LobeShift", "_LobePower", "_SecondShift",
                  "_SecondPower", "_SecondGain", "_SecondColor", "_FiberEdge", "_FabricLuster", "_FabricPower",
                  "_FabricFresnel");
            Group("Emission and Rim", "_EmissionMap", "_EmissionColor", "_EmissionPower", "_UsePackedEmission",
                  "_EmissionChannel", "_RimPower", "_RimGain", "_RimColor", "_RimLit");
            Group("Outline", "_Outline", "_OutlineColor", "_OutlineMix", "_OutlineDepth");
            if (FindProperty("_Outline", properties).floatValue > 0)
                EditorGUILayout.HelpBox(
                    "Opaque and cutout outlines require ObjectOutlinePass in the active Tsukuyomi pipeline profile.",
                    MessageType.Info);
            if (EditorGUI.EndChangeCheck())
            {
                foreach (Object item in editor.targets)
                {
                    var material = (Material)item;
                    CharacterSurface.Apply(material);
                    EditorUtility.SetDirty(material);
                }
            }
            EditorGUILayout.Space(4);
            editor.EnableInstancingField();
            editor.DoubleSidedGIField();
            EditorGUILayout.HelpBox(
                "Import packed normals and masks as linear textures. For animated faces, use Character Head Axes to follow the head transform.",
                MessageType.None);
        }
    }
}
