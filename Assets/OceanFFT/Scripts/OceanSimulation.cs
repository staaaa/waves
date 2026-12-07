using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OceanFFT
{
    [ExecuteAlways]
    public class OceanSimulation : MonoBehaviour
    {
        private static readonly int PropDisplacementMap = Shader.PropertyToID("_DisplacementMap");
        private static readonly int PropNormalMap = Shader.PropertyToID("_NormalMap");
        private static readonly int PropPatchSize = Shader.PropertyToID("_PatchSize");
        private static readonly int PropMeshResolution = Shader.PropertyToID("_MeshResolution");
        private static readonly int PropDebugMode = Shader.PropertyToID("_DebugMode");
        private static readonly int PropHeightVisRange = Shader.PropertyToID("_HeightVisRange");
        private static readonly int PropBaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int PropScatterColor = Shader.PropertyToID("_ScatterColor");
        private static readonly int PropFoamColor = Shader.PropertyToID("_FoamColor");
        private static readonly int PropFoamIntensity = Shader.PropertyToID("_FoamIntensity");
        private static readonly int PropSplitSide = Shader.PropertyToID("_SplitSide");
        private static readonly int PropSplitPosition = Shader.PropertyToID("_SplitPosition");

        [Header("Assets")]
        [SerializeField] private ComputeShader fftComputeShader;
        [SerializeField] private Material oceanMaterial;

        [Header("Environment")]
        [SerializeField] private Cubemap[] environmentMaps = new Cubemap[0];
        [SerializeField] private Material skyboxMaterial;
        [SerializeField] private Light sunLight;

        [Header("Simulation Parameters")]
        [SerializeField] private OceanParameters parameters = OceanParameters.Default;

        [Tooltip("Preset stored as 'defaultPreset' in config files. Does not change the current waves by itself.")]
        [SerializeField] private OceanPresetType defaultPreset = OceanPresetType.Moderate;

        private readonly List<GameObject> _tileObjects = new List<GameObject>();
        private OceanFFTSolver _solver;
        private Mesh _tileMesh;
        private OceanParameters _appliedParameters;
        private bool _hasAppliedOnce;
        private bool _spectrumDirty = true;
        private bool _meshDirty = true;
        private bool _loggedMissingAssets;
        private float _simTime;
        private readonly OceanEnvironment _environment = new OceanEnvironment();
        private Material _fallbackSkybox;

        private readonly OceanSpectrumFilter _spectrumFilter = new OceanSpectrumFilter();
        private float _pendingTimeStep;

        private OceanParameters _parametersB;
        private bool _hasParametersB;
        private bool _splitEnabled;
        private float _splitPosition = 0.5f;
        private OceanFFTSolver _solverB;
        private Material _materialB;
        private bool _spectrumDirtyB = true;
        private bool _materialsDirty = true;
        private bool _appliedSplitState;

        public const string HdriFolder = "Assets/OceanFFT/HDRIs";
        public const string SkyboxMaterialPath = "Assets/OceanFFT/Materials/OceanSkybox.mat";

        public IReadOnlyList<Cubemap> EnvironmentMaps => environmentMaps ?? new Cubemap[0];

        public OceanParameters Parameters => parameters;
        public int VerticesPerTile => (parameters.meshResolution + 1) * (parameters.meshResolution + 1);
        public int TotalTileCount => Mathf.Max(1, parameters.tileCountX) * Mathf.Max(1, parameters.tileCountZ);
        public int TotalVertices => VerticesPerTile * TotalTileCount;
        public int TotalTriangles => parameters.meshResolution * parameters.meshResolution * 2 * TotalTileCount;
        public bool Is32BitIndexFormat => _tileMesh != null && _tileMesh.indexFormat == IndexFormat.UInt32;
        public float SimulationTime => _simTime;

        public OceanSpectrumFilter SpectrumFilter => _spectrumFilter;

        public OceanFFTSolver Solver => _solver;

        public void StepTime(float seconds)
        {
            _pendingTimeStep += seconds;
        }

        public bool HasParametersB => _hasParametersB;
        public OceanParameters ParametersB => _parametersB;

        public bool SplitScreenEnabled
        {
            get => _splitEnabled && _hasParametersB;
            set => _splitEnabled = value;
        }

        public float SplitPosition
        {
            get => _splitPosition;
            set => _splitPosition = Mathf.Clamp(value, 0.05f, 0.95f);
        }

        public void StoreParametersB()
        {
            _parametersB = parameters;
            _hasParametersB = true;
            _spectrumDirtyB = true;
        }

        public void SwapParametersAB()
        {
            if (!_hasParametersB)
                return;

            OceanParameters oldA = parameters;
            OceanParameters newA = _parametersB;
            newA.timeScale = oldA.timeScale;
            newA.paused = oldA.paused;
            newA.debugViewMode = oldA.debugViewMode;

            _parametersB = oldA;
            _spectrumDirtyB = true;
            SetParameters(newA);
        }

        public void SetAssets(ComputeShader computeShader, Material material)
        {
            fftComputeShader = computeShader;
            oceanMaterial = material;
            _spectrumDirty = true;
            _meshDirty = true;
        }

        public void SetParameters(in OceanParameters updated)
        {
            OceanParameters clamped = ClampParameters(updated);

            if (!_hasAppliedOnce || !clamped.SpectrumEquals(_appliedParameters))
                _spectrumDirty = true;

            if (!_hasAppliedOnce || !clamped.MeshEquals(_appliedParameters))
                _meshDirty = true;

            parameters = clamped;
        }

        public void ApplyPreset(OceanPresetType preset)
        {
            OceanParameters next = parameters;
            next.ApplyPresetWaveSettings(preset);
            SetParameters(next);
        }

        public void ResetSimulationTime()
        {
            _simTime = 0f;
        }

        public OceanPresetType DefaultPreset
        {
            get => defaultPreset;
            set => defaultPreset = value;
        }

        public bool LoadConfig(string fileName, out string message)
        {
            if (!OceanConfig.TryLoad(fileName, out OceanPresetType preset, out OceanParameters loaded, out message))
                return false;

            defaultPreset = preset;
            SetParameters(loaded);
            return true;
        }

        /// <summary>Saves current parameters plus defaultPreset. Never throws.</summary>
        public bool SaveConfig(string fileName, out string message)
        {
            return OceanConfig.TrySave(fileName, defaultPreset, parameters, out message);
        }

        private void Awake()
        {
            // Play mode only: do not clobber inspector values in edit mode.
            if (!Application.isPlaying)
                return;

            if (OceanConfig.Exists(OceanConfig.DefaultFileName))
            {
                if (LoadConfig(OceanConfig.DefaultFileName, out string msg))
                    Debug.Log($"[OceanConfig] {msg}");
                else
                    Debug.LogWarning($"[OceanConfig] {msg}");
            }
            else
            {
                defaultPreset = OceanConfig.FallbackPreset;
                ApplyPreset(OceanConfig.FallbackPreset);
            }
        }

        private void OnEnable()
        {
            ResolveMissingAssets();
            _environment.Invalidate();
            parameters = ClampParameters(parameters);
            _hasAppliedOnce = false;
            _spectrumDirty = true;
            _meshDirty = true;
            InitializeAndStep(0f);

            if (Application.isPlaying)
            {
                Debug.Log($"[OceanSimulation] Active: compute={(fftComputeShader != null ? fftComputeShader.name : "NULL")}, mat={(oceanMaterial != null ? oceanMaterial.name : "NULL")}, tiles={_tileObjects.Count}, vtxPerTile={VerticesPerTile}");
            }
        }

        private void ResolveMissingAssets()
        {
#if UNITY_EDITOR
            if (fftComputeShader == null)
                fftComputeShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/OceanFFT/Shaders/OceanFFT.compute");
            if (oceanMaterial == null)
                oceanMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/OceanFFT/Materials/OceanSurface.mat");

            RefreshEnvironmentMapsFromFolder();

            if (skyboxMaterial == null)
            {
                skyboxMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(SkyboxMaterialPath);
                if (skyboxMaterial == null)
                    UnityEditor.EditorApplication.delayCall += CreateSkyboxMaterialAsset;
            }
#endif
            if (skyboxMaterial == null && _fallbackSkybox == null)
            {
                Shader skyShader = Shader.Find("Skybox/Cubemap");
                if (skyShader != null)
                    _fallbackSkybox = new Material(skyShader) { name = "OceanSkybox (runtime)", hideFlags = HideFlags.DontSave };
            }

            if (sunLight == null)
                sunLight = FindSunLight();
            if (oceanMaterial == null)
            {
                Shader s = Shader.Find("OceanFFT/OceanSurface");
                if (s != null)
                    oceanMaterial = new Material(s);
            }
        }

        private static Light FindSunLight()
        {
            if (RenderSettings.sun != null)
                return RenderSettings.sun;

            Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional)
                    return lights[i];
            }
            return null;
        }

