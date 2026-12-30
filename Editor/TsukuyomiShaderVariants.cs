using System.Collections.Generic;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEditor.Rendering.Universal;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering.Editor
{
    internal sealed class TsukuyomiShaderVariants : IPreprocessShaders
    {
        private bool _registered;

        // After URP gathers features (-100), before the SRP variant stripper (0).
        public int callbackOrder => -50;

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> variants)
        {
            if (_registered)
                return;

            TsukuyomiShaderBuildBridge.IncludeScreenSpacePasses(GetRequirements);
            _registered = true;
        }

        private static (bool ao, bool shadows) GetRequirements(ScriptableRendererFeature feature)
        {
            if (feature is not TsukuyomiFeature renderer || !renderer.Profile || renderer.Profile.Passes == null)
                return (false, false);

            // Profile switches and volumes can enable a pass that is disabled at build time.
            bool ao = false;
            bool shadows = false;
            foreach (var pass in renderer.Profile.Passes)
            {
                ao |= pass is GtaoPass;
                shadows |= pass is PcssPass or ContactShadowPass or PerObjectShadowPass;
            }

            return (ao, shadows);
        }
    }
}
