using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Tsukuyomi.Rendering
{
    // The screen-space keyword ends before transparents, but transparent receivers still need the atlas.
    internal sealed class PerObjectShadowCleanup : RasterPass
    {
        public override string Name => "Per Object Shadow / Reset atlas";
        private sealed class CleanupData { }

        public override void Record(in RasterPassContext context)
        {
            if (!context.FrameData.GetOrCreate<TsukuyomiPerObjectShadowResources>().Shadowmap.IsValid()) return;
            context.Builder.AllowGlobalStateModification(true);
            context.Builder.SetGlobalTextureAfterPass(context.RenderGraph.defaultResources.whiteTexture,
                Shader.PropertyToID("_PerObjSceneShadowMap"));
            context.SetRenderFunc(context.GetOrCreateData<CleanupData>(), static (CleanupData _, RasterGraphContext ctx) =>
            {
                ctx.cmd.SetGlobalInt("_PerObjSceneShadowCount", 0);
                ctx.cmd.SetGlobalFloat("_TsukuyomiEnablePerObjectShadow", 0f);
            });
        }
    }

    [System.Serializable]
    internal sealed class MainLightShadowKeywordsRestorePass : RasterPass
    {
        private static GlobalKeyword MainLightShadowsKeyword;
        private static GlobalKeyword MainLightShadowCascadesKeyword;
        private static GlobalKeyword MainLightShadowScreenKeyword;
        private static GlobalKeyword ContactShadowsKeyword;
        private static bool s_KeywordsInitialized;

        internal bool Composition;

        public override string Name => "Tsukuyomi Restore Main Light Shadow Keywords";

        internal static void InitializeKeywords()
        {
            if (s_KeywordsInitialized)
                return;

            MainLightShadowsKeyword = GlobalKeyword.Create(ShaderKeywordStrings.MainLightShadows);
            MainLightShadowCascadesKeyword = GlobalKeyword.Create(ShaderKeywordStrings.MainLightShadowCascades);
            MainLightShadowScreenKeyword = GlobalKeyword.Create(ShaderKeywordStrings.MainLightShadowScreen);
            ContactShadowsKeyword = GlobalKeyword.Create("_CONTACT_SHADOWS");
            s_KeywordsInitialized = true;
        }

        private sealed class RenderData
        {
            public UniversalShadowData ShadowData;
            public bool Composition;
        }

        public override void Record(in RasterPassContext context)
        {
            var passData = context.GetOrCreateData<RenderData>();
            if (!s_KeywordsInitialized)
                return;

            if (Composition && !context.FrameData.GetOrCreate<TsukuyomiPerObjectShadowResources>().Published)
                return;

            passData.ShadowData = context.FrameData.Get<UniversalShadowData>();
            passData.Composition = Composition;
            context.Builder.AllowGlobalStateModification(true);
            if (Composition)
            {
                var white = context.RenderGraph.defaultResources.whiteTexture;
                var black = context.RenderGraph.defaultResources.blackTexture;
                context.Builder.SetGlobalTextureAfterPass(white, Shader.PropertyToID("_ScreenSpaceShadowmapTexture"));
                context.Builder.SetGlobalTextureAfterPass(white, Shader.PropertyToID("_TsukuyomiBaseScreenSpaceShadowmapTexture"));
                context.Builder.SetGlobalTextureAfterPass(white, Shader.PropertyToID("_TsukuyomiPcssShadowRamp"));
                context.Builder.SetGlobalTextureAfterPass(black, Shader.PropertyToID("_ContactShadowMap"));
                context.Builder.SetGlobalTextureAfterPass(black, Shader.PropertyToID("_TsukuyomiPenumbraMaskTex"));
            }

            context.SetRenderFunc(passData, static (state, graphContext) =>
            {
                int cascadesCount = state.ShadowData.mainLightShadowCascadesCount;
                bool mainLightShadows = state.ShadowData.supportsMainLightShadows;
                bool receiveShadowsNoCascade = mainLightShadows && cascadesCount == 1;
                bool receiveShadowsCascades = mainLightShadows && cascadesCount > 1;

                graphContext.cmd.SetKeyword(MainLightShadowScreenKeyword, false);
                if (state.Composition)
                {
                    graphContext.cmd.SetKeyword(ContactShadowsKeyword, false);
                    graphContext.cmd.SetGlobalVector(TsukuyomiPcssScreenSpaceShadowPass.PenumbraTintId, Vector4.zero);
                    graphContext.cmd.SetGlobalFloat(TsukuyomiPcssScreenSpaceShadowPass.ShadowRampIntensityId, 0f);
                    graphContext.cmd.SetGlobalFloat("_TsukuyomiShadowRG", 0f);
                    graphContext.cmd.SetGlobalFloat("_TsukuyomiEnablePCSS", 0f);
                    graphContext.cmd.SetGlobalFloat("_TsukuyomiEnableMainLightShadow", 0f);
                    graphContext.cmd.SetGlobalVector("_TsukuyomiPenumbraMaskTex_TexelSize", Vector4.zero);
                }
                graphContext.cmd.SetKeyword(MainLightShadowsKeyword, receiveShadowsNoCascade);
                graphContext.cmd.SetKeyword(MainLightShadowCascadesKeyword, receiveShadowsCascades);
            });
        }
    }
}