#if UNITY_EDITOR
        private void RefreshEnvironmentMapsFromFolder()
        {
            if (!UnityEditor.AssetDatabase.IsValidFolder(HdriFolder))
                return;

            string[] guids = UnityEditor.AssetDatabase.FindAssets("t:Cubemap", new[] { HdriFolder });
            List<Cubemap> found = new List<Cubemap>(guids.Length);
            for (int i = 0; i < guids.Length; i++)
            {
                Cubemap cube = UnityEditor.AssetDatabase.LoadAssetAtPath<Cubemap>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[i]));
                if (cube != null)
                    found.Add(cube);
            }
            found.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

            bool same = environmentMaps != null && environmentMaps.Length == found.Count;
            for (int i = 0; same && i < found.Count; i++)
                same = environmentMaps[i] == found[i];

            if (!same)
            {
                environmentMaps = found.ToArray();
                UnityEditor.EditorUtility.SetDirty(this);
            }
        }

        private void CreateSkyboxMaterialAsset()
        {
            if (this == null || skyboxMaterial != null)
                return;

            Material mat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(SkyboxMaterialPath);
            if (mat == null)
            {
                Shader skyShader = Shader.Find("Skybox/Cubemap");
                if (skyShader == null)
                {
                    Debug.LogWarning("[OceanEnvironment] Shader 'Skybox/Cubemap' not found; cannot create skybox material.");
                    return;
                }
                mat = new Material(skyShader) { name = "OceanSkybox" };
                UnityEditor.AssetDatabase.CreateAsset(mat, SkyboxMaterialPath);
                UnityEditor.AssetDatabase.SaveAssets();
            }

            skyboxMaterial = mat;
            UnityEditor.EditorUtility.SetDirty(this);
            _environment.Invalidate();
        }
