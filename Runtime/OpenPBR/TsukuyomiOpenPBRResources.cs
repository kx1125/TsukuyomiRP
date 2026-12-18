using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering
{
    /// <summary>Precomputed OpenPBR tables. Uploads once, never integrates on the GPU.</summary>
    [CreateAssetMenu(menuName = "Tsukuyomi RP/OpenPBR Resources", fileName = "OpenPBRResources")]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class TsukuyomiOpenPBRResources : ScriptableObject
    {
        [SerializeField] private TextAsset dfg;
        [SerializeField] private TextAsset dielectric;
        [SerializeField] private TextAsset fuzz;
        private Texture2D _dfgTexture, _fuzzTexture;
        private Texture3D _dielectricTexture;
        private TextAsset _loadedDfg, _loadedDielectric, _loadedFuzz;
#if UNITY_EDITOR
        // Validation can run on an import thread. Recreate GPU objects on the next bind.
        private volatile bool _invalidated;
        private void OnValidate() => _invalidated = true;
#endif
        private static readonly int DfgId = Shader.PropertyToID("_TsukuyomiOpenPBRDFG");
        private static readonly int DielectricId = Shader.PropertyToID("_TsukuyomiOpenPBRDielectric");
        private static readonly int FuzzId = Shader.PropertyToID("_TsukuyomiOpenPBRFuzz");
        public const int PayloadBytes = 32768 + 65536 + 8192;

        public bool IsValid => dfg != null && dielectric != null && fuzz != null
            && dfg.dataSize == 32768 && dielectric.dataSize == 65536 && fuzz.dataSize == 8192;

        public void EnsureLoaded()
        {
            if (!TryEnsureLoaded())
                throw new InvalidOperationException("OpenPBR LUT payloads are missing or have incorrect dimensions. Rebuild using Tools~/OpenPBR/build_luts.py.");
        }

        private bool TryEnsureLoaded()
        {
            // A live ScriptableObject can have its TextAsset references replaced in place.
            if (_dfgTexture && _dielectricTexture && _fuzzTexture
                && ReferenceEquals(_loadedDfg, dfg) && ReferenceEquals(_loadedDielectric, dielectric)
                && ReferenceEquals(_loadedFuzz, fuzz)
#if UNITY_EDITOR
                && !_invalidated
#endif
                && dfg && dielectric && fuzz)
                return true;

            if (!IsValid) return false;
            Release();
#if UNITY_EDITOR
            _invalidated = false;
#endif
            // GetData is a borrowed view. Consume it synchronously, never cache the NativeArray.
            _dfgTexture = Make2D("OpenPBR DFG", 64, dfg);
            _fuzzTexture = Make2D("OpenPBR Fuzz LTC", 32, fuzz);
            _dielectricTexture = new Texture3D(32, 32, 32, TextureFormat.RHalf, false)
            { name = "OpenPBR Dielectric Energy", wrapMode = TextureWrapMode.Clamp,
              filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            _dielectricTexture.SetPixelData(dielectric.GetData<byte>(), 0);
            _dielectricTexture.Apply(false, true);
            _loadedDfg = dfg;
            _loadedDielectric = dielectric;
            _loadedFuzz = fuzz;
            return true;
        }

        private static Texture2D Make2D(string label, int size, TextAsset payload)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBAHalf, false, true)
            { name = label, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
              hideFlags = HideFlags.HideAndDontSave };
            texture.LoadRawTextureData(payload.GetData<byte>());
            texture.Apply(false, true);
            return texture;
        }

        public void Bind()
        {
            EnsureLoaded();
            SetGlobals();
        }

        internal bool TryBindCamera()
        {
            if (!TryEnsureLoaded()) return false;
            SetGlobals();
            return true;
        }

        internal static void ClearGlobals()
        {
            Shader.SetGlobalTexture(DfgId, null);
            Shader.SetGlobalTexture(DielectricId, null);
            Shader.SetGlobalTexture(FuzzId, null);
        }

        private void SetGlobals()
        {
            Shader.SetGlobalTexture(DfgId, _dfgTexture);
            Shader.SetGlobalTexture(DielectricId, _dielectricTexture);
            Shader.SetGlobalTexture(FuzzId, _fuzzTexture);
        }

        public void Bind(ComputeShader shader, int kernel)
        {
            EnsureLoaded();
            shader.SetTexture(kernel, DfgId, _dfgTexture);
            shader.SetTexture(kernel, DielectricId, _dielectricTexture);
            shader.SetTexture(kernel, FuzzId, _fuzzTexture);
        }

        public void Release()
        {
            _loadedDfg = _loadedDielectric = _loadedFuzz = null;
            CoreUtils.Destroy(_dfgTexture); CoreUtils.Destroy(_fuzzTexture); CoreUtils.Destroy(_dielectricTexture);
            _dfgTexture = null; _fuzzTexture = null; _dielectricTexture = null;
        }

        private void OnDisable() => Release();
    }

    /// <summary>Reuses the existing preloaded pipeline resource asset in Editor and Player.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class TsukuyomiOpenPBRResourceBinding
    {
        private static TsukuyomiOpenPBRResources s_Bound;
        private static bool s_Warned;

        // Edit-mode cameras also need the LUTs after imports and assembly reloads.
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Initialize()
        {
            RenderPipelineManager.beginCameraRendering -= BindCamera;
            RenderPipelineManager.beginCameraRendering += BindCamera;
            s_Bound = null;
            s_Warned = false;
        }

        private static void BindCamera(ScriptableRenderContext context, Camera camera)
        {
            var pipelineResources = TsukuyomiRenderPipelineResourcesProvider.Current;
            var resources = pipelineResources ? pipelineResources.OpenPBRResources : null;
            // Never inherit a previous camera's tables. A missing payload can be repaired
            // without replacing the owning ScriptableObject or restarting the pipeline.
            if (!resources || !resources.TryBindCamera())
            {
                TsukuyomiOpenPBRResources.ClearGlobals();
                s_Bound = null;
                if (!s_Warned)
                {
                    string reason = !pipelineResources ? "pipeline resources are not preloaded"
                        : !resources ? "the OpenPBRResources reference is missing"
                        : "expected DFG 32768, Dielectric 65536 and Fuzz 8192 bytes";
                    Debug.LogError("Tsukuyomi OpenPBR LUTs unavailable: " + reason + ".", pipelineResources);
                    s_Warned = true;
                }
                return;
            }
            s_Warned = false;
            s_Bound = resources;
        }

        public static void Release()
        {
            RenderPipelineManager.beginCameraRendering -= BindCamera;
            TsukuyomiOpenPBRResources.ClearGlobals();
            if (s_Bound != null) s_Bound.Release();
            s_Bound = null;
        }
    }
}
