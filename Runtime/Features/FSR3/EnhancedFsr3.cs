#if ENABLE_AMD && ENABLE_AMD_MODULE
using UnityEngine;
using UnityEngine.AMD;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Experimental.Rendering;
using Flags = UnityEngine.AMD.FfxApiCreateContextUpscaleFlags;
using Device = UnityEngine.AMD.GraphicsDevice;

namespace Tsukuyomi.Rendering
{
    // The AMD module owns negotiation, jitter and per-view creation/retirement.
    // Override only the mask source and dispatch, so the stock pass never runs a second time.
    public sealed class EnhancedFsr3 : FSR3IUpscaler
    {
        public override string upscalerId => EnhancedFsr3Options.Id;
        public override string name => EnhancedFsr3Options.Label;
        public override ReactiveMaskSource reactiveMaskSource => ReactiveMaskSource.None;

        private sealed class Combine
        {
            internal ComputeShader Shader;
            internal TextureHandle Color, Opaque, Reactive, Composition, OutputR, OutputC;
            internal Vector4 Params, Size;
        }

        private sealed class Dispatch
        {
            internal TextureHandle Input, Depth, Motion, Reactive, Composition, Output;
            internal FSR3UpscalerContext Context;
            internal FSRUpscalerCommandInitializationData Init;
            internal FSR2CommandExecutionData Execution;
        }

        private ComputeShader _merge;

