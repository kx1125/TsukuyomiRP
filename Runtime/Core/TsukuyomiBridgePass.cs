using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine;

using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering
{
    // Bridges Tsukuyomi passes into URP's native RecordRenderGraph flow.
    public class TsukuyomiBridgePass : ScriptableRenderPass
    {
        private readonly System.Collections.Generic.List<TextureSlot> _textureSlots = new();
        private readonly RenderPassBase _pass;
        private readonly ResourceHub _resourceHub;
        internal PassPlanNode Node { get; set; }
        private bool _inputsCollected;
        private string _reportedMissing;

        public TsukuyomiBridgePass(RenderPassBase pass, ResourceHub resourceHub)
        {
            _pass = pass;
            _resourceHub = resourceHub;
        }

        public bool ConfigureInputFromTextureSlots(FrameContext? frame = null)
        {
            ScriptableRenderPassInput inputs = ScriptableRenderPassInput.None;
            requiresIntermediateTexture = false;
            _inputsCollected = false;
            bool active = _pass.Enabled && (!frame.HasValue || (_pass.IsActive(frame.Value)
                && frame.Value.URPFrameData.GetOrCreate<ResourceRequirements>().CanRecord(_pass)));
            if (active)
            {
                requiresIntermediateTexture = _pass.RequiresIntermediateColorTarget;
                _textureSlots.Clear();
                _pass.CollectTextureSlots(_textureSlots);
                _inputsCollected = true;
                foreach (TextureSlot slot in _textureSlots)
                {
                    inputs |= ToRenderPassInput(slot);
                    requiresIntermediateTexture |= slot.RequiresIntermediateColor;
                }
            }

            ConfigureInput(inputs);
            return active;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            using var sample = PassProfiling.Record.Measure();
            var cameraData = frameData.Get<UniversalCameraData>();
            ResourceHub cameraResources = cameraData.camera ? _resourceHub?.ForCamera(cameraData.camera) : _resourceHub;
            var frameContext = new FrameContext(frameData, cameraResources);
            var resourceData = frameData.Get<UniversalResourceData>();
            var registry = frameData.GetOrCreate<TsukuyomiFrameResourceRegistry>();
            registry.BeginPass(cameraData.camera, Node?.Owner ?? _pass.NodeId, renderPassEvent);
            var frameResources = registry.GetFrameResources(resourceData);
            TextureHandle originalColor = frameResources.ActiveColor;

            var lightData = frameData.Get<UniversalLightData>();

            if (_pass.Enabled)
            {
                RenderPassBase pass = _pass;
                if (!pass.IsActive(frameContext) || !frameData.GetOrCreate<ResourceRequirements>().CanRecord(pass)
                    || !InputsReady(frameResources, cameraData.camera))
                {
                    if (Node != null) Node.IsScheduled = false;
                    return;
                }

                pass.Setup(frameContext);

                if (pass is GraphFeaturePass graphPass)
                {
                    var context = new FeatureGraphContext(renderGraph, frameData, cameraData, lightData, frameResources, cameraResources);
                    graphPass.RecordGraph(context);
                }
                else if (pass is RasterPass rasterPass)
                {
                    using var builder = renderGraph.AddRasterRenderPass(pass.Name, out TsukuyomiPassData data);
                    var context = new RasterPassContext(renderGraph, builder, frameData, cameraData, lightData, frameResources, data, cameraResources);
                    rasterPass.Record(context);
                }
                else if (pass is ComputePass computePass)
                {
                    using var builder = renderGraph.AddComputePass(pass.Name, out TsukuyomiPassData data);
                    var context = new ComputePassContext(renderGraph, builder, frameData, cameraData, lightData, frameResources, data, cameraResources);
                    computePass.Record(context);
                }
                else if (pass is UnsafePass unsafePass)
                {
                    using var builder = renderGraph.AddUnsafePass(pass.Name, out TsukuyomiPassData data);
                    var context = new UnsafePassContext(renderGraph, builder, frameData, cameraData, lightData, frameResources, data, cameraResources);
                    unsafePass.Record(context);
                }
                else if (pass is PostPass postPass)
                {
                    if (frameResources.ActiveColor.IsValid())
                    {
                        using var builder = renderGraph.AddRasterRenderPass(pass.Name, out TsukuyomiPassData data);
                        var context = new PostPassContext(renderGraph, builder, frameData, cameraData, frameResources, data, cameraResources);
                        var newColor = postPass.RecordPost(context, frameResources.ActiveColor);

                        if (newColor.IsValid() && newColor != frameResources.ActiveColor)
                        {
                            PassRecorder.SwapActiveColor(frameResources, newColor);
                        }
                    }
                }
            }
            // The next camera imports URP's persistent stack target, not our transient replacement.
            if (!cameraData.resolveFinalTarget && originalColor.IsValid()
                && frameResources.ActiveColor != originalColor)
            {
                renderGraph.AddBlitPass(frameResources.ActiveColor, originalColor, Vector2.one, Vector2.zero,
                    passName: "Tsukuyomi Preserve Camera Stack Color");
                frameResources.SetActiveColor(originalColor);
            }
        }

        private bool InputsReady(FrameResources resources, Camera camera)
        {
            if (Node != null)
                foreach (var dependency in Node.Dependencies)
                    if (!dependency.optional && !dependency.producer.IsScheduled) return false;
            if (!_inputsCollected)
            {
                _textureSlots.Clear();
                _pass.CollectTextureSlots(_textureSlots);
            }
            _inputsCollected = false;
            foreach (TextureSlot slot in _textureSlots)
            {
                if (slot.Access != ResourceAccess.Read || slot.Optional) continue;
                if (resources.ResolveRead(slot).IsValid()) continue;
#if UNITY_EDITOR || UNITY_ENABLE_CHECKS
                if (_reportedMissing != slot.Name)
                {
                    _reportedMissing = slot.Name;
                    Debug.LogWarning($"Tsukuyomi {_pass.Name} ({Node?.Owner ?? _pass.NodeId}) on {camera.name} at {renderPassEvent}: " +
                        $"missing input '{slot.Name}' ({slot.Builtin}). Check its producer and injection point.");
                }
#endif
                return false;
            }
            _reportedMissing = null;
            return true;
        }

        internal void CollectResourceRequirements(ResourceRequirements requirements, in FrameContext frame)
        {
            requirements.Collect(_pass, renderPassEvent, frame);
        }

        private static ScriptableRenderPassInput ToRenderPassInput(TextureSlot slot)
        {
            if (slot.Access == ResourceAccess.Write)
                return ScriptableRenderPassInput.None;

            return slot.Builtin switch
            {
                BuiltinTexture.CameraDepthTexture or BuiltinTexture.CameraDepthAttachment or BuiltinTexture.ActiveDepth => ScriptableRenderPassInput.Depth,
                BuiltinTexture.CameraNormals => ScriptableRenderPassInput.Normal,
                // In 17.7 Motion alone schedules depth at the built-in motion event. Include Depth to
                // move both producers to the earliest requesting event (including AfterRenderingPrePasses).
                BuiltinTexture.MotionVectorColor or BuiltinTexture.MotionVectorDepth =>
                    ScriptableRenderPassInput.Motion | ScriptableRenderPassInput.Depth,
                BuiltinTexture.OpaqueTexture => ScriptableRenderPassInput.Color,
                _ => ScriptableRenderPassInput.None
            };
        }
    }
}
