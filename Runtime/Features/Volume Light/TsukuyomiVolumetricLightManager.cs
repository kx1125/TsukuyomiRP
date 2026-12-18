using System.Collections.Generic;
using UnityEngine;

namespace Tsukuyomi.Rendering
{
    public static class TsukuyomiVolumetricLightManager
    {
        private static readonly Dictionary<Light, TsukuyomiVolumetricAdditionalLight> Lights = new();

        public static bool TryGet(Light light, out TsukuyomiVolumetricAdditionalLight volumetricLight)
        {
            volumetricLight = null;
            if (ReferenceEquals(light, null) || !Lights.TryGetValue(light, out volumetricLight))
                return false;
            if (light && volumetricLight && volumetricLight.isActiveAndEnabled)
                return true;

            Lights.Remove(light);
            volumetricLight = null;
            return false;
        }

        public static void Register(Light light, TsukuyomiVolumetricAdditionalLight volumetricLight)
        {
            if (light == null || volumetricLight == null)
                return;

            Lights[light] = volumetricLight;
        }

        public static void Unregister(Light light, TsukuyomiVolumetricAdditionalLight volumetricLight)
        {
            if (!ReferenceEquals(light, null) && Lights.TryGetValue(light, out var current) && ReferenceEquals(current, volumetricLight))
                Lights.Remove(light);
        }
    }
}
