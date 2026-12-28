using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace Tsukuyomi.Rendering
{
    // Shared by the main sky, planar reflection and environment capture in this camera's graph only.
    internal sealed class SkyFrame : ContextItem
    {
        public TextureHandle Sky, Clouds, Aerial, AirRGB;
        public TextureHandle MirrorColor, MirrorDepth;
        public TextureHandle Low, Middle, Ice, Noise, Irradiance;
        public Vector4 LightGrid;
        public bool LampsChanged;
        public float SceneShadowReach;
        static readonly int FlightTint = Shader.PropertyToID("_TsFlightTint");
        public bool HasDepthEffect => Aerial.IsValid() || Low.IsValid();
        public Material Material;
        internal static readonly int FlightId = Shader.PropertyToID("_TsFlightParams");
        internal static readonly int LowId = Shader.PropertyToID("_TsFlightLow");
        internal static readonly int MiddleId = Shader.PropertyToID("_TsFlightMiddle");
        internal static readonly int IceId = Shader.PropertyToID("_TsFlightIce");
        internal static readonly int NoiseId = Shader.PropertyToID("_TsFlightNoise");
        static readonly int CloudId = Shader.PropertyToID("_SkyCloud");
        static readonly int ShapeId = Shader.PropertyToID("_SkyCloudShape");
        static readonly int WindId = Shader.PropertyToID("_SkyWind");
        static readonly int DeckId = Shader.PropertyToID("_SkyDeck");
        static readonly int StyleId = Shader.PropertyToID("_SkyDeckStyle");
        static readonly int DriftId = Shader.PropertyToID("_SkyDrift");
        public SkyParameters State;
        public Color DirectSun, DirectMoon;
        readonly MaterialPropertyBlock _block = new();
        static readonly int HasClouds = Shader.PropertyToID("_SkyHasClouds");
        static readonly int CloudPixelSize = Shader.PropertyToID("_SkyCloudPixelSize");
        static readonly int Sunlight = Shader.PropertyToID("_SkySunlight");
        static readonly int Moonlight = Shader.PropertyToID("_SkyMoonlight");
        static readonly int Depth = Shader.PropertyToID("_CameraDepthTexture");

        public override void Reset()
        {
            Sky = Clouds = Aerial = AirRGB = MirrorColor = MirrorDepth = default;
            Low = Middle = Ice = Noise = Irradiance = default;
            LightGrid = Vector4.zero;
            LampsChanged = false;
            SceneShadowReach = 0;
            Material = null;
            State = default;
            DirectSun = DirectMoon = default;
            _block.Clear();
        }

        public void Read(IRasterRenderGraphBuilder builder)
        {
            builder.UseTexture(Sky, AccessFlags.Read);
            if (Clouds.IsValid()) builder.UseTexture(Clouds, AccessFlags.Read);
        }

        public void Draw(RasterCommandBuffer cmd)
        {
            _block.Clear();
            State.Bind(_block);
            _block.SetTexture(SkyRuntime.SkyId, Sky);
            _block.SetFloat(HasClouds, Clouds.IsValid() ? (State.Flight ? 2 : 1) : 0);
            if (Clouds.IsValid())
            {
                var texture = ((RTHandle)Clouds).rt;
                _block.SetTexture(SkyRuntime.CloudsId, texture);
                _block.SetVector(CloudPixelSize, new Vector4(1f / texture.width, 1f / texture.height, 0, 0));
            }
            _block.SetVector(Sunlight, DirectSun);
            _block.SetVector(Moonlight, DirectMoon);
            cmd.DrawProcedural(Matrix4x4.identity, Material, 0, MeshTopology.Triangles, 3, 1, _block);
        }

        public void ReadDepthClouds(IRasterRenderGraphBuilder builder, bool publish)
        {
            if (!Low.IsValid()) return;
            builder.UseTexture(Low, AccessFlags.Read);
            if (Middle.IsValid()) builder.UseTexture(Middle, AccessFlags.Read);
            if (Ice.IsValid()) builder.UseTexture(Ice, AccessFlags.Read);
            builder.UseTexture(Noise, AccessFlags.Read);
            if (Irradiance.IsValid()) builder.UseTexture(Irradiance, AccessFlags.Read);
            if (!publish) return;
            builder.SetGlobalTextureAfterPass(Low, LowId);
            builder.SetGlobalTextureAfterPass(Middle.IsValid() ? Middle : Low, MiddleId);
            builder.SetGlobalTextureAfterPass(Ice.IsValid() ? Ice : Low, IceId);
            builder.SetGlobalTextureAfterPass(Noise, NoiseId);
            builder.SetGlobalTextureAfterPass(Irradiance.IsValid() ? Irradiance : Noise, SkyCloudInterior.LightId);
        }

        void Parameter(RasterCommandBuffer cmd, bool local, int id, Vector4 value)
        {
            if (local) _block.SetVector(id, value);
            else cmd.SetGlobalVector(id, value);
        }

        public void DrawAerial(RasterCommandBuffer cmd, TextureHandle depth, bool forMirror = false)
        {
            _block.Clear();
            _block.SetTexture(Depth, depth);
            if (Aerial.IsValid()) _block.SetTexture(SkyRuntime.AerialId, Aerial);
            Parameter(cmd, forMirror, SkyParameters.AerialId, Aerial.IsValid() ? State.Aerial : Vector4.zero);
            var flags = (Middle.IsValid() ? 1 : 0) + (Ice.IsValid() ? 2 : 0);
            Parameter(cmd, forMirror, FlightId, Low.IsValid()
                ? new Vector4(State.KmPerUnit, State.View.x, State.DepthSteps, flags) : Vector4.zero);
            if (Low.IsValid())
            {
                _block.SetTexture(LowId, Low);
                _block.SetTexture(MiddleId, Middle.IsValid() ? Middle : Low);
                _block.SetTexture(IceId, Ice.IsValid() ? Ice : Low);
                _block.SetTexture(NoiseId, Noise);
                _block.SetTexture(SkyCloudInterior.LightId, Irradiance.IsValid() ? Irradiance : Noise);
                Parameter(cmd, forMirror, SkyCloudInterior.GridId, LightGrid);
                Parameter(cmd, forMirror, SkyParameters.InteriorId, State.Interior);
                Parameter(cmd, forMirror, SkyParameters.IceId, State.Ice);
                if (forMirror) _block.SetFloat(SkyParameters.FibresId, State.Fibres);
                else cmd.SetGlobalFloat(SkyParameters.FibresId, State.Fibres);
                Parameter(cmd, forMirror, FlightTint, State.CloudTint);
                Parameter(cmd, forMirror, CloudId, State.Cloud);
                Parameter(cmd, forMirror, ShapeId, State.Shape);
                Parameter(cmd, forMirror, WindId, State.Wind);
                Parameter(cmd, forMirror, DeckId, State.Deck);
                Parameter(cmd, forMirror, StyleId, State.DeckStyle);
                Parameter(cmd, forMirror, DriftId, State.Drift);
            }
            if (AirRGB.IsValid())
            {
                // Multiplicative RGB, then additive in-scattering. No copy of the HDR camera target.
                _block.SetTexture(SkyRuntime.AirRGBId, AirRGB);
                cmd.DrawProcedural(Matrix4x4.identity, Material, 3, MeshTopology.Triangles, 3, 1, _block);
            }
            cmd.DrawProcedural(Matrix4x4.identity, Material, 1, MeshTopology.Triangles, 3, 1, _block);
        }
    }
}
