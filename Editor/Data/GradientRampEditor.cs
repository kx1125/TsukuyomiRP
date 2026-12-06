using Tsukuyomi.Rendering;
using UnityEditor;
using UnityEngine;

namespace Tsukuyomi.Rendering.Editor
{
    [CustomEditor(typeof(GradientRamp))]
    public sealed class GradientRampEditor : UnityEditor.Editor
    {
        private const int Width = 256;

        [MenuItem("Assets/Create/Tsukuyomi RP/Gradient Ramp")]
        private static void CreateFromProject()
        {
            var ramp = PromptCreate();
            if (ramp != null)
                Selection.activeObject = ramp;
        }

        internal static GradientRamp PromptCreate()
        {
            string path = EditorUtility.SaveFilePanelInProject("Create Gradient Ramp", "Gradient Ramp", "asset",
                "Choose where to save the gradient and its ramp texture.");
            return string.IsNullOrEmpty(path) ? null : CreateAsset(AssetDatabase.GenerateUniqueAssetPath(path));
        }

        internal static GradientRamp CreateAsset(string path)
        {
            var ramp = CreateInstance<GradientRamp>();
            var texture = new Texture2D(Width, 1, TextureFormat.RGBA32, false, false)
            {
                name = "Ramp Texture", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                anisoLevel = 0
            };
            AssetDatabase.CreateAsset(ramp, path);
            AssetDatabase.AddObjectToAsset(texture, ramp);
            using var data = new SerializedObject(ramp);
            data.FindProperty("texture").objectReferenceValue = texture;
            data.ApplyModifiedPropertiesWithoutUndo();
            UpdateTexture(ramp, data.FindProperty("gradient").gradientValue);
            AssetDatabase.SaveAssetIfDirty(ramp);
            return ramp;
        }

        public override void OnInspectorGUI()
        {
            DrawGradient(EditorGUILayout.GetControlRect(), serializedObject);
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField("Ramp Texture", ((GradientRamp)target).Texture, typeof(Texture2D), false);
        }

        internal static void DrawGradient(Rect rect, SerializedObject data)
        {
            data.UpdateIfRequiredOrScript();
            var property = data.FindProperty("gradient");
            EditorGUI.BeginChangeCheck();
            var gradient = EditorGUI.GradientField(rect, new GUIContent(property.displayName),
                property.gradientValue, false, ColorSpace.Gamma);
            if (EditorGUI.EndChangeCheck())
                ApplyGradient(property, gradient);
        }

        internal static void ApplyGradient(SerializedProperty property, Gradient gradient)
        {
            property.gradientValue = gradient;
            property.serializedObject.ApplyModifiedProperties();
            UpdateTexture((GradientRamp)property.serializedObject.targetObject, gradient);
        }

        // Undo records the gradient keys. Rebuild the derived pixels in the same Texture2D
        // even when the inspector that edited them has since been closed.
        [InitializeOnLoadMethod]
        private static void RegisterUndo() => Undo.undoRedoPerformed += RefreshAfterUndo;

        private static void RefreshAfterUndo()
        {
            foreach (var ramp in Resources.FindObjectsOfTypeAll<GradientRamp>())
            {
                if (ramp.Texture == null || !EditorUtility.IsPersistent(ramp))
                    continue;
                using var data = new SerializedObject(ramp);
                UpdateTexture(ramp, data.FindProperty("gradient").gradientValue);
            }
        }

        internal static void UpdateTexture(GradientRamp ramp, Gradient gradient)
        {
            var texture = ramp.Texture;
            var pixels = texture.GetPixelData<Color32>(0);
            bool changed = false;
            for (int x = 0; x < texture.width; ++x)
            {
                Color32 color = gradient.Evaluate(x / (texture.width - 1f));
                if (pixels[x].Equals(color))
                    continue;
                pixels[x] = color;
                changed = true;
            }
            if (!changed)
                return;

            texture.Apply(false, false);
            texture.IncrementUpdateCount();
            EditorUtility.SetDirty(texture);
            EditorApplication.QueuePlayerLoopUpdate();
            EditorApplication.delayCall -= UnityEditorInternal.InternalEditorUtility.RepaintAllViews;
            EditorApplication.delayCall += UnityEditorInternal.InternalEditorUtility.RepaintAllViews;
        }
    }

    // Also used by the Volume inspector when it draws GradientRampParameter.m_Value.
    [CustomPropertyDrawer(typeof(GradientRamp))]
    public sealed class GradientRampDrawer : PropertyDrawer
    {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float line = EditorGUIUtility.singleLineHeight;
            return property.hasMultipleDifferentValues || property.objectReferenceValue == null
                ? line : 2f * line + EditorGUIUtility.standardVerticalSpacing;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            using var scope = new EditorGUI.PropertyScope(position, label, property);
            var line = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            var create = new Rect(line.xMax - 52f, line.y, 52f, line.height);
            var field = line;
            field.xMax = create.xMin - 4f;
            EditorGUI.ObjectField(field, property, typeof(GradientRamp), scope.content);
            if (GUI.Button(create, "Create"))
                ScheduleCreate(property);

            if (property.hasMultipleDifferentValues || property.objectReferenceValue is not GradientRamp ramp || position.height <= line.height)
                return;
            line.y += line.height + EditorGUIUtility.standardVerticalSpacing;
            using var data = new SerializedObject(ramp);
            GradientRampEditor.DrawGradient(line, data);
        }

        // A save dialog and asset import can re-enter the inspector. Finish the current
        // IMGUI layout first and reacquire the property after the asset database refresh.
        private static void ScheduleCreate(SerializedProperty property)
        {
            var owners = property.serializedObject.targetObjects;
            string path = property.propertyPath;
            EditorApplication.delayCall += () =>
            {
                var created = GradientRampEditor.PromptCreate();
                if (created == null || System.Array.Exists(owners, owner => owner == null))
                    return;
                using var data = new SerializedObject(owners);
                var field = data.FindProperty(path);
                if (field == null || field.propertyType != SerializedPropertyType.ObjectReference)
                    return;
                field.objectReferenceValue = created;
                data.ApplyModifiedProperties();
                EditorApplication.QueuePlayerLoopUpdate();
            };
        }
    }
}
