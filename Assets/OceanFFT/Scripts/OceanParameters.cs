using System;
using UnityEngine;

namespace OceanFFT
{
    public enum OceanFFTResolution
    {
        Res64 = 64,
        Res128 = 128,
        Res256 = 256,
        Res512 = 512
    }

    public enum OceanDebugViewMode
    {
        Shaded = 0,
        Wireframe = 1,
        Normals = 2,
        Height = 3,
        Displacement = 4,
        Jacobian = 5,
        Foam = 6,
        TileUV = 7
    }

    public enum OceanPresetType
    {
        Calm,
        Moderate,
        Storm
    }

    [Serializable]
    public struct OceanParameters
    {
        [Header("Wind & Phillips Spectrum")]
        [Range(1f, 40f)]
        public float windSpeed;

        [Range(0f, 360f)]
        public float windDirectionDeg;

        [Range(0.0005f, 0.04f)]
        public float amplitude;

        [Range(0.01f, 2f)]
        public float smallWaveSuppression;

        [Range(1f, 8f)]
        public float directionalPower;

        [Tooltip("Energy multiplier for waves travelling against the wind. 1 = symmetric (standing-wave peaks), ~0.07 = Tessendorf suggestion, 0 = none.")]
        [Range(0f, 1f)]
        public float oppositeWaveFactor;

        public uint seed;

        [Header("Geometry & IFFT")]
        [Range(0f, 2.5f)]
        public float choppiness;

        [Range(20f, 300f)]
        public float patchSize;

        [Tooltip("Low-pass on geometric displacement relative to mesh vertex spacing (1 = falls to 1/e at the mesh Nyquist wavelength). Normals keep full detail. 0 = off.")]
        [Range(0f, 4f)]
        public float geometryCutoff;

        public OceanFFTResolution fftResolution;

        [Range(32, 256)]
        public int meshResolution;

        [Range(1, 20)]
        public int tileCountX;

        [Range(1, 20)]
        public int tileCountZ;

        [Header("Water Color")]
        [Tooltip("Main water body color.")]
        public Color waterColor;

        [Tooltip("Second shade, shown where light scatters through thin wave crests.")]
        public Color secondaryColor;

        [Header("Foam")]
        public Color foamColor;

        [Range(0f, 1f)]
        public float foamIntensity;

        [Tooltip("Foam appears where the surface Jacobian (horizontal compression) drops below this value. 1 = any compression, lower = only sharp crests. Requires choppiness > 0.")]
        [Range(0f, 1.5f)]
        public float foamThreshold;

        [Tooltip("Seconds for foam to fade after the crest passes. 0 = no trail.")]
        [Range(0f, 5f)]
        public float foamLifetime;

        [Header("Sky & Sun")]
        [Tooltip("Name of the HDRI cubemap used for skybox, ambient light and water reflections.")]
        public string environmentName;

        [Range(0f, 4f)]
        public float skyExposure;

        [Range(0f, 360f)]
        public float skyRotationDeg;

        [Range(0f, 360f)]
        public float sunAzimuthDeg;

        [Range(-10f, 90f)]
        public float sunElevationDeg;

        public Color sunColor;

        [Range(0f, 8f)]
        public float sunIntensity;

        [Tooltip("Rotate the sun together with the sky, so a sun aligned with the HDRI stays aligned.")]
        public bool sunFollowsSky;

        [Header("Time & Debug View")]
        [Tooltip("Simulation speed. Negative = time runs backwards (H(k,t) is analytic in t).")]
        [Range(-3f, 3f)]
        public float timeScale;

        public bool paused;

        public OceanDebugViewMode debugViewMode;

        public static readonly Color DefaultWaterColor = new Color(0.305f, 0.538f, 0.726f, 1f);
        public static readonly Color DefaultSecondaryColor = new Color(0.16f, 0.64f, 0.58f, 1f); // oceanic aquamarine
        public static readonly Color DefaultFoamColor = new Color(0.93f, 0.96f, 0.97f, 1f);
        public static readonly Color DefaultSunColor = new Color(1f, 0.96f, 0.9f, 1f);
        public const string DefaultEnvironmentName = "belfast_sunset_puresky_2k";

