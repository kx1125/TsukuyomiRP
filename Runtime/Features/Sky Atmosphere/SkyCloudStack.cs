using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace Tsukuyomi.Rendering
{
    // Individual directional maps feed geometry at its own depth. The precomposed
    // map is used only for infinite sky rays, fog irradiance and environment probes.
    internal sealed class SkyCloudStack
    {
        readonly SkyCloudHistory _low = new(), _middle = new(2), _ice = new(3);
        RTHandle _stack;
        bool _valid, _hadMiddle, _hadIce;
        static readonly int StackId = Shader.PropertyToID("_SkyStack");
        static readonly int OutputId = Shader.PropertyToID("_SkyOutput");
        static readonly int LowId = Shader.PropertyToID("_SkyLowMap");
        static readonly int MiddleId = Shader.PropertyToID("_SkyMiddleMap");
        static readonly int IceId = Shader.PropertyToID("_SkyIceMap");

        public void Invalidate()
        {
            _valid = false;
            _low.Invalidate();
            _middle.Invalidate();
            _ice.Invalidate();
        }

        sealed class Data
        {
            public ComputeShader Shader;
            public int Kernel, Width;
            public TextureHandle Low, Middle, Ice, Output;
            public SkyCloudStack Owner;
        }

        internal void Record(in FeatureGraphContext graph, SkyFrame frame, ComputeShader cs,
            SkyCloudHistory.Kernels kernels, int stackKernel, TextureHandle transmission, TextureHandle noise,
            Vector4 quality, bool temporal, bool newNoise, bool newAir)
        {
            int width = (int)quality.w;
            var state = frame.State;
            bool updated = _low.Record(graph, frame, cs, kernels, transmission, noise, quality, temporal,
                newNoise, newAir, out frame.Clouds);
            bool middle = state.Flight && state.Deck.w > 0 && state.DeckStyle.x > 0;
            bool ice = state.Flight && state.Lighting.w > 0;
            if (state.HalfUpper) quality.w = Mathf.Max(128, width / 2);
            if (middle)
                updated |= _middle.Record(graph, frame, cs, kernels, transmission, noise, quality, temporal,
                    newNoise, newAir, out frame.Middle);
            else _middle.Invalidate();
            if (ice)
                updated |= _ice.Record(graph, frame, cs, kernels, transmission, noise, quality, temporal,
                    newNoise, newAir, out frame.Ice);
            else _ice.Invalidate();
            if (state.Flight)
            {
                frame.Low = frame.Clouds;
                frame.Noise = noise;
            }
            if (!middle && !ice)
            {
                _valid = false;
                return;
            }
            frame.Clouds = SkyRuntime.Import(graph, "Tsukuyomi Cloud Stack", width, width / 2,
                GraphicsFormat.R16G16B16A16_SFloat, ref _stack, out bool replaced, wrap: true);
            if (_valid && !replaced && _hadMiddle == middle && _hadIce == ice && !updated)
                return;
            using var node = graph.AddCompute<Data>("Tsukuyomi Cloud Stack");
            var d = node.Data;
            d.Shader = cs;
            d.Kernel = stackKernel;
            d.Width = width;
            d.Owner = this;
            d.Low = node.ReadTexture(frame.Low);
            d.Middle = middle ? node.ReadTexture(frame.Middle) : default;
            d.Ice = ice ? node.ReadTexture(frame.Ice) : default;
            d.Output = node.Resources.UseTexture(frame.Clouds, AccessFlags.WriteAll);
            node.SetRenderFunc(static (data, ctx) =>
            {
                var cmd = ctx.cmd;
                var shader = data.Shader;
                int k = data.Kernel;
                int w = data.Width;
                bool hasMiddle = data.Middle.IsValid(), hasIce = data.Ice.IsValid();
                cmd.SetComputeVectorParam(shader, StackId, new Vector4(w, w / 2, hasMiddle ? 1 : 0, hasIce ? 1 : 0));
                cmd.SetComputeTextureParam(shader, k, LowId, data.Low);
                cmd.SetComputeTextureParam(shader, k, MiddleId, hasMiddle ? data.Middle : data.Low);
                cmd.SetComputeTextureParam(shader, k, IceId, hasIce ? data.Ice : data.Low);
                cmd.SetComputeTextureParam(shader, k, OutputId, data.Output);
                cmd.DispatchCompute(shader, k, w / 8, w / 16, 1);
                data.Owner._hadMiddle = hasMiddle;
                data.Owner._hadIce = hasIce;
                data.Owner._valid = true;
            });
        }
    }
}
