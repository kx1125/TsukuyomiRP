using UnityEngine;

namespace Tsukuyomi.Rendering
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class TsukuyomiRenderPipelineResourcesProvider
    {
        public const string DefaultResourceAssetPath = "Packages/tsukuyomi.render-pipelines.universal/Runtime/Data/TsukuyomiRenderPipelineResources.asset";

        private static TsukuyomiRenderPipelineResources s_Current;
        private static bool s_MissingResourcesLogged;
#if !UNITY_EDITOR
        private static bool s_MultipleResourcesLogged;
#endif

        public static TsukuyomiRenderPipelineResources Current
        {
            get
            {
                if (s_Current == null)
                    s_Current = FindPreloadedResources();
                return s_Current;
            }
        }

        public static bool TryGet(out TsukuyomiRenderPipelineResources resources)
        {
            resources = Current;
            if (resources != null)
                return true;

            if (!s_MissingResourcesLogged)
            {
                Debug.LogError("Tsukuyomi RP default resources are not preloaded. Add TsukuyomiRenderPipelineResources to Player Settings > Preloaded Assets.");
                s_MissingResourcesLogged = true;
            }

            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetCache()
        {
            s_Current = null;
            s_MissingResourcesLogged = false;
#if !UNITY_EDITOR
            s_MultipleResourcesLogged = false;
#endif
        }

        private static TsukuyomiRenderPipelineResources FindPreloadedResources()
        {
#if UNITY_EDITOR
            // A selected or inspected asset is loaded in the Editor even when it will not
            // be preloaded in the Player. Do not silently accept it as a configured asset.
            return FindEditorPreloadedResources();
#else

            TsukuyomiRenderPipelineResources[] resources = Resources.FindObjectsOfTypeAll<TsukuyomiRenderPipelineResources>();
            if (resources == null || resources.Length == 0)
                return null;

            TsukuyomiRenderPipelineResources selected = resources[0];
            for (int i = 0; i < resources.Length; i++)
            {
                if (resources[i] != null && resources[i].name == "TsukuyomiRenderPipelineResources")
                {
                    selected = resources[i];
                    break;
                }
            }

            if (resources.Length > 1 && !s_MultipleResourcesLogged)
            {
                Debug.LogWarning($"Found {resources.Length} Tsukuyomi RP resource assets. Using '{selected.name}'.");
                s_MultipleResourcesLogged = true;
            }

            return selected;
#endif
        }

#if UNITY_EDITOR
        private static TsukuyomiRenderPipelineResources FindEditorPreloadedResources()
        {
            UnityEngine.Object[] preloadedAssets = UnityEditor.PlayerSettings.GetPreloadedAssets();
            for (int i = 0; i < preloadedAssets.Length; i++)
            {
                if (preloadedAssets[i] is TsukuyomiRenderPipelineResources resources)
                    return resources;
            }

            return null;
        }
#endif
    }
}
