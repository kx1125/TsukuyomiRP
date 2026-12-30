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
        // Edit the existing stencil state directly. Revalidation must not overwrite
        // hand-authored masks, including projects using separate bits per actor.
        static void DrawHairReceiver(MaterialEditor editor)
        {
            bool? first = null;
            bool mixed = false;
            foreach (Material m in editor.targets)
            {
                if (m.GetFloat("_Surface") >= (int)SurfaceMode.Alpha)
                {
                    EditorGUILayout.HelpBox("Only opaque and cutout surfaces write the depth prepass.", MessageType.Info);
                    return;
                }
                int bit = m.GetInt("_HairStencilBit");
                if (bit <= 0 || bit > 255 || (bit & (bit - 1)) != 0)
                {
                    EditorGUILayout.HelpBox("Use a single reserved receiver bit on the caster and its receivers.", MessageType.Warning);
                    return;
                }
                if (m.GetInt("_DepthPass") != (int)StencilOp.Replace)
                {
                    EditorGUILayout.HelpBox("Set Depth and Normals Pass Operation to Replace to configure hair shadow reception.", MessageType.Info);
                    return;
                }
                bool receive = (m.GetInt("_DepthRef") & m.GetInt("_DepthWriteMask") & bit) != 0;
                first ??= receive;
                mixed |= receive != first.Value;
            }

            bool previous = EditorGUI.showMixedValue;
            EditorGUI.showMixedValue = mixed;
            EditorGUI.BeginChangeCheck();
            bool enabled = EditorGUILayout.Toggle("Receive Hair Shadow", first ?? false);
            EditorGUI.showMixedValue = previous;
            if (EditorGUI.EndChangeCheck())
            {
                editor.RegisterPropertyChangeUndo("Receive Hair Shadow");
                foreach (Material m in editor.targets)
                {
                    int bit = m.GetInt("_HairStencilBit");
                    int reference = m.GetInt("_DepthRef");
                    m.SetInt("_DepthRef", enabled ? reference | bit : reference & ~bit);
                    m.SetInt("_DepthWriteMask", m.GetInt("_DepthWriteMask") | bit);
                }
            }
            EditorGUILayout.HelpBox("Reception is on or off. Reserve the bit in the depth write mask of all opaque parts. " +
                "Characters sharing the bit can cast hair shadows on each other.", MessageType.Info);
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
                        if (key == null) continue;
                        var prop = FindProperty(key, properties);
                        if (prop.propertyType == UnityEngine.Rendering.ShaderPropertyType.Texture)
                        {
                            editor.TexturePropertySingleLine(new GUIContent(prop.displayName), prop);
                            if (key == "_BaseMap" || key == "_LineMap")
                                editor.TextureScaleOffsetProperty(prop);
                        }
                        else
                            editor.ShaderProperty(prop, prop.displayName);
                        if (key == "_HairStencilBit") DrawHairReceiver(editor);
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
            var model = FindProperty("_ShadingModel", properties);
            editor.ShaderProperty(model, model.displayName);
            bool standard = model.hasMixedValue || model.floatValue == (int)CharacterShadingModel.Standard;
            bool face = model.hasMixedValue || model.floatValue == (int)CharacterShadingModel.Face;
            bool hair = model.hasMixedValue || model.floatValue == (int)CharacterShadingModel.Hair;
            if (hair)
                Group("Model Inputs", "_HairPeakScale", "_HairBaseTintColor", "_HairAddTintColor");
            var part = FindProperty("_CharacterPart", properties);
            editor.ShaderProperty(part, part.displayName);
            bool showLayers = part.hasMixedValue || part.floatValue >= 0.5f;
            if (showLayers || face)
                Group("Palette", "_PaletteLut", "_PaletteStrength");
            if (showLayers)
            {
                Group("Screen Space Rim", "_LayerRimTint", "_ScreenRimStrength", "_ScreenRimWidth",
                    "_ScreenRimDepth", "_ScreenRimSoftness", "_ScreenRimLight", "_ScreenRimFade");
                Group("Hair Projection", "_HairShadowMask", "_HairShadowColor", "_HairShadowStrength",
                    "_HairShadowLength", "_HairShadowVertical", "_HairShadowDepth", "_HairStencilBit");
                Group("Pipeline Lighting", "_ObjectShadowMode", "_ObjectShadowStrength", "_ScreenAOStrength",
                    "_LayerShadowTint", "_LightingView");
            }
            if (face)
            {
                EditorGUILayout.HelpBox("Set Face SDF Weight and Regular Shading in Green Channel to 1 for a " +
                    "packed RG distance field, B normal and A light mask. The palette affects shadows only.", MessageType.Info);
                Group("Face Model", "_FaceWeight", "_FaceSDF", "_FaceMask", "_FaceMaskWeight", "_InvertSDF",
                    "_MirrorSDF", "_SDFBias", "_FaceForward", "_FaceRight", "_FaceHighlight", "_FaceHighlightGain",
                    "_HighlightShift", "_SDFRimColor", "_FaceRimOffScale", "_SkinRimOffScale");
                Group("Expression", "_EmotionMap", "_EmotionIndex", "_EmotionBlend");
            }
            if (hair)
            {
                Group("Hair Model", "_MaskMap", "_Occlusion", "_AnisotropyDirX", "_AnisotropyEdgeFade",
                    "_StrandChroma", "_StrokeMap", "_StrokeChannel", "_StrokeST", "_StrokeStrength",
                    "_LobeShift", "_LobePower", "_SecondShift", "_SecondPower", "_SecondGain", "_SecondColor");
                Group("Hair Lines", "_LineIntensity", "_UseLineMap", "_LineMap", "_LineAmount",
                    "_LineValue", "_LineRange", "_LineSaturation");
                EditorGUILayout.HelpBox("Use linear RG / BA normals and an RGBA strand control map " +
                    "(axis, primary highlight, occlusion, secondary highlight).", MessageType.Info);
            }
            Group("Lighting and Bands", "_ShadowColor", "_ShadowFloor", "_ShadowSaturation", "_BandCenter",
                  "_BandWidth", "_SunGain", "_Receive", "_Ambient", "_Fill", "_Additional");
            Group("Diffuse Ramp", standard || hair ? "_DiffuseShape" : null, face || hair ? "_DiffuseOffset" : null,
                "_DiffuseRamp", "_RampWeight", "_RampRow", "_RampAlpha");
            if (standard)
            {
                Group("Normals and Packed Channels", "_NormalMap", "_NormalLayout", "_NormalScale", "_SpecNormalScale",
                      "_FlipGreen", "_MaskMap", "_MaskWeight", "_MetalChannel", "_SpecChannel", "_AOChannel",
                      "_GlossChannel", "_InvertGloss", "_Occlusion", "_MaskReflectance");
                Group("Specular and Metallic", "_Metallic", "_Smoothness", "_Specular", "_SpecColor", "_BroadPower",
                      "_NarrowPower", "_SpecRamp", "_SpecRampWeight", "_Matcap", "_MatcapGain", "_MatcapTint",
                      "_MatcapMetal", "_MatcapScale");
                Group("Face Shading", "_FaceWeight", "_FaceSDF", "_FaceMask", "_FaceMaskWeight", "_SDFChannels",
                      "_InvertSDF", "_MirrorSDF", "_SDFFeather", "_SDFBias", "_FaceFill", "_FaceSculpt", "_FaceForward",
                      "_FaceRight", "_FaceHighlight", "_FaceHighlightGain", "_HighlightShift");
                Group("Hair and Fabric", "_Anisotropy", "_FiberAngle", "_StrokeMap", "_StrokeChannel", "_StrokeST",
                      "_StrokeStrength", "_StrandShade", "_StrandChroma", "_LobeShift", "_LobePower", "_SecondShift",
                      "_SecondPower", "_SecondGain", "_SecondColor", "_FiberEdge", "_FabricLuster", "_FabricPower",
                      "_FabricFresnel");
            }
            else
            {
                Group("Normals", "_NormalMap", "_NormalLayout", "_NormalScale", "_SpecNormalScale", "_FlipGreen");
                if (face) Group("Skin Specular", "_Metallic", "_Smoothness", "_Specular");
                if (hair) Group("Hair Specular", "_Specular", "_SpecColor", "_SpecRamp", "_SpecRampWeight");
                Group("MatCap", "_Matcap", "_MatcapGain", "_MatcapTint", "_MatcapMetal", "_MatcapScale");
            }
            Group("Eyes and Parallax", "_Parallax", "_EyeCenter", "_EyeRatio", "_EyeRadius", "_EyeReflection",
                  "_EyeGlow", "_EyeMaskChannel", showLayers ? "_EyeContrast" : null);
            Group("Emission and Rim", "_EmissionMap", "_EmissionColor", "_EmissionPower", "_UsePackedEmission",
                  "_EmissionChannel", "_RimPower", "_RimGain", "_RimColor", "_RimLit");
            Group("Motion and FSR3", "_WriteMotionVectors", "_AddPrecomputedVelocity", "_Fsr3ReactiveScale", "_Fsr3CompositionScale");
            Group("Outline", "_Outline", "_OutlineColor", "_OutlineMix", "_OutlineDepth", showLayers ? "_OutlineLight" : null);
            if (FindProperty("_Outline", properties).floatValue > 0)
                EditorGUILayout.HelpBox(
                    "Opaque and cutout outlines require ObjectOutlinePass in the active Tsukuyomi pipeline profile.",
                    MessageType.Info);
            // Shared pass stencil state stays active when switching back to Basic.
            Group("Stencil / Depth and Normals", "_DepthRef", "_DepthReadMask", "_DepthWriteMask", "_DepthComp", "_DepthPass");
            Group("Stencil / Forward Color", "_ColorRef", "_ColorReadMask", "_ColorWriteMask", "_ColorComp", "_ColorPass");
            Group("Stencil / Outline", "_LineRef", "_LineReadMask", "_LineWriteMask", "_LineComp", "_LinePass");
            if (showLayers)
            {
                Group("Stencil / Hair over Eyes", "_FringeRef", "_FringeReadMask", "_FringeWriteMask", "_FringeComp", "_FringePass");
                if (part.hasMixedValue || part.floatValue == (int)CharacterPart.Hair)
                    EditorGUILayout.HelpBox("Set Reference and Read Mask to the eye bit from the depth prepass. " +
                        "Use Equal, Write Mask 0 and Keep. Overlapping characters can show hair over another character's eyes.",
                        MessageType.Info);
                Group("Hair Overlay Blend", "_FringeOpacity", "_VeilSrc", "_VeilDst");
            }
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
