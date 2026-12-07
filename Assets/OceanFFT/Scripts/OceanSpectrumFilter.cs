using System.Collections.Generic;
using UnityEngine;

namespace OceanFFT
{
    public sealed class OceanSpectrumFilter
    {
        public const int MaxModes = 16;

        public float bandMinMode;

        public float bandMaxMode = float.MaxValue;

        public readonly List<Vector2Int> modes = new List<Vector2Int>();

        public bool keepHermitianPartner = true;

        public bool equalAmplitude = true;

        public float modeAmplitude = 1.2f;

        public bool IsolationActive => modes.Count > 0;

        public static float MaxModeRadius(int resolution)
        {
            return Mathf.Ceil(resolution * 0.5f * Mathf.Sqrt(2f));
        }

        public bool IsBandMaxOff(int resolution)
        {
            return bandMaxMode >= MaxModeRadius(resolution) - 0.01f;
        }

        public bool BandActive(int resolution)
        {
            return bandMinMode > 0.01f || !IsBandMaxOff(resolution);
        }

        public bool PassesBand(int n, int m)
        {
            float r = Mathf.Sqrt(n * n + m * m);
            return r >= bandMinMode && r <= bandMaxMode;
        }

        public bool ToggleMode(Vector2Int mode, int resolution)
        {
            int half = resolution / 2;
            if (mode == Vector2Int.zero || mode.x <= -half || mode.y <= -half || mode.x >= half || mode.y >= half)
                return false;

            int idx = modes.IndexOf(mode);
            if (idx < 0 && keepHermitianPartner)
                idx = modes.IndexOf(-mode);

            if (idx >= 0)
            {
                modes.RemoveAt(idx);
                return true;
            }

            if (modes.Count >= MaxModes)
                return false;

            modes.Add(mode);
            return true;
        }

        public void ResetBand()
        {
            bandMinMode = 0f;
            bandMaxMode = float.MaxValue;
        }

        public void ResetAll()
        {
            ResetBand();
            modes.Clear();
            keepHermitianPartner = true;
            equalAmplitude = true;
            modeAmplitude = 1.2f;
        }

        public void CopyFrom(OceanSpectrumFilter other)
        {
            if (other == null)
            {
                ResetAll();
                return;
            }

            bandMinMode = other.bandMinMode;
            bandMaxMode = other.bandMaxMode;
            modes.Clear();
            modes.AddRange(other.modes);
            keepHermitianPartner = other.keepHermitianPartner;
            equalAmplitude = other.equalAmplitude;
            modeAmplitude = other.modeAmplitude;
        }
    }
}