        private void Merge(RenderGraph graph, UpscalingIO io, EnhancedFsr3Options settings, TsukuyomiFsr3FrameData masks,
            out TextureHandle reactive, out TextureHandle composition)
        {
            reactive = masks.ReactiveMask;
            composition = masks.TransparencyAndCompositionMask;
            if (!settings.autoReactive || !masks.ColorOpaqueOnly.IsValid()) return;
            if (!_merge) _merge = Resources.Load<ComputeShader>("TsukuyomiFsr3Combine");
            if (!_merge || !_merge.IsSupported(0))
            {
                Debug.LogWarning("FSR3 Enhanced: no mask combiner. Using manual masks only.");
                return;
            }
            var desc = masks.ColorOpaqueOnly.GetDescriptor(graph);
            desc.format = GraphicsFormat.R8_UNorm;
            desc.enableRandomWrite = true;
            desc.name = "FSR3 Enhanced Reactive";
            var r = graph.CreateTexture(desc);
            desc.name = "FSR3 Enhanced Composition";
            var c = graph.CreateTexture(desc);
            using var builder = graph.AddComputePass<Combine>("FSR3 Enhanced Combine Masks", out var pass);
            pass.Shader = _merge;
            pass.Color = io.cameraColor; pass.Opaque = masks.ColorOpaqueOnly;
            pass.Reactive = reactive.IsValid() ? reactive : graph.defaultResources.blackTexture;
            pass.Composition = composition.IsValid() ? composition : graph.defaultResources.blackTexture;
            pass.OutputR = reactive = r;
            pass.OutputC = composition = c;
            pass.Params = new Vector4(settings.threshold, settings.reactiveScale, settings.reactiveMax, settings.compositionScale);
            pass.Size = new Vector4(io.preUpscaleResolution.x, io.preUpscaleResolution.y, 0, 0);
            builder.UseTexture(pass.Color);
            builder.UseTexture(pass.Opaque);
            builder.UseTexture(pass.Reactive);
            if (!pass.Reactive.Equals(pass.Composition)) builder.UseTexture(pass.Composition);
            builder.UseTexture(r, AccessFlags.Write);
            builder.UseTexture(c, AccessFlags.Write);
            builder.SetRenderFunc(static (Combine p, ComputeGraphContext ctx) =>
            {
                var cmd = ctx.cmd;
                var s = p.Shader;
                cmd.SetComputeVectorParam(s, "_MaskSettings", p.Params);
                cmd.SetComputeVectorParam(s, "_MaskSize", p.Size);
                cmd.SetComputeTextureParam(s, 0, "_AfterTransparency", p.Color);
                cmd.SetComputeTextureParam(s, 0, "_OpaqueOnly", p.Opaque);
                cmd.SetComputeTextureParam(s, 0, "_ManualReactive", p.Reactive);
                cmd.SetComputeTextureParam(s, 0, "_ManualComposition", p.Composition);
                cmd.SetComputeTextureParam(s, 0, "_CombinedReactive", p.OutputR);
                cmd.SetComputeTextureParam(s, 0, "_CombinedComposition", p.OutputC);
                cmd.DispatchCompute(s, 0, ((int)p.Size.x + 7) / 8, ((int)p.Size.y + 7) / 8, 1);
            });
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var io = frame.Get<UpscalingIO>();
            if (!isSupportedOnDevice || io.context is not FSR3UpscalerContext context ||
                io.options is not EnhancedFsr3Options options || !io.motionVectorColor.IsValid() ||
                !io.cameraDepth.IsValid() || !io.cameraColor.IsValid()) return;
            if (io.numActiveViews != 1 || io.enableTexArray || !frame.Contains<TsukuyomiFsr3FrameData>())
            {
                TsukuyomiTemporalData.Fallback(frame, "amd.fsr3", io.numActiveViews != 1 || io.enableTexArray
                    ? "FSR3 Enhanced requires a single 2D view."
                    : "No enhanced masks were produced. Check FSR3 Input Masks and the mask options.");
                base.RecordRenderGraph(graph, frame);
                return;
            }
            Merge(graph, io, options, frame.Get<TsukuyomiFsr3FrameData>(), out var reactive, out var composition);
            var output = FSRUtils.CreateOutputTexture(graph, io, "FSR3 Enhanced Output");
            using var builder = graph.AddUnsafePass<Dispatch>("FSR3 Enhanced Dispatch", out var p);
            p.Context = context;
            p.Init = new FSRUpscalerCommandInitializationData
            {
                maxRenderSizeWidth = (uint)io.maxPreUpscaleResolution.x,
                maxRenderSizeHeight = (uint)io.maxPreUpscaleResolution.y,
                displaySizeWidth = (uint)io.postUpscaleResolution.x,
                displaySizeHeight = (uint)io.postUpscaleResolution.y
            };
            p.Init.SetFlag(Flags.EnableHighDynamicRange, io.hdrInput);
            p.Init.SetFlag(Flags.EnableDisplayResolutionMotionVectors, io.motionVectorTextureSize == io.postUpscaleResolution);
            p.Init.SetFlag(Flags.EnableMotionVectorsJitterCancellation, io.jitteredMotionVectors);
            p.Init.SetFlag(Flags.DepthInverted, io.invertedDepth);
            p.Init.SetFlag(Flags.EnableDynamicResolution, io.dynamicResolution.HasValue);
            p.Init.SetFlag(Flags.EnableDebugChecking, options.enableDebugChecking);
            p.Init.SetFlag(Flags.EnableAutoExposure, options.autoExposure);
            p.Execution = default;
            FSRUtils.PopulateExecutionData(ref p.Execution, io, io.subpixelJitter, options.enableSharpening, options.sharpness);
            builder.UseTexture(p.Input = io.cameraColor);
            builder.UseTexture(p.Depth = io.cameraDepth);
            builder.UseTexture(p.Motion = io.motionVectorColor);
            p.Reactive = reactive; p.Composition = composition;
            if (reactive.IsValid()) builder.UseTexture(reactive);
            if (composition.IsValid()) builder.UseTexture(composition);
            builder.UseTexture(p.Output = output, AccessFlags.Write);
            builder.SetRenderFunc(static (Dispatch data, UnsafeGraphContext ctx) =>
            {
                var cmd = CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd);
                var native = data.Context.EnsureNativeContext(cmd, data.Init);
                if (native == null)
                {
                    cmd.Blit((RTHandle)data.Input, (RTHandle)data.Output);
                    Debug.LogError("FSR3 Enhanced initialization failed. Falling back to spatial scaling.");
                    return;
                }
                native.executeData = data.Execution;
                var textures = new FSR2TextureTable
                {
                    colorInput = data.Input, depth = data.Depth, motionVectors = data.Motion,
                    colorOutput = data.Output, reactiveMask = data.Reactive, transparencyMask = data.Composition
                };
                Device.device.ExecuteFSRUpscale3(cmd, native, textures);
            });
            io.cameraColor = output;
        }
    }
}
#endif
