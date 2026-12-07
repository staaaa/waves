using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OceanFFT
{
    public sealed class OceanEnvironment
    {
        private static readonly int PropEnvMap = Shader.PropertyToID("_OceanEnvMap");
        private static readonly int PropEnvParams = Shader.PropertyToID("_OceanEnvParams");
        private static readonly int PropSkyTex = Shader.PropertyToID("_Tex");
        private static readonly int PropSkyTint = Shader.PropertyToID("_Tint");
        private static readonly int PropSkyExposure = Shader.PropertyToID("_Exposure");
        private static readonly int PropSkyRotation = Shader.PropertyToID("_Rotation");

        private bool _valid;
        private Cubemap _map;
        private Material _skybox;
        private float _exposure;
        private float _rotation;

        private Light _sun;
        private Quaternion _sunRotation;
        private Color _sunColor;
        private float _sunIntensity;

        private string _warnedMissingName;

        public void Invalidate()
        {
            _valid = false;
            _sun = null;
        }

        public static Cubemap FindMap(IReadOnlyList<Cubemap> maps, string name)
        {
            if (maps == null || string.IsNullOrEmpty(name))
                return null;
            for (int i = 0; i < maps.Count; i++)
            {
                if (maps[i] != null && maps[i].name == name)
                    return maps[i];
            }
            return null;
        }

        public static Vector3 SunDirectionWS(in OceanParameters p)
        {
            float az = p.sunAzimuthDeg * Mathf.Deg2Rad;
            float el = p.sunElevationDeg * Mathf.Deg2Rad;
            Vector3 d = new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));

            if (p.sunFollowsSky)
            {
                // Skybox/Cubemap samples the texture at Ry(rot) * viewDir, so sky features appear
                // at Ry(rot)^-1 * textureDir. Apply the same inverse rotation to the sun.
                float r = p.skyRotationDeg * Mathf.Deg2Rad;
                float c = Mathf.Cos(r);
                float s = Mathf.Sin(r);
                d = new Vector3(c * d.x + s * d.z, d.y, -s * d.x + c * d.z);
            }

            return d.normalized;
        }

        public void Apply(in OceanParameters p, IReadOnlyList<Cubemap> maps, Material skyboxMaterial, Light sun)
        {
            Cubemap map = FindMap(maps, p.environmentName);
            if (map == null && !string.IsNullOrEmpty(p.environmentName) && _warnedMissingName != p.environmentName)
            {
                _warnedMissingName = p.environmentName;
                Debug.LogWarning($"[OceanEnvironment] HDRI '{p.environmentName}' not found among {maps?.Count ?? 0} cubemaps in Assets/OceanFFT/HDRIs (is it imported as a Cube texture?). Using URP default reflections.");
            }

            float exposure = Mathf.Max(p.skyExposure, 0f);
            float rotation = Mathf.Repeat(p.skyRotationDeg, 360f);

            // Water shader reads these globals every frame (cheap).
            if (map != null)
                Shader.SetGlobalTexture(PropEnvMap, map);
            Shader.SetGlobalVector(PropEnvParams, new Vector4(rotation * Mathf.Deg2Rad, exposure, map != null ? 1f : 0f, 0f));

            bool envChanged = !_valid || map != _map || skyboxMaterial != _skybox
                || !Mathf.Approximately(exposure, _exposure) || !Mathf.Approximately(rotation, _rotation);

            if (envChanged)
            {
                if (map != null && skyboxMaterial != null)
                {
                    skyboxMaterial.SetTexture(PropSkyTex, map);
                    skyboxMaterial.SetColor(PropSkyTint, new Color(0.5f, 0.5f, 0.5f, 0.5f));
                    skyboxMaterial.SetFloat(PropSkyExposure, exposure);
                    skyboxMaterial.SetFloat(PropSkyRotation, rotation);

                    RenderSettings.skybox = skyboxMaterial;
                    RenderSettings.ambientMode = AmbientMode.Skybox;
                    RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                    RenderSettings.customReflectionTexture = map;
                    DynamicGI.UpdateEnvironment();
                }

                _map = map;
                _skybox = skyboxMaterial;
                _exposure = exposure;
                _rotation = rotation;
                _valid = true;
            }

            if (sun != null)
            {
                Quaternion rot = Quaternion.LookRotation(-SunDirectionWS(p));
                bool sunChanged = sun != _sun || rot != _sunRotation || p.sunColor != _sunColor
                    || !Mathf.Approximately(p.sunIntensity, _sunIntensity);

                if (sunChanged)
                {
                    sun.transform.rotation = rot;
                    sun.color = p.sunColor;
                    sun.intensity = p.sunIntensity;
                    RenderSettings.sun = sun;

                    _sun = sun;
                    _sunRotation = rot;
                    _sunColor = p.sunColor;
                    _sunIntensity = p.sunIntensity;
                }
            }
        }
    }
}
