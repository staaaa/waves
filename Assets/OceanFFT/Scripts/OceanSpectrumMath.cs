using UnityEngine;

namespace OceanFFT
{
    public static class OceanSpectrumMath
    {
        public const float Gravity = 9.81f;

        public static float WindLength(in OceanParameters p)
        {
            return Mathf.Max(p.windSpeed * p.windSpeed / Gravity, 0.001f);
        }

        public static float ModeSpacing(in OceanParameters p)
        {
            return 2f * Mathf.PI / Mathf.Max(p.patchSize, 0.1f);
        }

        public static float PeakWaveNumber(in OceanParameters p)
        {
            return 1f / (Mathf.Sqrt(2f) * WindLength(p));
        }

        public static float Omega(float k)
        {
            return Mathf.Sqrt(Gravity * Mathf.Max(k, 0f));
        }

        public static float GeometryCutoffLength(in OceanParameters p)
        {
            float spacing = Mathf.Max(p.patchSize, 0.1f) / Mathf.Max(p.meshResolution, 1);
            return Mathf.Max(p.geometryCutoff, 0f) * spacing / Mathf.PI;
        }

        public static float Phillips(in OceanParameters p, float kLen, float cosToWind)
        {
            if (kLen < 1e-5f)
                return 0f;

            float k2 = kLen * kLen;
            float k4 = k2 * k2;
            float lw = WindLength(p);
            float kLw2 = k2 * lw * lw;

            float directional = Mathf.Pow(Mathf.Max(Mathf.Abs(cosToWind), 1e-5f), Mathf.Max(p.directionalPower, 0.1f));
            if (cosToWind < 0f)
                directional *= Mathf.Clamp01(p.oppositeWaveFactor);

            float suppression = Mathf.Max(p.smallWaveSuppression, 0.0001f);
            float smallWaveDamp = Mathf.Exp(-k2 * suppression * suppression);

            return Mathf.Max(p.amplitude, 0f) * (Mathf.Exp(-1f / Mathf.Max(kLw2, 1e-6f)) / k4) * directional * smallWaveDamp;
        }

        /// <summary>
        /// Expected RMS height: by Parseval, Var(h) = sum_k E|H(k,t)|^2 = sum_k (P(k) + P(-k)) dk^2 = 2 sum_k P(k) dk^2.
        /// </summary>
        public static void RmsHeights(in OceanParameters p, OceanSpectrumFilter filter, out float rms, out float rmsGeometry)
        {
            int n = (int)p.fftResolution;
            int half = n / 2;
            float dk = ModeSpacing(p);
            float rad = p.windDirectionDeg * Mathf.Deg2Rad;
            Vector2 wind = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            float l = GeometryCutoffLength(p);
            float l2 = l * l;

            double sum = 0.0;
            double sumGeometry = 0.0;
            for (int j = 1; j < n; j++)
            {
                int m = j - half;
                for (int i = 1; i < n; i++)
                {
                    int nn = i - half;
                    if (nn == 0 && m == 0)
                        continue;
                    if (filter != null && !filter.PassesBand(nn, m))
                        continue;

                    float kx = nn * dk;
                    float kz = m * dk;
                    float kLen = Mathf.Sqrt(kx * kx + kz * kz);
                    float cos = (kx * wind.x + kz * wind.y) / kLen;
                    double variance = Phillips(p, kLen, cos) * dk * dk;
                    sum += variance;
                    sumGeometry += variance * Mathf.Exp(-2f * kLen * kLen * l2);
                }
            }

            rms = (float)System.Math.Sqrt(2.0 * sum);
            rmsGeometry = (float)System.Math.Sqrt(2.0 * sumGeometry);
        }
    }
}
