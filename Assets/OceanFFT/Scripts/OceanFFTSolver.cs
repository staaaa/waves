using System;
using UnityEngine;

namespace OceanFFT
{
    /// <summary>
    /// GPU Tessendorf Ocean IFFT solver executing Phillips spectrum generation,
    /// Hermitian time evolution, and 2D Cooley-Tukey inverse FFT via ComputeShader.
    /// </summary>
    public sealed class OceanFFTSolver : IDisposable
    {
        private static readonly int PropResolution = Shader.PropertyToID("_Resolution");
        private static readonly int PropLog2N = Shader.PropertyToID("_Log2N");
        private static readonly int PropStage = Shader.PropertyToID("_Stage");
        private static readonly int PropSeed = Shader.PropertyToID("_Seed");
        private static readonly int PropPatchSize = Shader.PropertyToID("_PatchSize");
        private static readonly int PropWindSpeed = Shader.PropertyToID("_WindSpeed");
        private static readonly int PropWindDirection = Shader.PropertyToID("_WindDirection");
        private static readonly int PropAmplitude = Shader.PropertyToID("_Amplitude");
        private static readonly int PropSmallWaveSuppression = Shader.PropertyToID("_SmallWaveSuppression");
        private static readonly int PropDirectionalPower = Shader.PropertyToID("_DirectionalPower");
        private static readonly int PropOppositeWaveFactor = Shader.PropertyToID("_OppositeWaveFactor");
        private static readonly int PropGeometryCutoffLength = Shader.PropertyToID("_GeometryCutoffLength");
        private static readonly int PropChoppiness = Shader.PropertyToID("_Choppiness");
        private static readonly int PropSimTime = Shader.PropertyToID("_SimTime");
        private static readonly int PropFoamThreshold = Shader.PropertyToID("_FoamThreshold");
        private static readonly int PropFoamDecay = Shader.PropertyToID("_FoamDecay");

        private static readonly int PropInitialSpectrum = Shader.PropertyToID("_InitialSpectrum");
        private static readonly int PropButterflyTex = Shader.PropertyToID("_ButterflyTex");
        private static readonly int PropInitialSpectrumRO = Shader.PropertyToID("_InitialSpectrumRO");
        private static readonly int PropButterflyTexRO = Shader.PropertyToID("_ButterflyTexRO");
        private static readonly int PropSrc0 = Shader.PropertyToID("_Src0");
        private static readonly int PropSrc1 = Shader.PropertyToID("_Src1");
        private static readonly int PropDst0 = Shader.PropertyToID("_Dst0");
        private static readonly int PropDst1 = Shader.PropertyToID("_Dst1");
        private static readonly int PropDisplacementMap = Shader.PropertyToID("_DisplacementMap");
        private static readonly int PropNormalMap = Shader.PropertyToID("_NormalMap");

        private readonly ComputeShader _compute;
        private readonly int _kernelInitialSpectrum;
        private readonly int _kernelButterfly;
        private readonly int _kernelEvolveSpectrum;
        private readonly int _kernelIfftHorizontal;
        private readonly int _kernelIfftVertical;
        private readonly int _kernelFinalize;

        private RenderTexture _initialSpectrum;
        private RenderTexture _butterflyTex;
        private readonly RenderTexture[] _fft0 = new RenderTexture[2];
        private readonly RenderTexture[] _fft1 = new RenderTexture[2];

        private int _allocatedResolution;
        private int _log2N;

        public RenderTexture DisplacementMap { get; private set; }
        public RenderTexture NormalMap { get; private set; }
        public int Resolution => _allocatedResolution;

        public OceanFFTSolver(ComputeShader computeShader)
        {
            _compute = computeShader ?? throw new ArgumentNullException(nameof(computeShader));
            _kernelInitialSpectrum = _compute.FindKernel("ComputeInitialSpectrum");
            _kernelButterfly = _compute.FindKernel("ComputeButterfly");
            _kernelEvolveSpectrum = _compute.FindKernel("EvolveSpectrum");
            _kernelIfftHorizontal = _compute.FindKernel("IFFTHorizontal");
            _kernelIfftVertical = _compute.FindKernel("IFFTVertical");
            _kernelFinalize = _compute.FindKernel("FinalizeTextures");
        }

        public void EnsureTextures(int resolution)
        {
            if (_allocatedResolution == resolution && DisplacementMap != null && NormalMap != null)
                return;

            ReleaseTextures();

            _allocatedResolution = resolution;
            _log2N = Mathf.RoundToInt(Mathf.Log(resolution, 2f));

            RenderTextureFormat rgOrArgb = SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.RGFloat)
                ? RenderTextureFormat.RGFloat
                : RenderTextureFormat.ARGBFloat;