        public static OceanParameters Default => CreatePreset(OceanPresetType.Moderate);

        public static OceanParameters CreatePreset(OceanPresetType preset)
        {
            OceanParameters p = new OceanParameters
            {
                seed = 42u,
                fftResolution = OceanFFTResolution.Res256,
                meshResolution = 128,
                tileCountX = 3,
                tileCountZ = 3,
                timeScale = 1f,
                paused = false,
                oppositeWaveFactor = 0.07f,
                geometryCutoff = 1.5f,
                waterColor = DefaultWaterColor,
                secondaryColor = DefaultSecondaryColor,
                foamColor = DefaultFoamColor,
                foamIntensity = 0.85f,
                foamThreshold = 0.8f,
                foamLifetime = 1.2f,
                environmentName = DefaultEnvironmentName,
                skyExposure = 1f,
                skyRotationDeg = 0f,
                sunAzimuthDeg = 135f,
                sunElevationDeg = 35f,
                sunColor = DefaultSunColor,
                sunIntensity = 2f,
                sunFollowsSky = true,
                debugViewMode = OceanDebugViewMode.Shaded
            };

            switch (preset)
            {
                case OceanPresetType.Calm:
                    p.windSpeed = 5f;
                    p.windDirectionDeg = 25f;
                    p.amplitude = 0.005f;
                    p.smallWaveSuppression = 0.12f;
                    p.directionalPower = 2.0f;
                    p.choppiness = 0.6f;
                    p.patchSize = 70f;
                    break;

                case OceanPresetType.Moderate:
                    p.windSpeed = 13f;
                    p.windDirectionDeg = 40f;
                    p.amplitude = 0.008f;
                    p.smallWaveSuppression = 0.15f;
                    p.directionalPower = 2.5f;
                    p.choppiness = 1.2f;
                    p.patchSize = 100f;
                    break;

                case OceanPresetType.Storm:
                    p.windSpeed = 28f;
                    p.windDirectionDeg = 55f;
                    p.amplitude = 0.013f;
                    p.smallWaveSuppression = 0.20f;
                    p.directionalPower = 3.5f;
                    p.choppiness = 1.75f;
                    p.patchSize = 160f;
                    break;
            }

            return p;
        }

        public void ApplyPresetWaveSettings(OceanPresetType preset)
        {
            OceanParameters presetValues = CreatePreset(preset);
            windSpeed = presetValues.windSpeed;
            windDirectionDeg = presetValues.windDirectionDeg;
            amplitude = presetValues.amplitude;
            smallWaveSuppression = presetValues.smallWaveSuppression;
            directionalPower = presetValues.directionalPower;
            oppositeWaveFactor = presetValues.oppositeWaveFactor;
            choppiness = presetValues.choppiness;
            patchSize = presetValues.patchSize;
        }

        public float EstimateMaxWaveHeight()
        {
            // Approximate RMS wave height from Phillips spectrum: sigma_h ~ sqrt(A/2) * (V^2 / g)
            float lw = (windSpeed * windSpeed) / 9.81f;
            float rms = Mathf.Sqrt(Mathf.Max(amplitude, 0.0001f) * 0.5f) * lw;
            return Mathf.Max(2f, rms * 4.5f);
        }

        public bool SpectrumEquals(in OceanParameters other)
        {
            return fftResolution == other.fftResolution
                && seed == other.seed
                && Mathf.Approximately(patchSize, other.patchSize)
                && Mathf.Approximately(windSpeed, other.windSpeed)
                && Mathf.Approximately(windDirectionDeg, other.windDirectionDeg)
                && Mathf.Approximately(amplitude, other.amplitude)
                && Mathf.Approximately(smallWaveSuppression, other.smallWaveSuppression)
                && Mathf.Approximately(directionalPower, other.directionalPower)
                && Mathf.Approximately(oppositeWaveFactor, other.oppositeWaveFactor);
        }

        public bool MeshEquals(in OceanParameters other)
        {
            return meshResolution == other.meshResolution
                && Mathf.Approximately(patchSize, other.patchSize)
                && tileCountX == other.tileCountX
                && tileCountZ == other.tileCountZ;
        }
    }
}
