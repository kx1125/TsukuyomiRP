using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering.Editor.ShaderGUI
{
    public sealed class TsukuyomiWaterShaderGUI : UnityEditor.ShaderGUI
    {
        public override void ValidateMaterial(Material material)
        {
            int inputs = Mathf.Clamp(Mathf.RoundToInt(material.GetFloat("_WaterInputs")), 0, 3);
            CoreUtils.SetKeyword(material, "_WATER_COLOR_DEPTH", inputs == 1);
            CoreUtils.SetKeyword(material, "_WATER_COLOR_ONLY", inputs == 2);
            CoreUtils.SetKeyword(material, "_WATER_SURFACE_ONLY", inputs == 3);
            CoreUtils.SetKeyword(material, "_WATER_SHADOW_TINT", material.GetFloat("_ShadowTintEnabled") > 0.5f);
            CoreUtils.SetKeyword(material, "_WATER_VERTEX_WAVES", material.GetFloat("_VertexWaves") > 0.5f);
            CoreUtils.SetKeyword(material, "_CAUSTICS_ON", inputs < 2 && material.GetFloat("_CausticsEnabled") > 0.5f);

            // A manually selected queue takes precedence until reset to From Shader.
            int previous = Mathf.RoundToInt(material.GetFloat("_WaterLastQueue"));
            if (material.rawRenderQueue != -1 && material.rawRenderQueue != previous)
                return;

            int offset = Mathf.Clamp(Mathf.RoundToInt(material.GetFloat("_QueueOffset")), -50, 50);
            int queue = offset == 0 ? -1 : (int)RenderQueue.Transparent + offset;
            if (material.rawRenderQueue != queue)
                material.renderQueue = queue;
            if (previous != queue)
                material.SetFloat("_WaterLastQueue", queue);
        }
    }
}
