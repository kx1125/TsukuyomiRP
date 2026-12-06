using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tsukuyomi.Rendering
{
    /// <summary>An editable gradient and its baked, material-ready texture sub-asset.</summary>
    public sealed class GradientRamp : ScriptableObject
    {
        [SerializeField, GradientUsage(false, ColorSpace.Gamma)]
        private Gradient gradient = new()
        {
            colorKeys = new[] { new GradientColorKey(Color.black, 0f), new GradientColorKey(Color.white, 1f) }
        };

        [SerializeField, HideInInspector] private Texture2D texture;
        public Texture2D Texture => texture;
    }

    [Serializable]
    public sealed class GradientRampParameter : VolumeParameter<GradientRamp>
    {
        public GradientRampParameter(GradientRamp value, bool overrideState = false) : base(value, overrideState) { }
    }
}
