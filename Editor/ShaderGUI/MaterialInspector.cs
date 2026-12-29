using UnityEditor;
using UnityEngine;

namespace Tsukuyomi.Rendering.Editor.ShaderGUI
{
    // A view of the current selection. Do not cache MaterialProperty values
    // between OnGUI calls, since multi-selection and Undo replace them.
    internal readonly struct MaterialInspector
    {
        internal readonly MaterialEditor Editor;
        private readonly MaterialProperty[] properties;

        internal MaterialInspector(MaterialEditor editor, MaterialProperty[] properties)
        {
            Editor = editor;
            this.properties = properties;
        }

        internal MaterialProperty Find(string name)
        {
            foreach (MaterialProperty property in properties)
                if (property.name == name)
                    return property;
            return null;
        }

        internal void Property(string name, string label)
        {
            MaterialProperty property = Find(name);
            if (property != null)
                Editor.ShaderProperty(property, label);
        }

        internal MaterialProperty Popup(string label, string name, string[] options)
        {
            MaterialProperty property = Find(name);
            if (property == null)
                return null;

            bool mixed = EditorGUI.showMixedValue;
            try
            {
                EditorGUI.showMixedValue = property.hasMixedValue;
                EditorGUI.BeginChangeCheck();
                int value = EditorGUILayout.Popup(label, Mathf.RoundToInt(property.floatValue), options);
                if (EditorGUI.EndChangeCheck())
                {
                    Editor.RegisterPropertyChangeUndo(label);
                    property.floatValue = value;
                }
            }
            finally { EditorGUI.showMixedValue = mixed; }
            return property;
        }

        internal void BaseMap(string label)
        {
            MaterialProperty map = Find("_BaseMap");
            if (map == null)
                return;
            Editor.TexturePropertySingleLine(new GUIContent(label), map, Find("_BaseColor"));
            Editor.TextureScaleOffsetProperty(map);
        }

        internal void NormalMap()
        {
            MaterialProperty map = Find("_BumpMap");
            if (map != null)
                Editor.TexturePropertySingleLine(new GUIContent("Normal Map"), map,
                    map.textureValue != null ? Find("_BumpScale") : null);
        }

        internal void AdvancedFields()
        {
            Editor.EnableInstancingField();
            Editor.DoubleSidedGIField();
            Editor.RenderQueueField();
        }

        internal static void ValidateTargets(MaterialEditor editor, UnityEditor.ShaderGUI inspector)
        {
            foreach (Object target in editor.targets)
                if (target is Material material)
                    inspector.ValidateMaterial(material);
        }
    }
}
