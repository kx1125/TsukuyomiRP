#if ENABLE_AMD && ENABLE_AMD_MODULE
using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering
{
    [System.Serializable]
    public sealed class EnhancedFsr3Options : FSR3Options
    {
        public const string Id = "tsukuyomi.fsr3.enhanced";
        public const string Label = "Tsukuyomi FSR3 Enhanced";
        public bool autoReactive = true;
        public bool manualMasks = true;
        public bool autoExposure = true;
        [Range(0,1)] public float threshold = .05f;
        [Min(0)] public float reactiveScale = 5;
        [Range(0,1)] public float reactiveMax = .9f;
        [Min(0)] public float compositionScale = 1;

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() =>
            UpscalerRegistry.Register<EnhancedFsr3, EnhancedFsr3Options>(Id, Label);
    }
}
#endif