#endif

        private void OnValidate()
        {
            parameters = ClampParameters(parameters);
            _spectrumDirty = true;
            _meshDirty = true;
        }

        private void Update()
        {
            float dt = Application.isPlaying ? Time.deltaTime : 0f;
            float simDt = parameters.paused ? 0f : dt * parameters.timeScale;
            if (_pendingTimeStep != 0f)
            {
                simDt += _pendingTimeStep;
                _pendingTimeStep = 0f;
            }
            _simTime += simDt;

            InitializeAndStep(simDt);
        }

        private void OnDisable()
        {
            CleanupResources();
        }

        private void OnDestroy()
        {
            CleanupResources();
        }

        private void InitializeAndStep(float simDt)
        {
            if (fftComputeShader == null || oceanMaterial == null)
            {
                if (Application.isPlaying && !_loggedMissingAssets)
                {
                    _loggedMissingAssets = true;
                    Debug.LogError($"[OceanSimulation] Missing assets! compute={(fftComputeShader != null)}, material={(oceanMaterial != null)}");
                }
                return;
            }

            if (_solver == null)
                _solver = new OceanFFTSolver(fftComputeShader);

            if (_spectrumDirty || !_hasAppliedOnce)
            {
                _solver.RebuildInitialSpectrum(parameters);
                _spectrumDirty = false;
            }

            if (_meshDirty || _tileMesh == null || !_hasAppliedOnce)
            {
                RebuildMeshAndTiles();
                _meshDirty = false;
            }
            else
            {
                ComputeBoundsExtents(out float maxH, out float maxHorizontal);
                OceanMeshGenerator.UpdateMeshBounds(_tileMesh, parameters.patchSize, maxH, maxHorizontal);
            }

            bool split = SplitScreenEnabled;

            _solver.Evaluate(parameters, _simTime, ComputeFoamDecay(simDt, parameters.foamLifetime), _spectrumFilter);
            BindMaterialProperties(oceanMaterial, _solver, parameters, split ? 1 : 0);

            if (split)
                StepSolverB(simDt);
            else
                ReleaseSolverB();

            UpdateRendererMaterials(split);
            _environment.Apply(parameters, EnvironmentMaps, skyboxMaterial != null ? skyboxMaterial : _fallbackSkybox, sunLight);

            _appliedParameters = parameters;
            _hasAppliedOnce = true;
        }

        private void StepSolverB(float simDt)
        {
            if (_solverB == null)
            {
                _solverB = new OceanFFTSolver(fftComputeShader);
                _spectrumDirtyB = true;
            }

            if (_materialB == null)
            {
                _materialB = new Material(oceanMaterial) { name = "OceanSurface (B)", hideFlags = HideFlags.DontSave };
                // Only A casts shadows, otherwise both wave fields would land in the shadow map.
                _materialB.SetShaderPassEnabled("ShadowCaster", false);
                _materialsDirty = true;
            }

            if (_spectrumDirtyB)
            {
                _solverB.RebuildInitialSpectrum(_parametersB);
                _spectrumDirtyB = false;
            }

            _solverB.Evaluate(_parametersB, _simTime, ComputeFoamDecay(simDt, _parametersB.foamLifetime));
            BindMaterialProperties(_materialB, _solverB, _parametersB, 2);
        }

        private void ReleaseSolverB()
        {
            if (_solverB == null)
                return;

            _solverB.Dispose();
            _solverB = null;
            _spectrumDirtyB = true;
        }

        private void UpdateRendererMaterials(bool split)
        {
            bool useB = split && _materialB != null;
            if (!_materialsDirty && useB == _appliedSplitState)
                return;

            Material[] mats = useB ? new[] { oceanMaterial, _materialB } : new[] { oceanMaterial };
            for (int i = 0; i < _tileObjects.Count; i++)
            {
                if (_tileObjects[i] == null)
                    continue;
                MeshRenderer mr = _tileObjects[i].GetComponent<MeshRenderer>();
                if (mr != null)
                    mr.sharedMaterials = mats;
            }

            _appliedSplitState = useB;
            _materialsDirty = false;
        }

        private void ComputeBoundsExtents(out float maxHeight, out float maxHorizontal)
        {
            maxHeight = parameters.EstimateMaxWaveHeight();
            maxHorizontal = maxHeight * parameters.choppiness;
            if (SplitScreenEnabled)
            {
                float hB = _parametersB.EstimateMaxWaveHeight();
                maxHeight = Mathf.Max(maxHeight, hB);
                maxHorizontal = Mathf.Max(maxHorizontal, hB * _parametersB.choppiness);
            }

            // Isolated modes can be scaled far above the spectrum's natural height.
            if (_spectrumFilter.IsolationActive && _spectrumFilter.equalAmplitude)
                maxHeight = Mathf.Max(maxHeight, _spectrumFilter.modeAmplitude * 1.5f);
        }

        private static float ComputeFoamDecay(float simDt, float foamLifetime)
        {
            // Outside play mode nothing advances, so keep foam instantaneous (no stale trails after edits).
            if (!Application.isPlaying || foamLifetime <= 0f)
                return 0f;
            // Paused (or time scale 0): keep the foam as it is.
            if (Mathf.Approximately(simDt, 0f))
                return 1f;
            // Abs: when time runs backwards foam still fades instead of growing.
            return Mathf.Exp(-Mathf.Abs(simDt) / foamLifetime);
        }

        private void RebuildMeshAndTiles()
        {
            ComputeBoundsExtents(out float maxH, out float maxHorizontal);
            _tileMesh = OceanMeshGenerator.BuildTileMesh(
                parameters.meshResolution,
                parameters.patchSize,
                maxH,
                maxHorizontal,
                _tileMesh
            );

            ClearTileObjects();

            int countX = Mathf.Max(1, parameters.tileCountX);
            int countZ = Mathf.Max(1, parameters.tileCountZ);
            float patch = parameters.patchSize;
            float offsetX = (countX - 1) * 0.5f * patch;
            float offsetZ = (countZ - 1) * 0.5f * patch;

            for (int z = 0; z < countZ; z++)
            {
                for (int x = 0; x < countX; x++)
                {
                    GameObject tileGo = new GameObject($"OceanTile_{x}_{z}");
                    tileGo.hideFlags = HideFlags.DontSave;
                    tileGo.transform.SetParent(transform, false);
                    tileGo.transform.localPosition = new Vector3(x * patch - offsetX, 0f, z * patch - offsetZ);
                    tileGo.transform.localRotation = Quaternion.identity;
                    tileGo.transform.localScale = Vector3.one;

                    MeshFilter mf = tileGo.AddComponent<MeshFilter>();
                    mf.sharedMesh = _tileMesh;

                    MeshRenderer mr = tileGo.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = oceanMaterial;
                    mr.shadowCastingMode = ShadowCastingMode.On;
                    mr.receiveShadows = true;

                    _tileObjects.Add(tileGo);
                }
            }

            _materialsDirty = true;
        }

        private void BindMaterialProperties(Material material, OceanFFTSolver solver, in OceanParameters p, int splitSide)
        {
            if (material == null || solver == null)
                return;

            material.SetTexture(PropDisplacementMap, solver.DisplacementMap);
            material.SetTexture(PropNormalMap, solver.NormalMap);
            material.SetFloat(PropPatchSize, Mathf.Max(p.patchSize, 0.1f));
            // The mesh is always built from A, also when B is drawn on it.
            material.SetFloat(PropMeshResolution, parameters.meshResolution);
            // The view mode is shared, so both halves of a split screen show the same visualization.
            material.SetInt(PropDebugMode, (int)parameters.debugViewMode);
            material.SetFloat(PropHeightVisRange, Mathf.Max(p.EstimateMaxWaveHeight() * 0.65f, 1f));
            material.SetColor(PropBaseColor, p.waterColor);
            material.SetColor(PropScatterColor, p.secondaryColor);
            material.SetColor(PropFoamColor, p.foamColor);
            material.SetFloat(PropFoamIntensity, p.foamIntensity);
            material.SetFloat(PropSplitSide, splitSide);
            material.SetFloat(PropSplitPosition, _splitPosition);
        }

        private void ClearTileObjects()
        {
            for (int i = 0; i < _tileObjects.Count; i++)
            {
                DestroyObjectSafe(_tileObjects[i]);
            }
            _tileObjects.Clear();

            // Clean up any leftover tile children across domain reloads
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child.name.StartsWith("OceanTile_"))
                    DestroyObjectSafe(child.gameObject);
            }
        }

        private void CleanupResources()
        {
            ClearTileObjects();

            if (_solver != null)
            {
                _solver.Dispose();
                _solver = null;
            }

            ReleaseSolverB();
            if (_materialB != null)
            {
                DestroyObjectSafe(_materialB);
                _materialB = null;
            }
            _materialsDirty = true;

            if (_tileMesh != null)
            {
                DestroyObjectSafe(_tileMesh);
                _tileMesh = null;
            }

            if (_fallbackSkybox != null)
            {
                if (RenderSettings.skybox == _fallbackSkybox)
                    RenderSettings.skybox = null;
                DestroyObjectSafe(_fallbackSkybox);
                _fallbackSkybox = null;
            }

            _hasAppliedOnce = false;
        }

        private static OceanParameters ClampParameters(OceanParameters p)
        {
            p.windSpeed = Mathf.Clamp(p.windSpeed, 1f, 40f);
            p.windDirectionDeg = Mathf.Repeat(p.windDirectionDeg, 360f);
            p.amplitude = Mathf.Clamp(p.amplitude, 0.0005f, 0.04f);
            p.smallWaveSuppression = Mathf.Clamp(p.smallWaveSuppression, 0.01f, 2f);
            p.directionalPower = Mathf.Clamp(p.directionalPower, 1f, 8f);
            p.oppositeWaveFactor = Mathf.Clamp01(p.oppositeWaveFactor);
            p.geometryCutoff = Mathf.Clamp(p.geometryCutoff, 0f, 4f);
            p.choppiness = Mathf.Clamp(p.choppiness, 0f, 2.5f);
            p.patchSize = Mathf.Clamp(p.patchSize, 20f, 300f);
            p.meshResolution = Mathf.Clamp(p.meshResolution, 32, 256);
            p.tileCountX = Mathf.Clamp(p.tileCountX, 1, 20);
            p.tileCountZ = Mathf.Clamp(p.tileCountZ, 1, 20);
            p.foamIntensity = Mathf.Clamp01(p.foamIntensity);
            p.foamThreshold = Mathf.Clamp(p.foamThreshold, 0f, 1.5f);
            p.foamLifetime = Mathf.Clamp(p.foamLifetime, 0f, 5f);
            p.skyExposure = Mathf.Clamp(p.skyExposure, 0f, 4f);
            p.skyRotationDeg = Mathf.Repeat(p.skyRotationDeg, 360f);
            p.sunAzimuthDeg = Mathf.Repeat(p.sunAzimuthDeg, 360f);
            p.sunElevationDeg = Mathf.Clamp(p.sunElevationDeg, -10f, 90f);
            p.sunIntensity = Mathf.Clamp(p.sunIntensity, 0f, 8f);
            p.timeScale = Mathf.Clamp(p.timeScale, -3f, 3f);
            return p;
        }

        private static void DestroyObjectSafe(Object obj)
        {
            if (obj == null)
                return;

            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }
    }
}
