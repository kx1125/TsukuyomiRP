using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace Tsukuyomi.Rendering
{
    // One deterministic world-space noise tile per renderer. Camera-dependent volume packets
    // are copied into graph pass data, so recording another camera cannot mutate an earlier one.
    internal sealed class FroxelMedia
    {
        const int Limit = TsukuyomiLocalFog.Limit;
        const int Size = 64;
        static readonly int BakeId = Shader.PropertyToID("_FogFieldOutput");
        readonly Plane[] _planes = new Plane[6];
        readonly TsukuyomiLocalFog[] _volumes = new TsukuyomiLocalFog[Limit];
        readonly Vector2[] _bounds = new Vector2[Limit];
        RTHandle _tile;
        ComputeShader _bake;
        int _kernel;
        bool _ready, _needsNoise;

        public int Count { get; private set; }
        public int ClearCount { get; private set; }
        public bool HasAdditions { get; private set; }

        public void Collect(Camera camera, Vector3 eye, float range, in TsukuyomiVolumeLightResolvedSettings s)
        {
            System.Array.Clear(_volumes, 0, Count);
            Count = ClearCount = 0;
            HasAdditions = false;
            _needsNoise = s.Noise > 0 && s.Density > 0;
            if (!s.LocalVolumes || s.WeatherDensity <= 0 || TsukuyomiLocalFog.Active.Count == 0) return;
            GeometryUtility.CalculateFrustumPlanes(camera.nonJitteredProjectionMatrix * camera.worldToCameraMatrix, _planes);
            foreach (var v in TsukuyomiLocalFog.Active)
            {
                if (!v || !v.Visible(camera, _planes, eye, range, out var bounds)) continue;
                if (s.LocalMultiplier <= 0 && v.operation == TsukuyomiLocalFog.Operation.Add) continue;
                int index = Count;
                while (index > 0)
                {
                    int j = index - 1;
                    int priority = _volumes[j].priority;
                    if (priority > v.priority || (priority == v.priority && _bounds[j].x <= bounds.x)) break;
                    if (index < Limit)
                    {
                        _volumes[index] = _volumes[j];
                        _bounds[index] = _bounds[j];
                    }
                    --index;
                }
                if (index == Limit) continue;
                _volumes[index] = v;
                _bounds[index] = bounds;
                Count = Mathf.Min(Count + 1, Limit);
            }
            for (int i = 0; i < Count; i++)
            {
                _needsNoise |= s.NoiseWeight > 0 && _volumes[i].noise > 0;
                HasAdditions |= _volumes[i].operation == TsukuyomiLocalFog.Operation.Add;
                if (_volumes[i].operation == TsukuyomiLocalFog.Operation.Clear) ++ClearCount;
            }
        }

        public void Pack(ref Vector4[] values, Vector3 eye, in TsukuyomiVolumeLightResolvedSettings s)
        {
            if (Count == 0) return;
            values ??= new Vector4[Limit * TsukuyomiLocalFog.Stride];
            int clear = 0, add = ClearCount;
            for (int i = 0; i < Count; i++)
            {
                int j = _volumes[i].operation == TsukuyomiLocalFog.Operation.Clear ? clear++ : add++;
                _volumes[i].Pack(values, j * TsukuyomiLocalFog.Stride, eye, s.WeatherDensity * s.LocalMultiplier,
                    s.NoiseWeight, _bounds[i]);
            }
        }

        sealed class BakeData
        {
            public FroxelMedia Owner;
            public TextureHandle Target;
        }

        public TextureHandle Field(in FeatureGraphContext graph, RTHandle neutral, out bool enabled)
        {
            enabled = false;
            if (!_needsNoise) return graph.RenderGraph.ImportTexture(neutral);
            if (!_bake)
            {
                _bake = Resources.Load<ComputeShader>("TsukuyomiSky/FogFlow");
                if (!_bake) return graph.RenderGraph.ImportTexture(neutral);
                _kernel = _bake.FindKernel("BakeFlow");
            }
            if (!_bake.IsSupported(_kernel)) return graph.RenderGraph.ImportTexture(neutral);
            if (_tile == null)
            {
                var desc = new RenderTextureDescriptor(Size, Size, GraphicsFormat.R16G16B16A16_SFloat, 0)
                {
                    dimension = TextureDimension.Tex3D, volumeDepth = Size, enableRandomWrite = true, msaaSamples = 1
                };
                _tile = RTHandles.Alloc(desc, filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Repeat,
                    name: "Tsukuyomi Fog Flow");
            }
            if (!_tile.rt.IsCreated())
            {
                _ready = false;
                if (!_tile.rt.Create()) return graph.RenderGraph.ImportTexture(neutral);
            }
            enabled = true;
            TextureHandle tile = graph.RenderGraph.ImportTexture(_tile);
            if (_ready) return tile;
            using var pass = graph.AddCompute<BakeData>("Tsukuyomi Bake Fog Flow");
            pass.Data.Owner = this;
            pass.Data.Target = pass.Resources.UseTexture(tile, AccessFlags.WriteAll);
            pass.SetRenderFunc(static (d, ctx) =>
            {
                var owner = d.Owner;
                ctx.cmd.SetComputeTextureParam(owner._bake, owner._kernel, BakeId, d.Target);
                ctx.cmd.DispatchCompute(owner._bake, owner._kernel, Size / 4, Size / 4, Size / 4);
                owner._ready = true;
            });
            return tile;
        }

        public void Dispose()
        {
            _tile?.Release();
            _tile = null;
            _ready = false;
            System.Array.Clear(_volumes, 0, Count);
            Count = 0;
        }
    }
}