            _initialSpectrum = CreateRT(resolution, resolution, RenderTextureFormat.ARGBFloat, FilterMode.Point, TextureWrapMode.Clamp, "Ocean_H0");
            _butterflyTex = CreateRT(_log2N, resolution, RenderTextureFormat.ARGBFloat, FilterMode.Point, TextureWrapMode.Clamp, "Ocean_Butterfly");

            for (int i = 0; i < 2; i++)
            {
                _fft0[i] = CreateRT(resolution, resolution, RenderTextureFormat.ARGBFloat, FilterMode.Point, TextureWrapMode.Clamp, $"Ocean_FFT0_{i}");
                _fft1[i] = CreateRT(resolution, resolution, rgOrArgb, FilterMode.Point, TextureWrapMode.Clamp, $"Ocean_FFT1_{i}");
            }

            DisplacementMap = CreateRT(resolution, resolution, RenderTextureFormat.ARGBFloat, FilterMode.Bilinear, TextureWrapMode.Repeat, "Ocean_Displacement");
            NormalMap = CreateRT(resolution, resolution, RenderTextureFormat.ARGBFloat, FilterMode.Bilinear, TextureWrapMode.Repeat, "Ocean_Normals");

            ComputeButterflyTexture();
        }

        public void RebuildInitialSpectrum(in OceanParameters parameters)
        {
            int resolution = (int)parameters.fftResolution;
            EnsureTextures(resolution);

            float rad = parameters.windDirectionDeg * Mathf.Deg2Rad;
            Vector2 windDir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)).normalized;

            _compute.SetInt(PropResolution, resolution);
            _compute.SetInt(PropSeed, (int)parameters.seed);
            _compute.SetFloat(PropPatchSize, Mathf.Max(parameters.patchSize, 0.1f));
            _compute.SetFloat(PropWindSpeed, Mathf.Max(parameters.windSpeed, 0.1f));
            _compute.SetVector(PropWindDirection, windDir);
            _compute.SetFloat(PropAmplitude, Mathf.Max(parameters.amplitude, 0f));
            _compute.SetFloat(PropSmallWaveSuppression, Mathf.Max(parameters.smallWaveSuppression, 0.0001f));
            _compute.SetFloat(PropDirectionalPower, Mathf.Max(parameters.directionalPower, 0.1f));
            _compute.SetFloat(PropOppositeWaveFactor, Mathf.Clamp01(parameters.oppositeWaveFactor));

            _compute.SetTexture(_kernelInitialSpectrum, PropInitialSpectrum, _initialSpectrum);

            int groups = Mathf.CeilToInt(resolution / 8f);
            _compute.Dispatch(_kernelInitialSpectrum, groups, groups, 1);
        }

        /// <param name="foamDecay">Multiplier applied to last frame's foam (0 = no persistence, 1 = never fades).</param>
        public void Evaluate(in OceanParameters parameters, float simTime, float foamDecay)
        {
            int resolution = (int)parameters.fftResolution;
            EnsureTextures(resolution);

            int groups = Mathf.CeilToInt(resolution / 8f);

            _compute.SetInt(PropResolution, resolution);
            _compute.SetInt(PropLog2N, _log2N);
            _compute.SetFloat(PropPatchSize, Mathf.Max(parameters.patchSize, 0.1f));
            _compute.SetFloat(PropChoppiness, parameters.choppiness);
            _compute.SetFloat(PropSimTime, simTime);
            _compute.SetFloat(PropFoamThreshold, parameters.foamThreshold);
            _compute.SetFloat(PropFoamDecay, Mathf.Clamp01(foamDecay));

            // Gaussian low-pass length for displacement: exp(-k^2 l^2) with l = c * spacing / PI,
            // so at the mesh Nyquist wavenumber (PI / spacing) the mask is exp(-c^2).
            float vertexSpacing = Mathf.Max(parameters.patchSize, 0.1f) / Mathf.Max(parameters.meshResolution, 1);
            _compute.SetFloat(PropGeometryCutoffLength, Mathf.Max(parameters.geometryCutoff, 0f) * vertexSpacing / Mathf.PI);

            // 1. Evolve spectrum h_tilde(k, t) + pack Dx+iDz and Sx+iSz
            _compute.SetTexture(_kernelEvolveSpectrum, PropInitialSpectrumRO, _initialSpectrum);
            _compute.SetTexture(_kernelEvolveSpectrum, PropDst0, _fft0[0]);
            _compute.SetTexture(_kernelEvolveSpectrum, PropDst1, _fft1[0]);
            _compute.Dispatch(_kernelEvolveSpectrum, groups, groups, 1);

            int ping = 0;

            // 2. Horizontal Cooley-Tukey IFFT passes
            _compute.SetTexture(_kernelIfftHorizontal, PropButterflyTexRO, _butterflyTex);
            for (int stage = 0; stage < _log2N; stage++)
            {
                int dst = 1 - ping;
                _compute.SetInt(PropStage, stage);
                _compute.SetTexture(_kernelIfftHorizontal, PropSrc0, _fft0[ping]);
                _compute.SetTexture(_kernelIfftHorizontal, PropSrc1, _fft1[ping]);
                _compute.SetTexture(_kernelIfftHorizontal, PropDst0, _fft0[dst]);
                _compute.SetTexture(_kernelIfftHorizontal, PropDst1, _fft1[dst]);
                _compute.Dispatch(_kernelIfftHorizontal, groups, groups, 1);
                ping = dst;
            }

            // 3. Vertical Cooley-Tukey IFFT passes
            _compute.SetTexture(_kernelIfftVertical, PropButterflyTexRO, _butterflyTex);
            for (int stage = 0; stage < _log2N; stage++)
            {
                int dst = 1 - ping;
                _compute.SetInt(PropStage, stage);
                _compute.SetTexture(_kernelIfftVertical, PropSrc0, _fft0[ping]);
                _compute.SetTexture(_kernelIfftVertical, PropSrc1, _fft1[ping]);
                _compute.SetTexture(_kernelIfftVertical, PropDst0, _fft0[dst]);
                _compute.SetTexture(_kernelIfftVertical, PropDst1, _fft1[dst]);
                _compute.Dispatch(_kernelIfftVertical, groups, groups, 1);
                ping = dst;
            }

            // 4. Sign permutation (-1)^(x+y) & pack Displacement / Normal textures
            _compute.SetTexture(_kernelFinalize, PropSrc0, _fft0[ping]);
            _compute.SetTexture(_kernelFinalize, PropSrc1, _fft1[ping]);
            _compute.SetTexture(_kernelFinalize, PropDisplacementMap, DisplacementMap);
            _compute.SetTexture(_kernelFinalize, PropNormalMap, NormalMap);
            _compute.Dispatch(_kernelFinalize, groups, groups, 1);
        }

        private void ComputeButterflyTexture()
        {
            _compute.SetInt(PropResolution, _allocatedResolution);
            _compute.SetInt(PropLog2N, _log2N);
            _compute.SetTexture(_kernelButterfly, PropButterflyTex, _butterflyTex);

            int groupsX = Mathf.CeilToInt(_log2N / 8f);
            int groupsY = Mathf.CeilToInt(_allocatedResolution / 8f);
            _compute.Dispatch(_kernelButterfly, groupsX, groupsY, 1);
        }

        private static RenderTexture CreateRT(int width, int height, RenderTextureFormat format, FilterMode filter, TextureWrapMode wrap, string name)
        {
            RenderTexture rt = new RenderTexture(width, height, 0, format, RenderTextureReadWrite.Linear)
            {
                name = name,
                enableRandomWrite = true,
                useMipMap = false,
                autoGenerateMips = false,
                filterMode = filter,
                wrapMode = wrap
            };
            rt.Create();

            // Foam persists in NormalMap.w across frames, so start from a defined (zero) state.
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = prev;
            return rt;
        }

        private void ReleaseTextures()
        {
            ReleaseRT(ref _initialSpectrum);
            ReleaseRT(ref _butterflyTex);
            for (int i = 0; i < 2; i++)
            {
                ReleaseRT(ref _fft0[i]);
                ReleaseRT(ref _fft1[i]);
            }

            RenderTexture disp = DisplacementMap;
            DisplacementMap = null;
            ReleaseRT(ref disp);

            RenderTexture norm = NormalMap;
            NormalMap = null;
            ReleaseRT(ref norm);

            _allocatedResolution = 0;
            _log2N = 0;
        }

        private static void ReleaseRT(ref RenderTexture rt)
        {
            if (rt == null)
                return;

            rt.Release();
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(rt);
            else
                UnityEngine.Object.DestroyImmediate(rt);

            rt = null;
        }

        public void Dispose()
        {
            ReleaseTextures();
        }
    }
}
