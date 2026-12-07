using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace OceanFFT
{
    public enum OceanVisMode
    {
        ComplexLogPolar = 0,
        SignedScalar = 1,
        UnsignedScalar = 2,
        Vector2D = 3,
        NormalRgb = 4,
        Jacobian = 5
    }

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
        private static readonly int PropModeList = Shader.PropertyToID("_ModeList");
        private static readonly int PropModeCount = Shader.PropertyToID("_ModeCount");
        private static readonly int PropModePairing = Shader.PropertyToID("_ModePairing");
        private static readonly int PropModeEqualAmp = Shader.PropertyToID("_ModeEqualAmp");
        private static readonly int PropModeAmplitude = Shader.PropertyToID("_ModeAmplitude");
        private static readonly int PropBandMin = Shader.PropertyToID("_BandMin");
        private static readonly int PropBandMax = Shader.PropertyToID("_BandMax");
        private static readonly int PropVisSrc = Shader.PropertyToID("_VisSrc");
        private static readonly int PropVisDst = Shader.PropertyToID("_VisDst");
        private static readonly int PropVisMode = Shader.PropertyToID("_VisMode");
        private static readonly int PropVisComponent = Shader.PropertyToID("_VisComponent");
        private static readonly int PropVisRange = Shader.PropertyToID("_VisRange");
        private static readonly int PropVisCenter = Shader.PropertyToID("_VisCenter");
        private static readonly int PropVisLogMin = Shader.PropertyToID("_VisLogMin");
        private static readonly int PropVisLogMax = Shader.PropertyToID("_VisLogMax");
        private static readonly int PropVisMarkModes = Shader.PropertyToID("_VisMarkModes");
        private static readonly int PropVisGamma = Shader.PropertyToID("_VisGamma");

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

        private static readonly Vector4[] s_modeArray = new Vector4[OceanSpectrumFilter.MaxModes];

        private readonly ComputeShader _compute;
        private readonly int _kernelInitialSpectrum;
        private readonly int _kernelButterfly;
        private readonly int _kernelEvolveSpectrum;
        private readonly int _kernelIfftHorizontal;
        private readonly int _kernelIfftVertical;
        private readonly int _kernelFinalize;
        private readonly int _kernelVisualize;

        private RenderTexture _initialSpectrum;
        private RenderTexture _butterflyTex;
        private readonly RenderTexture[] _fft0 = new RenderTexture[2];
        private readonly RenderTexture[] _fft1 = new RenderTexture[2];

        // Pipeline inspector captures (allocated only while DebugCaptureEnabled).
        private RenderTexture _debugSpectrum;
        private RenderTexture _debugStage;

        private int _allocatedResolution;
        private int _log2N;

        public RenderTexture DisplacementMap { get; private set; }
        public RenderTexture NormalMap { get; private set; }
        public int Resolution => _allocatedResolution;
        public int Log2N => _log2N;

        public int IfftPassCount => 2 * _log2N;
        public RenderTexture InitialSpectrum => _initialSpectrum;
        
        public RenderTexture DebugSpectrum => _debugSpectrum;
        public RenderTexture DebugStageTexture => _debugStage;
        public bool DebugCaptureEnabled { get; set; }
        public int DebugStage { get; set; }

        public OceanFFTSolver(ComputeShader computeShader)
        {
            _compute = computeShader ?? throw new ArgumentNullException(nameof(computeShader));
            _kernelInitialSpectrum = _compute.FindKernel("ComputeInitialSpectrum");
            _kernelButterfly = _compute.FindKernel("ComputeButterfly");
            _kernelEvolveSpectrum = _compute.FindKernel("EvolveSpectrum");
            _kernelIfftHorizontal = _compute.FindKernel("IFFTHorizontal");
            _kernelIfftVertical = _compute.FindKernel("IFFTVertical");
            _kernelFinalize = _compute.FindKernel("FinalizeTextures");
            _kernelVisualize = _compute.FindKernel("VisualizeTexture");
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

        public void Evaluate(in OceanParameters parameters, float simTime, float foamDecay, OceanSpectrumFilter filter = null)
        {
            int resolution = (int)parameters.fftResolution;
            EnsureTextures(resolution);

            int groups = Mathf.CeilToInt(resolution / 8f);

            // 1. Evolve spectrum h_tilde(k, t) + pack Dx+iDz and Sx+iSz
            SetEvolveParameters(parameters, simTime, filter);
            DispatchEvolve(groups);

            bool capture = DebugCaptureEnabled && CanCopyTextures;
            if (capture)
            {
                EnsureDebugTextures();
                Graphics.CopyTexture(_fft0[0], _debugSpectrum);
                if (DebugStage <= 0)
                    Graphics.CopyTexture(_fft0[0], _debugStage);
            }

            // 2. + 3. Horizontal then vertical Cooley-Tukey IFFT passes
            int ping = RunIfftPasses(groups, capture ? DebugStage : -1);

            // 4. Sign permutation (-1)^(x+y) & pack Displacement / Normal textures
            _compute.SetFloat(PropFoamThreshold, parameters.foamThreshold);
            _compute.SetFloat(PropFoamDecay, Mathf.Clamp01(foamDecay));
            _compute.SetTexture(_kernelFinalize, PropSrc0, _fft0[ping]);
            _compute.SetTexture(_kernelFinalize, PropSrc1, _fft1[ping]);
            _compute.SetTexture(_kernelFinalize, PropDisplacementMap, DisplacementMap);
            _compute.SetTexture(_kernelFinalize, PropNormalMap, NormalMap);
            _compute.Dispatch(_kernelFinalize, groups, groups, 1);
        }

        private static bool CanCopyTextures => SystemInfo.copyTextureSupport != CopyTextureSupport.None;

        private void SetEvolveParameters(in OceanParameters parameters, float simTime, OceanSpectrumFilter filter)
        {
            int resolution = (int)parameters.fftResolution;
            _compute.SetInt(PropResolution, resolution);
            _compute.SetInt(PropLog2N, _log2N);
            _compute.SetFloat(PropPatchSize, Mathf.Max(parameters.patchSize, 0.1f));
            _compute.SetFloat(PropChoppiness, parameters.choppiness);
            _compute.SetFloat(PropSimTime, simTime);

            // Gaussian low-pass length for displacement: exp(-k^2 l^2) with l = c * spacing / PI,
            // so at the mesh Nyquist wavenumber (PI / spacing) the mask is exp(-c^2).
            float vertexSpacing = Mathf.Max(parameters.patchSize, 0.1f) / Mathf.Max(parameters.meshResolution, 1);
            _compute.SetFloat(PropGeometryCutoffLength, Mathf.Max(parameters.geometryCutoff, 0f) * vertexSpacing / Mathf.PI);

            SetFilterParameters(filter, resolution);
        }

        private void SetFilterParameters(OceanSpectrumFilter filter, int resolution)
        {
            int count = 0;
            float bandMin = 0f;
            float bandMax = 1e6f;
            bool pairing = true;
            bool equalAmp = false;
            float amplitude = 1f;

            if (filter != null)
            {
                bandMin = Mathf.Max(filter.bandMinMode, 0f);
                bandMax = filter.IsBandMaxOff(resolution) ? 1e6f : Mathf.Max(filter.bandMaxMode, 0f);
                count = Mathf.Min(filter.modes.Count, OceanSpectrumFilter.MaxModes);
                for (int i = 0; i < count; i++)
                    s_modeArray[i] = new Vector4(filter.modes[i].x, filter.modes[i].y, 0f, 0f);
                pairing = filter.keepHermitianPartner;
                equalAmp = filter.equalAmplitude;
                amplitude = Mathf.Max(filter.modeAmplitude, 0f);
            }

            for (int i = count; i < s_modeArray.Length; i++)
                s_modeArray[i] = Vector4.zero;

            _compute.SetVectorArray(PropModeList, s_modeArray);
            _compute.SetInt(PropModeCount, count);
            _compute.SetFloat(PropModePairing, pairing ? 1f : 0f);
            _compute.SetFloat(PropModeEqualAmp, equalAmp ? 1f : 0f);
            _compute.SetFloat(PropModeAmplitude, amplitude);
            _compute.SetFloat(PropBandMin, bandMin);
            _compute.SetFloat(PropBandMax, bandMax);
        }

        private void DispatchEvolve(int groups)
        {
            _compute.SetTexture(_kernelEvolveSpectrum, PropInitialSpectrumRO, _initialSpectrum);
            _compute.SetTexture(_kernelEvolveSpectrum, PropDst0, _fft0[0]);
            _compute.SetTexture(_kernelEvolveSpectrum, PropDst1, _fft1[0]);
            _compute.Dispatch(_kernelEvolveSpectrum, groups, groups, 1);
        }

        private int RunIfftPasses(int groups, int captureAfterPass)
        {
            int ping = 0;
            int pass = 0;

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
                if (++pass == captureAfterPass)
                    Graphics.CopyTexture(_fft0[ping], _debugStage);
            }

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
                if (++pass == captureAfterPass)
                    Graphics.CopyTexture(_fft0[ping], _debugStage);
            }

            return ping;
        }

        private void EnsureDebugTextures()
        {
            int n = _allocatedResolution;
            if (_debugSpectrum == null)
                _debugSpectrum = CreateRT(n, n, RenderTextureFormat.ARGBFloat, FilterMode.Point, TextureWrapMode.Clamp, "Ocean_DebugSpectrum");
            if (_debugStage == null)
                _debugStage = CreateRT(n, n, RenderTextureFormat.ARGBFloat, FilterMode.Point, TextureWrapMode.Clamp, "Ocean_DebugStage");
        }

        public void Visualize(Texture source, RenderTexture target, OceanVisMode mode, int component, float range, float center,
            float logMin, float logMax, OceanSpectrumFilter markFilter)
        {
            if (source == null || target == null || _allocatedResolution == 0)
                return;

            _compute.SetInt(PropResolution, _allocatedResolution);
            _compute.SetInt(PropVisMode, (int)mode);
            _compute.SetInt(PropVisComponent, Mathf.Clamp(component, 0, 3));
            _compute.SetFloat(PropVisRange, range);
            _compute.SetFloat(PropVisCenter, center);
            _compute.SetFloat(PropVisLogMin, logMin);
            _compute.SetFloat(PropVisLogMax, logMax);
            _compute.SetInt(PropVisMarkModes, markFilter != null ? 1 : 0);
            _compute.SetFloat(PropVisGamma, QualitySettings.activeColorSpace == ColorSpace.Linear ? 2.2f : 1f);
            SetFilterParameters(markFilter, _allocatedResolution);

            _compute.SetTexture(_kernelVisualize, PropVisSrc, source);
            _compute.SetTexture(_kernelVisualize, PropVisDst, target);
            int groups = Mathf.CeilToInt(_allocatedResolution / 8f);
            _compute.Dispatch(_kernelVisualize, groups, groups, 1);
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
            ReleaseRT(ref _debugSpectrum);
            ReleaseRT(ref _debugStage);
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
