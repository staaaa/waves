using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OceanFFT
{
    /// <summary>
    /// Coordinates the Tessendorf GPU IFFT solver, tiled ocean mesh generation, and URP material binding.
    /// </summary>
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

        /// <summary>Loads a config file (name inside OceanConfigs/) and applies it. Never throws.</summary>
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
                float maxH = parameters.EstimateMaxWaveHeight();
                OceanMeshGenerator.UpdateMeshBounds(_tileMesh, parameters.patchSize, maxH, maxH * parameters.choppiness);
            }

            _solver.Evaluate(parameters, _simTime, ComputeFoamDecay(simDt));
            BindMaterialProperties();
            _environment.Apply(parameters, EnvironmentMaps, skyboxMaterial != null ? skyboxMaterial : _fallbackSkybox, sunLight);

            _appliedParameters = parameters;
            _hasAppliedOnce = true;
        }

        private float ComputeFoamDecay(float simDt)
        {
            // Outside play mode nothing advances, so keep foam instantaneous (no stale trails after edits).
            if (!Application.isPlaying || parameters.foamLifetime <= 0f)
                return 0f;
            if (parameters.paused)
                return 1f;
            return Mathf.Exp(-simDt / parameters.foamLifetime);
        }

        private void RebuildMeshAndTiles()
        {
            float maxH = parameters.EstimateMaxWaveHeight();
            _tileMesh = OceanMeshGenerator.BuildTileMesh(
                parameters.meshResolution,
                parameters.patchSize,
                maxH,
                maxH * parameters.choppiness,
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
        }

        private void BindMaterialProperties()
        {
            if (oceanMaterial == null || _solver == null)
                return;

            oceanMaterial.SetTexture(PropDisplacementMap, _solver.DisplacementMap);
            oceanMaterial.SetTexture(PropNormalMap, _solver.NormalMap);
            oceanMaterial.SetFloat(PropPatchSize, Mathf.Max(parameters.patchSize, 0.1f));
            oceanMaterial.SetFloat(PropMeshResolution, parameters.meshResolution);
            oceanMaterial.SetInt(PropDebugMode, (int)parameters.debugViewMode);
            oceanMaterial.SetFloat(PropHeightVisRange, Mathf.Max(parameters.EstimateMaxWaveHeight() * 0.65f, 1f));
            oceanMaterial.SetColor(PropBaseColor, parameters.waterColor);
            oceanMaterial.SetColor(PropScatterColor, parameters.secondaryColor);
            oceanMaterial.SetColor(PropFoamColor, parameters.foamColor);
            oceanMaterial.SetFloat(PropFoamIntensity, parameters.foamIntensity);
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
            p.timeScale = Mathf.Clamp(p.timeScale, 0f, 3f);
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
