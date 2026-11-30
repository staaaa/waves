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
        Normals = 2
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

        public uint seed;

        [Header("Geometry & IFFT")]
        [Range(0f, 2.5f)]
        public float choppiness;

        [Range(20f, 300f)]
        public float patchSize;

        public OceanFFTResolution fftResolution;

        [Range(32, 256)]
        public int meshResolution;

        [Range(1, 5)]
        public int tileCountX;

        [Range(1, 5)]
        public int tileCountZ;

        [Header("Time & Debug View")]
        [Range(0f, 3f)]
        public float timeScale;

        public bool paused;

        public OceanDebugViewMode debugViewMode;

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
                && Mathf.Approximately(directionalPower, other.directionalPower);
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
