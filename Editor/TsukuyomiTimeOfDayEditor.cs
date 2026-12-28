using Tsukuyomi.Rendering;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace UnityEditor.Rendering.Tsukuyomi
{
    [CustomEditor(typeof(TsukuyomiTimeOfDay)), CanEditMultipleObjects]
    internal sealed class TsukuyomiTimeOfDayEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var time = serializedObject.FindProperty(nameof(TsukuyomiTimeOfDay.hours));
            var clock = (TsukuyomiTimeOfDay)target;
            if (!serializedObject.isEditingMultipleObjects)
            {
                int minutes = Mathf.RoundToInt(Mathf.Repeat(time.floatValue, 24) * 60) % 1440;
                float angle = Mathf.Asin(Mathf.Clamp(clock.SunDirection.y, -1, 1)) * Mathf.Rad2Deg;
                EditorGUILayout.LabelField($"Solar time   {minutes / 60:00}:{minutes % 60:00}     Sun elevation   {angle:+0.0;-0.0;0}°",
                    EditorStyles.boldLabel);
                if (clock.daylight)
                {
                    var g = clock.CurrentGrade;
                    EditorGUILayout.LabelField($"Grade   {g.exposure:+0.00;-0.00;0.00} EV     Ambient   {g.ambient:F2}×     Fog sky   {g.fogSky:F2}×");
                }
                if (clock.linkWeather)
                    EditorGUILayout.LabelField($"World cloud cover   {clock.CurrentWeather.cloudCover:P0}     Shadow contrast   {clock.EffectiveCloudShadow:P0}");
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Dawn")) time.floatValue = 5.85f;
                if (GUILayout.Button("Sunrise")) time.floatValue = 6.6f;
                if (GUILayout.Button("Noon")) time.floatValue = 12;
                if (GUILayout.Button("Dusk")) time.floatValue = 18.15f;
                if (GUILayout.Button("Blue PM")) time.floatValue = 18.5f;
                if (GUILayout.Button("Night")) time.floatValue = 19.65f;
            }
            if (!serializedObject.isEditingMultipleObjects)
            {
                if (clock.keyLight && clock.keyLight.type != LightType.Directional)
                    EditorGUILayout.HelpBox("Key Light must be a directional light to follow the sun and moon.", MessageType.Warning);
                else if (!clock.keyLight)
                    EditorGUILayout.HelpBox("Assign a directional light to link direct lighting and shadows to solar time.", MessageType.Info);
                if (clock.castCloudShadows && clock.keyLight)
                {
                    if (clock.keyLight.cookie)
                        EditorGUILayout.HelpBox("The light's existing cookie takes precedence over cloud shadows.", MessageType.Info);
                    else if (!clock.keyLight.TryGetComponent<UniversalAdditionalLightData>(out _) &&
                        GUILayout.Button("Add URP Light Data for Cloud Shadows"))
                        Undo.AddComponent<UniversalAdditionalLightData>(clock.keyLight.gameObject);
                    if (UniversalRenderPipeline.asset && !UniversalRenderPipeline.asset.supportsLightCookies)
                        EditorGUILayout.HelpBox("Enable Light Cookies on this URP asset to project cloud shadows.", MessageType.Warning);
                }
                if ((clock.updateAmbient || clock.updateReflections) && !SystemInfo.supportsAsyncGPUReadback)
                    EditorGUILayout.HelpBox("This GPU does not support asynchronous sky readback. Scene environment settings will be preserved.", MessageType.Info);
            }
            DrawPropertiesExcluding(serializedObject, "m_Script");
            if (!serializedObject.ApplyModifiedProperties()) return;
            foreach (var item in targets)
                if (item is TsukuyomiTimeOfDay edited) edited.RequestEnvironmentUpdate();
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }
    }
}
