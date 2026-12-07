using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace OceanFFT
{
    /// <summary>
    /// Runtime presentation HUD built with uGUI and InputSystemUIInputModule.
    /// Exposes sliders, presets, debug view modes, and telemetry for the ocean simulation.
    /// </summary>
    public partial class OceanShowcaseUI : MonoBehaviour
    {
        private static readonly Color PanelBgColor = new Color(0.06f, 0.09f, 0.14f, 0.88f);
        private static readonly Color HeaderBgColor = new Color(0.08f, 0.14f, 0.22f, 0.96f);
        private static readonly Color SectionBgColor = new Color(0.10f, 0.15f, 0.23f, 0.65f);
        private static readonly Color ButtonBgColor = new Color(0.16f, 0.24f, 0.35f, 1f);
        private static readonly Color ButtonActiveColor = new Color(0.15f, 0.56f, 0.78f, 1f);
        private static readonly Color SliderTrackColor = new Color(0.16f, 0.22f, 0.31f, 1f);
        private static readonly Color SliderFillColor = new Color(0.18f, 0.65f, 0.88f, 1f);
        private static readonly Color TextPrimaryColor = new Color(0.92f, 0.96f, 1f, 1f);
        private static readonly Color TextMutedColor = new Color(0.64f, 0.75f, 0.86f, 1f);

        [SerializeField] private OceanSimulation oceanSimulation;
        [SerializeField] private OceanCameraController cameraController;

        private Font _font;
        private GameObject _canvasGo;
        private GameObject _bodyScrollGo;
        private RectTransform _panelRect;
        private Text _collapseBtnText;
        private Text _telemetryText;
        private Text _pauseBtnText;

        private bool _collapsed;
        private bool _suppressCallbacks;
        private float _fpsTimer;
        private int _fpsFrames;
        private float _currentFps;

        private Slider _windSpeedSlider;
        private Text _windSpeedVal;
        private Slider _windDirSlider;
        private Text _windDirVal;
        private Slider _amplitudeSlider;
        private Text _amplitudeVal;
        private Slider _smallWaveSlider;
        private Text _smallWaveVal;
        private Slider _directionalSlider;
        private Text _directionalVal;
        private Slider _oppositeWaveSlider;
        private Text _oppositeWaveVal;
        private Slider _geoCutoffSlider;
        private Text _geoCutoffVal;

        private Slider _choppinessSlider;
        private Text _choppinessVal;
        private Slider _patchSizeSlider;
        private Text _patchSizeVal;
        private Slider _meshResSlider;
        private Text _meshResVal;
        private Slider _timeScaleSlider;
        private Text _timeScaleVal;

        private ColorPickerWidget _waterColorPicker;
        private ColorPickerWidget _secondaryColorPicker;
        private ColorPickerWidget _foamColorPicker;
        private Text _hdriNameText;
        private Slider _skyExposureSlider;
        private Text _skyExposureVal;
        private Slider _skyRotationSlider;
        private Text _skyRotationVal;
        private Slider _sunAzimuthSlider;
        private Text _sunAzimuthVal;
        private Slider _sunElevationSlider;
        private Text _sunElevationVal;
        private Slider _sunIntensitySlider;
        private Text _sunIntensityVal;
        private ColorPickerWidget _sunColorPicker;
        private Text _sunFollowsSkyText;
        private Slider _foamIntensitySlider;
        private Text _foamIntensityVal;
        private Slider _foamThresholdSlider;
        private Text _foamThresholdVal;
        private Slider _foamLifetimeSlider;
        private Text _foamLifetimeVal;

        private Text _seedText;
        private Text _timeText;
        private Text _splitToggleText;
        private Slider _splitPosSlider;
        private Text _splitPosVal;
        private Text _abStatusText;
        private Canvas _canvas;
        private bool _capturingScreenshot;

        private sealed class ColorPickerWidget
        {
            public Image Swatch;
            public Text HexLabel;
            public Slider Hue;
            public Slider Saturation;
            public Slider Value;
        }

        private InputField _configNameInput;
        private Text _configStatusText;
        private readonly Dictionary<OceanPresetType, Image> _defaultPresetButtons = new Dictionary<OceanPresetType, Image>();
        private static OceanShowcaseUI s_instance;

        /// <summary>True while the config file name field is being edited (blocks hotkeys and camera keys).</summary>
        public static bool TextInputFocused =>
            s_instance != null && s_instance._configNameInput != null && s_instance._configNameInput.isFocused;

        private readonly Dictionary<OceanFFTResolution, Image> _fftButtons = new Dictionary<OceanFFTResolution, Image>();
        private readonly Dictionary<int, Image> _tileButtons = new Dictionary<int, Image>();
        private readonly Dictionary<OceanDebugViewMode, Image> _viewButtons = new Dictionary<OceanDebugViewMode, Image>();

        private void Awake()
        {
            if (!Application.isPlaying)
                return;

            if (oceanSimulation == null)
                oceanSimulation = FindFirstObjectByType<OceanSimulation>();

            if (cameraController == null)
                cameraController = FindFirstObjectByType<OceanCameraController>();

            s_instance = this;
            EnsureInputSystemEventSystem();
            LoadFont();
            BuildUI();
            SyncUIFromParameters();
            Debug.Log($"[OceanShowcaseUI] UI initialized (oceanSimulation={(oceanSimulation != null ? oceanSimulation.name : "NULL")}).");
        }

        private void Start()
        {
            // OceanSimulation.Awake may load the default config after this Awake ran; Start runs after all Awakes.
            if (Application.isPlaying && _canvasGo != null)
            {
                SyncUIFromParameters();
                UpdateTelemetry();
            }
        }

        private void Update()
        {
            if (!Application.isPlaying)
                return;

            bool typing = _configNameInput != null && _configNameInput.isFocused;
            if (!typing && Keyboard.current != null)
            {
                if (Keyboard.current.hKey.wasPressedThisFrame)
                    ToggleCollapse();
                if (Keyboard.current.pKey.wasPressedThisFrame)
                    TogglePipelinePanel();
            }

            UpdatePipelinePanel();
            UpdateSplitOverlay();
            if (_timeText != null && oceanSimulation != null)
                _timeText.text = $"t = {oceanSimulation.SimulationTime:F2} s";

            _fpsFrames++;
            _fpsTimer += Time.unscaledDeltaTime;
            if (_fpsTimer >= 0.4f)
            {
                _currentFps = _fpsFrames / _fpsTimer;
                _fpsFrames = 0;
                _fpsTimer = 0f;
                UpdateTelemetry();
            }
        }

        private void OnDestroy()
        {
            if (s_instance == this)
                s_instance = null;

            ReleasePipelineResources();

            if (_canvasGo != null)
                Destroy(_canvasGo);
        }

        private static void EnsureInputSystemEventSystem()
        {
            EventSystem es = EventSystem.current;
            if (es == null)
                es = FindFirstObjectByType<EventSystem>();

            if (es == null)
            {
                GameObject esGo = new GameObject("EventSystem");
                es = esGo.AddComponent<EventSystem>();
                esGo.AddComponent<InputSystemUIInputModule>();
                return;
            }

            StandaloneInputModule legacy = es.GetComponent<StandaloneInputModule>();
            if (legacy != null)
                Destroy(legacy);

            if (es.GetComponent<InputSystemUIInputModule>() == null)
                es.gameObject.AddComponent<InputSystemUIInputModule>();
        }

        private void LoadFont()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_font == null)
                _font = Font.CreateDynamicFontFromOSFont("Segoe UI", 14);
        }

        private void BuildUI()
        {
            _canvasGo = new GameObject("OceanShowcaseHUD");
            Canvas canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            _canvas = canvas;

            CanvasScaler scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _canvasGo.AddComponent<GraphicRaycaster>();

            // A/B divider first, so every panel draws on top of it.
            BuildSplitOverlay(_canvasGo.transform);

            // Main left panel
            GameObject panelGo = CreatePanel("MainPanel", _canvasGo.transform, PanelBgColor);
            _panelRect = panelGo.GetComponent<RectTransform>();
            _panelRect.anchorMin = new Vector2(0f, 1f);
            _panelRect.anchorMax = new Vector2(0f, 1f);
            _panelRect.pivot = new Vector2(0f, 1f);
            _panelRect.anchoredPosition = new Vector2(16f, -16f);
            _panelRect.sizeDelta = new Vector2(368f, 860f);

            VerticalLayoutGroup rootLayout = panelGo.AddComponent<VerticalLayoutGroup>();
            rootLayout.padding = new RectOffset(8, 8, 8, 8);
            rootLayout.spacing = 6f;
            rootLayout.childControlWidth = true;
            rootLayout.childControlHeight = true;
            rootLayout.childForceExpandWidth = true;
            rootLayout.childForceExpandHeight = false;

            BuildHeader(panelGo.transform);

            // Scrollable body
            _bodyScrollGo = new GameObject("ScrollBody");
            _bodyScrollGo.transform.SetParent(panelGo.transform, false);
            _bodyScrollGo.AddComponent<RectTransform>();

            LayoutElement scrollLayout = _bodyScrollGo.AddComponent<LayoutElement>();
            scrollLayout.flexibleHeight = 1f;

            ScrollRect scrollRect = _bodyScrollGo.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 28f;

            GameObject viewport = new GameObject("Viewport");
            viewport.transform.SetParent(_bodyScrollGo.transform, false);
            RectTransform vpRect = viewport.AddComponent<RectTransform>();
            vpRect.anchorMin = Vector2.zero;
            vpRect.anchorMax = Vector2.one;
            vpRect.offsetMin = Vector2.zero;
            vpRect.offsetMax = Vector2.zero;
            Image vpImg = viewport.AddComponent<Image>();
            vpImg.color = Color.clear;
            viewport.AddComponent<RectMask2D>();

            GameObject content = new GameObject("Content");
            content.transform.SetParent(viewport.transform, false);
            RectTransform contentRect = content.AddComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.sizeDelta = new Vector2(0f, 0f);

            VerticalLayoutGroup contentLayout = content.AddComponent<VerticalLayoutGroup>();
            contentLayout.spacing = 6f;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            ContentSizeFitter contentFitter = content.AddComponent<ContentSizeFitter>();
            contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scrollRect.viewport = vpRect;
            scrollRect.content = contentRect;

            BuildPresetsAndViewSection(content.transform);
            BuildWindSection(content.transform);
            BuildGeometrySection(content.transform);
            BuildColorAndFoamSection(content.transform);
            BuildSkySection(content.transform);
            BuildTimeAndControlsSection(content.transform);
            BuildCompareSection(content.transform);
            BuildConfigSection(content.transform);

            BuildPipelinePanel(_canvasGo.transform);
            BuildTourPanel(_canvasGo.transform);
            BuildInfoPopup(_canvasGo.transform); // last = on top
        }

        private void BuildConfigSection(Transform parent)
        {
            Transform sec = CreateSection("Konfiguracja", parent);

            CreateText("CfgNameLbl", sec, "Nazwa pliku (bez .json)", 12, FontStyle.Bold, TextMutedColor, TextAnchor.MiddleLeft).gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;

            // Input field: background Image + Text child + placeholder child.
            GameObject inputGo = CreatePanel("CfgNameInput", sec, SliderTrackColor);
            LayoutElement inputLe = inputGo.AddComponent<LayoutElement>();
            inputLe.preferredHeight = 26f;

            Text inputText = CreateText("Text", inputGo.transform, string.Empty, 12, FontStyle.Normal, TextPrimaryColor, TextAnchor.MiddleLeft);
            inputText.supportRichText = false;
            RectTransform inputTextRect = inputText.GetComponent<RectTransform>();
            inputTextRect.anchorMin = Vector2.zero;
            inputTextRect.anchorMax = Vector2.one;
            inputTextRect.offsetMin = new Vector2(8f, 2f);
            inputTextRect.offsetMax = new Vector2(-8f, -2f);

            Text placeholder = CreateText("Placeholder", inputGo.transform, OceanConfig.DefaultUserFileBaseName, 12, FontStyle.Italic, TextMutedColor, TextAnchor.MiddleLeft);
            RectTransform phRect = placeholder.GetComponent<RectTransform>();
            phRect.anchorMin = Vector2.zero;
            phRect.anchorMax = Vector2.one;
            phRect.offsetMin = new Vector2(8f, 2f);
            phRect.offsetMax = new Vector2(-8f, -2f);

            _configNameInput = inputGo.AddComponent<InputField>();
            _configNameInput.targetGraphic = inputGo.GetComponent<Image>();
            _configNameInput.textComponent = inputText;
            _configNameInput.placeholder = placeholder;
            _configNameInput.lineType = InputField.LineType.SingleLine;
            _configNameInput.characterLimit = 48;
            _configNameInput.text = OceanConfig.DefaultUserFileBaseName;

            GameObject btnRow = CreateHorizontalRow("CfgBtnRow", sec, 28f, 6f);
            CreateButton("CfgSaveBtn", btnRow.transform, "Zapisz", ButtonBgColor, 0f, 28f, SaveConfigFromUI, flexibleWidth: true);
            CreateButton("CfgLoadBtn", btnRow.transform, "Wczytaj", ButtonBgColor, 0f, 28f, LoadConfigFromUI, flexibleWidth: true);

            CreateButton("ScreenshotBtn", sec, "Zrzut ekranu + konfiguracja (PNG + JSON)", ButtonBgColor, 0f, 26f, TakeScreenshot);

            CreateText("CfgDefPresetLbl", sec, "Domyślny preset (zapisywany w pliku)", 12, FontStyle.Bold, TextMutedColor, TextAnchor.MiddleLeft).gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;
            GameObject defRow = CreateHorizontalRow("CfgDefPresetRow", sec, 26f, 6f);
            AddDefaultPresetButton(defRow.transform, "Spokojna", OceanPresetType.Calm);
            AddDefaultPresetButton(defRow.transform, "Wiatr", OceanPresetType.Moderate);
            AddDefaultPresetButton(defRow.transform, "Sztorm", OceanPresetType.Storm);

            _configStatusText = CreateText("CfgStatus", sec, string.Empty, 11, FontStyle.Normal, TextPrimaryColor, TextAnchor.UpperLeft);
            _configStatusText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _configStatusText.verticalOverflow = VerticalWrapMode.Overflow;
            _configStatusText.gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;

            Text pathText = CreateText("CfgPath", sec, "Katalog: " + OceanConfig.DirectoryPath + "\nDomyślny plik startowy: " + OceanConfig.DefaultFileName + "\nZrzuty ekranu: " + OceanConfig.ScreenshotDirectoryPath, 10, FontStyle.Normal, TextMutedColor, TextAnchor.UpperLeft);
            pathText.horizontalOverflow = HorizontalWrapMode.Wrap;
            pathText.verticalOverflow = VerticalWrapMode.Overflow;
            pathText.gameObject.AddComponent<LayoutElement>().preferredHeight = 84f;
        }

        private void AddDefaultPresetButton(Transform parent, string label, OceanPresetType preset)
        {
            Button btn = CreateButton($"DefPreset_{preset}", parent, label, ButtonBgColor, 0f, 26f, () =>
            {
                if (oceanSimulation == null)
                    return;
                oceanSimulation.DefaultPreset = preset;
                SyncUIFromParameters();
            }, flexibleWidth: true);
            _defaultPresetButtons[preset] = btn.GetComponent<Image>();
        }

        private void SetConfigStatus(string message)
        {
            if (_configStatusText != null)
                _configStatusText.text = message;
        }

        private string CurrentConfigFileName()
        {
            string fileName = OceanConfig.ToFileName(_configNameInput != null ? _configNameInput.text : null);
            if (_configNameInput != null)
                _configNameInput.SetTextWithoutNotify(fileName.Substring(0, fileName.Length - OceanConfig.FileExtension.Length));
            return fileName;
        }

        private void SaveConfigFromUI()
        {
            if (oceanSimulation == null)
                return;

            oceanSimulation.SaveConfig(CurrentConfigFileName(), out string message);
            SetConfigStatus(message);
        }

        private void LoadConfigFromUI()
        {
            if (oceanSimulation == null)
                return;

            bool ok = oceanSimulation.LoadConfig(CurrentConfigFileName(), out string message);
            SetConfigStatus(message);
            if (ok)
            {
                SyncUIFromParameters();
                UpdateTelemetry();
            }
        }

        private void BuildHeader(Transform parent)
        {
            GameObject header = CreatePanel("Header", parent, HeaderBgColor);
            VerticalLayoutGroup vlg = header.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 8, 8);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            LayoutElement headerLe = header.AddComponent<LayoutElement>();
            headerLe.preferredHeight = 66f;
            headerLe.flexibleHeight = 0f;

            // Top row: title + collapse button
            GameObject topRow = CreateHorizontalRow("TitleRow", header.transform, 28f, 6f);
            Text title = CreateText("Title", topRow.transform, "OCEAN IFFT", 15, FontStyle.Bold, TextPrimaryColor, TextAnchor.MiddleLeft);
            LayoutElement titleLe = title.gameObject.AddComponent<LayoutElement>();
            titleLe.flexibleWidth = 1f;
            titleLe.preferredHeight = 26f;

            CreateButton("PipelineBtn", topRow.transform, "Potok [P]", ButtonBgColor, 82f, 26f, TogglePipelinePanel);
            Button collapseBtn = CreateButton("CollapseBtn", topRow.transform, "Zwiń [H]", ButtonBgColor, 82f, 26f, ToggleCollapse);
            _collapseBtnText = collapseBtn.GetComponentInChildren<Text>();

            _telemetryText = CreateText("Telemetry", header.transform, "FPS: -- | N: 256 | Mesh: --", 12, FontStyle.Normal, TextMutedColor, TextAnchor.MiddleLeft);
            LayoutElement telLe = _telemetryText.gameObject.AddComponent<LayoutElement>();
            telLe.preferredHeight = 18f;
        }

        private void BuildPresetsAndViewSection(Transform parent)
        {
            Transform sec = CreateSection("Presety i tryb widoku", parent);

            CreateButton("TourBtn", sec, "Samouczek: jak działa ocean FFT", ButtonActiveColor, 0f, 30f, StartTour);

            // Presets row
            CreateText("PresetsLbl", sec, "Presety morza", 12, FontStyle.Bold, TextMutedColor, TextAnchor.MiddleLeft).gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;
            GameObject presetRow = CreateHorizontalRow("PresetRow", sec, 28f, 6f);
            CreateButton("PresetCalm", presetRow.transform, "Spokojna", ButtonBgColor, 0f, 28f, () => ApplyPreset(OceanPresetType.Calm), flexibleWidth: true);
            CreateButton("PresetMod", presetRow.transform, "Wiatr", ButtonBgColor, 0f, 28f, () => ApplyPreset(OceanPresetType.Moderate), flexibleWidth: true);
            CreateButton("PresetStorm", presetRow.transform, "Sztorm", ButtonBgColor, 0f, 28f, () => ApplyPreset(OceanPresetType.Storm), flexibleWidth: true);

            // Debug view modes
            CreateLabelWithInfo(sec, "Tryb wizualizacji", InfoText.ViewMode);
            GameObject viewRow = CreateHorizontalRow("ViewRow", sec, 28f, 4f);
            AddViewButton(viewRow.transform, "Shaded", OceanDebugViewMode.Shaded);
            AddViewButton(viewRow.transform, "Grid", OceanDebugViewMode.Wireframe);
            AddViewButton(viewRow.transform, "Normals", OceanDebugViewMode.Normals);
            AddViewButton(viewRow.transform, "Wysokość", OceanDebugViewMode.Height);
            GameObject viewRow2 = CreateHorizontalRow("ViewRow2", sec, 28f, 4f);
            AddViewButton(viewRow2.transform, "Przes. D", OceanDebugViewMode.Displacement);
            AddViewButton(viewRow2.transform, "Jakobian", OceanDebugViewMode.Jacobian);
            AddViewButton(viewRow2.transform, "Piana", OceanDebugViewMode.Foam);
            AddViewButton(viewRow2.transform, "Kafelki", OceanDebugViewMode.TileUV);
        }

        private void BuildWindSection(Transform parent)
        {
            Transform sec = CreateSection("Wiatr i widmo Phillipsa", parent);

            CreateSliderRow(sec, "Prędkość wiatru", 1f, 40f, false,
                out _windSpeedSlider, out _windSpeedVal,
                v => UpdateParameters((ref OceanParameters p) => p.windSpeed = v), InfoText.WindSpeed);

            CreateSliderRow(sec, "Kierunek wiatru", 0f, 360f, false,
                out _windDirSlider, out _windDirVal,
                v => UpdateParameters((ref OceanParameters p) => p.windDirectionDeg = v), InfoText.WindDirection);

            CreateSliderRow(sec, "Amplituda A", 0.0005f, 0.04f, false,
                out _amplitudeSlider, out _amplitudeVal,
                v => UpdateParameters((ref OceanParameters p) => p.amplitude = v), InfoText.Amplitude);

            CreateSliderRow(sec, "Tłumienie małych fal l", 0.01f, 2.0f, false,
                out _smallWaveSlider, out _smallWaveVal,
                v => UpdateParameters((ref OceanParameters p) => p.smallWaveSuppression = v), InfoText.SmallWave);

            CreateSliderRow(sec, "Kierunkowość fali", 1f, 8f, false,
                out _directionalSlider, out _directionalVal,
                v => UpdateParameters((ref OceanParameters p) => p.directionalPower = v), InfoText.Directional);

            CreateSliderRow(sec, "Fale pod wiatr", 0f, 1f, false,
                out _oppositeWaveSlider, out _oppositeWaveVal,
                v => UpdateParameters((ref OceanParameters p) => p.oppositeWaveFactor = v), InfoText.OppositeWaves);

            GameObject seedRow = CreateHorizontalRow("SeedRow", sec, 26f, 6f);
            _seedText = CreateText("SeedText", seedRow.transform, "Ziarno: -", 12, FontStyle.Normal, TextPrimaryColor, TextAnchor.MiddleLeft);
            _seedText.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            CreateButton("SeedBtn", seedRow.transform, "Nowe ziarno", ButtonBgColor, 110f, 26f,
                () => UpdateParameters((ref OceanParameters p) => p.seed = (uint)UnityEngine.Random.Range(1, int.MaxValue)));
            CreateButton("SeedInfo", seedRow.transform, "?", ButtonBgColor, 22f, 26f, () => ShowInfo("Ziarno losowe", InfoText.Seed));
        }

        private void BuildGeometrySection(Transform parent)
        {
            Transform sec = CreateSection("Geometria i IFFT", parent);

            CreateSliderRow(sec, "Choppiness λ", 0f, 2.5f, false,
                out _choppinessSlider, out _choppinessVal,
                v => UpdateParameters((ref OceanParameters p) => p.choppiness = v), InfoText.Choppiness);

            CreateSliderRow(sec, "Rozmiar patcha L", 20f, 300f, false,
                out _patchSizeSlider, out _patchSizeVal,
                v => UpdateParameters((ref OceanParameters p) => p.patchSize = v), InfoText.PatchSize);

            CreateSliderRow(sec, "Filtr geometrii", 0f, 4f, false,
                out _geoCutoffSlider, out _geoCutoffVal,
                v => UpdateParameters((ref OceanParameters p) => p.geometryCutoff = v), InfoText.GeometryCutoff);

            CreateLabelWithInfo(sec, "Rozdzielczość FFT (N)", InfoText.FftResolution);
            GameObject fftRow = CreateHorizontalRow("FftRow", sec, 26f, 4f);
            AddFftButton(fftRow.transform, "64", OceanFFTResolution.Res64);
            AddFftButton(fftRow.transform, "128", OceanFFTResolution.Res128);
            AddFftButton(fftRow.transform, "256", OceanFFTResolution.Res256);
            AddFftButton(fftRow.transform, "512", OceanFFTResolution.Res512);

            CreateSliderRow(sec, "Gęstość siatki mesha", 32f, 256f, true,
                out _meshResSlider, out _meshResVal,
                v => UpdateParameters((ref OceanParameters p) => p.meshResolution = Mathf.RoundToInt(v)), InfoText.MeshResolution);

            CreateLabelWithInfo(sec, "Liczba kafelków", InfoText.Tiles);
            GameObject tileRow = CreateHorizontalRow("TileRow", sec, 26f, 6f);
            AddTileButton(tileRow.transform, "1×1", 1);
            AddTileButton(tileRow.transform, "3×3", 3);
            AddTileButton(tileRow.transform, "5×5", 5);
            AddTileButton(tileRow.transform, "10×10", 10);
            AddTileButton(tileRow.transform, "20×20", 20);
        }

        private void BuildColorAndFoamSection(Transform parent)
        {
            Transform sec = CreateSection("Kolory i piana", parent);

            _waterColorPicker = CreateColorPicker(sec, "Kolor wody",
                c => UpdateParameters((ref OceanParameters p) => p.waterColor = c), InfoText.WaterColor);

            _secondaryColorPicker = CreateColorPicker(sec, "Drugi odcień",
                c => UpdateParameters((ref OceanParameters p) => p.secondaryColor = c), InfoText.SecondaryColor);

            _foamColorPicker = CreateColorPicker(sec, "Kolor piany",
                c => UpdateParameters((ref OceanParameters p) => p.foamColor = c));

            CreateSliderRow(sec, "Intensywność piany", 0f, 1f, false,
                out _foamIntensitySlider, out _foamIntensityVal,
                v => UpdateParameters((ref OceanParameters p) => p.foamIntensity = v), InfoText.FoamIntensity);

            CreateSliderRow(sec, "Próg piany", 0f, 1.5f, false,
                out _foamThresholdSlider, out _foamThresholdVal,
                v => UpdateParameters((ref OceanParameters p) => p.foamThreshold = v), InfoText.FoamThreshold);

            CreateSliderRow(sec, "Czas zaniku piany", 0f, 5f, false,
                out _foamLifetimeSlider, out _foamLifetimeVal,
                v => UpdateParameters((ref OceanParameters p) => p.foamLifetime = v), InfoText.FoamLifetime);
        }

        private void BuildSkySection(Transform parent)
        {
            Transform sec = CreateSection("Niebo i słońce", parent);

            CreateText("HdriLbl", sec, "HDRI", 12, FontStyle.Bold, TextMutedColor, TextAnchor.MiddleLeft).gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;
            GameObject hdriRow = CreateHorizontalRow("HdriRow", sec, 26f, 6f);
            CreateButton("HdriPrev", hdriRow.transform, "<", ButtonBgColor, 28f, 26f, () => CycleEnvironment(-1));
            _hdriNameText = CreateText("HdriName", hdriRow.transform, "-", 11, FontStyle.Normal, TextPrimaryColor, TextAnchor.MiddleCenter);
            _hdriNameText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _hdriNameText.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            CreateButton("HdriNext", hdriRow.transform, ">", ButtonBgColor, 28f, 26f, () => CycleEnvironment(1));

            CreateSliderRow(sec, "Ekspozycja nieba", 0f, 4f, false,
                out _skyExposureSlider, out _skyExposureVal,
                v => UpdateParameters((ref OceanParameters p) => p.skyExposure = v), InfoText.SkyExposure);

            CreateSliderRow(sec, "Obrót nieba", 0f, 360f, false,
                out _skyRotationSlider, out _skyRotationVal,
                v => UpdateParameters((ref OceanParameters p) => p.skyRotationDeg = v), InfoText.SkyRotation);

            CreateSliderRow(sec, "Azymut słońca", 0f, 360f, false,
                out _sunAzimuthSlider, out _sunAzimuthVal,
                v => UpdateParameters((ref OceanParameters p) => p.sunAzimuthDeg = v), InfoText.SunDirection);

            CreateSliderRow(sec, "Wysokość słońca", -10f, 90f, false,
                out _sunElevationSlider, out _sunElevationVal,
                v => UpdateParameters((ref OceanParameters p) => p.sunElevationDeg = v), InfoText.SunDirection);

            CreateSliderRow(sec, "Natężenie słońca", 0f, 8f, false,
                out _sunIntensitySlider, out _sunIntensityVal,
                v => UpdateParameters((ref OceanParameters p) => p.sunIntensity = v), InfoText.SunIntensity);

            _sunColorPicker = CreateColorPicker(sec, "Kolor słońca",
                c => UpdateParameters((ref OceanParameters p) => p.sunColor = c));

            Button followBtn = CreateButton("SunFollowsSky", sec, "Słońce obraca się z niebem", ButtonBgColor, 0f, 26f,
                () => UpdateParameters((ref OceanParameters p) => p.sunFollowsSky = !p.sunFollowsSky));
            _sunFollowsSkyText = followBtn.GetComponentInChildren<Text>();
        }

        private void CycleEnvironment(int step)
        {
            if (oceanSimulation == null)
                return;

            IReadOnlyList<Cubemap> maps = oceanSimulation.EnvironmentMaps;
            if (maps.Count == 0)
                return;

            string current = oceanSimulation.Parameters.environmentName;
            int index = -1;
            for (int i = 0; i < maps.Count; i++)
            {
                if (maps[i] != null && maps[i].name == current)
                {
                    index = i;
                    break;
                }
            }

            int next = index < 0 ? 0 : ((index + step) % maps.Count + maps.Count) % maps.Count;
            if (maps[next] != null)
            {
                string name = maps[next].name;
                UpdateParameters((ref OceanParameters p) => p.environmentName = name);
            }
        }

        private ColorPickerWidget CreateColorPicker(Transform parent, string label, Action<Color> onChanged, string info = null)
        {
            ColorPickerWidget w = new ColorPickerWidget();

            GameObject container = new GameObject($"Color_{label}");
            container.transform.SetParent(parent, false);
            VerticalLayoutGroup vlg = container.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 2f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            GameObject header = CreateHorizontalRow("Header", container.transform, 18f, 6f);
            Text nameText = CreateText("Name", header.transform, label, 12, FontStyle.Normal, TextPrimaryColor, TextAnchor.MiddleLeft);
            LayoutElement nameLe = nameText.gameObject.AddComponent<LayoutElement>();
            nameLe.flexibleWidth = 1f;

            w.HexLabel = CreateText("Hex", header.transform, "#000000", 12, FontStyle.Bold, TextPrimaryColor, TextAnchor.MiddleRight);
            w.HexLabel.gameObject.AddComponent<LayoutElement>().preferredWidth = 64f;

            GameObject swatchGo = CreatePanel("Swatch", header.transform, Color.black);
            LayoutElement swLe = swatchGo.AddComponent<LayoutElement>();
            swLe.preferredWidth = 36f;
            w.Swatch = swatchGo.GetComponent<Image>();
            w.Swatch.raycastTarget = false;

            if (!string.IsNullOrEmpty(info))
                CreateButton("Info", header.transform, "?", ButtonBgColor, 18f, 18f, () => ShowInfo(label, info));

            void Emit(float _)
            {
                Color c = Color.HSVToRGB(w.Hue.value, w.Saturation.value, w.Value.value);
                c.a = 1f;
                w.Swatch.color = c;
                w.HexLabel.text = "#" + ColorUtility.ToHtmlStringRGB(c);
                if (!_suppressCallbacks)
                    onChanged?.Invoke(c);
            }

            w.Hue = CreateCompactSlider(container.transform, "H", Emit);
            w.Saturation = CreateCompactSlider(container.transform, "S", Emit);
            w.Value = CreateCompactSlider(container.transform, "V", Emit);
            return w;
        }

        private Slider CreateCompactSlider(Transform parent, string label, Action<float> onChanged)
        {
            GameObject row = CreateHorizontalRow($"Row_{label}", parent, 18f, 6f);
            Text txt = CreateText("Label", row.transform, label, 11, FontStyle.Bold, TextMutedColor, TextAnchor.MiddleLeft);
            txt.gameObject.AddComponent<LayoutElement>().preferredWidth = 14f;

            Slider slider = CreateSlider(row.transform, 0f, 1f, false);
            slider.GetComponent<LayoutElement>().flexibleWidth = 1f;
            slider.onValueChanged.AddListener(v => onChanged?.Invoke(v));
            return slider;
        }

        private static void SyncColorPicker(ColorPickerWidget w, Color c)
        {
            if (w == null)
                return;

            Color.RGBToHSV(c, out float h, out float s, out float v);
            // Keep the current hue when the color is achromatic so the hue slider does not jump to 0.
            if (s > 0.0001f && v > 0.0001f)
                w.Hue.SetValueWithoutNotify(h);
            w.Saturation.SetValueWithoutNotify(s);
            w.Value.SetValueWithoutNotify(v);
            w.Swatch.color = new Color(c.r, c.g, c.b, 1f);
            w.HexLabel.text = "#" + ColorUtility.ToHtmlStringRGB(c);
        }

        private void BuildTimeAndControlsSection(Transform parent)
        {
            Transform sec = CreateSection("Czas i kamera", parent);

            CreateSliderRow(sec, "Prędkość czasu (ujemna = wstecz)", -3f, 3f, false,
                out _timeScaleSlider, out _timeScaleVal,
                v => UpdateParameters((ref OceanParameters p) => p.timeScale = v), InfoText.TimeScale);

            _timeText = CreateText("TimeText", sec, "t = 0.00 s", 12, FontStyle.Bold, TextPrimaryColor, TextAnchor.MiddleLeft);
            _timeText.gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;

            GameObject speedRow = CreateHorizontalRow("SpeedRow", sec, 26f, 4f);
            AddTimeScaleButton(speedRow.transform, "-1×", -1f);
            AddTimeScaleButton(speedRow.transform, "0.1×", 0.1f);
            AddTimeScaleButton(speedRow.transform, "0.25×", 0.25f);
            AddTimeScaleButton(speedRow.transform, "1×", 1f);

            GameObject stepRow = CreateHorizontalRow("StepRow", sec, 26f, 6f);
            CreateButton("StepBackBtn", stepRow.transform, "<< klatka", ButtonBgColor, 0f, 26f, () => StepFrame(-1f), flexibleWidth: true);
            CreateButton("StepFwdBtn", stepRow.transform, "klatka >>", ButtonBgColor, 0f, 26f, () => StepFrame(1f), flexibleWidth: true);

            GameObject timeRow = CreateHorizontalRow("TimeBtnRow", sec, 28f, 6f);
            Button pauseBtn = CreateButton("PauseBtn", timeRow.transform, "Pauza", ButtonBgColor, 0f, 28f, TogglePause, flexibleWidth: true);
            _pauseBtnText = pauseBtn.GetComponentInChildren<Text>();

            CreateButton("ResetTimeBtn", timeRow.transform, "Reset t=0", ButtonBgColor, 0f, 28f, () =>
            {
                if (oceanSimulation != null)
                    oceanSimulation.ResetSimulationTime();
            }, flexibleWidth: true);

            CreateButton("ResetCamBtn", timeRow.transform, "Kamera [R]", ButtonBgColor, 0f, 28f, () =>
            {
                if (cameraController != null)
                    cameraController.ResetCameraPose();
            }, flexibleWidth: true);

            Text help = CreateText("HelpText", sec, "Kamera: PPM + ruch myszy | WASD + Q/E | Shift: szybko | Rolka: zoom | H: ukryj UI | P: potok FFT", 11, FontStyle.Normal, TextMutedColor, TextAnchor.UpperLeft);
            help.horizontalOverflow = HorizontalWrapMode.Wrap;
            help.verticalOverflow = VerticalWrapMode.Overflow;
            help.gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;
        }

        private void AddTimeScaleButton(Transform parent, string label, float scale)
        {
            CreateButton($"Speed_{label}", parent, label, ButtonBgColor, 0f, 26f, () => UpdateParameters((ref OceanParameters p) =>
            {
                p.timeScale = scale;
                p.paused = false;
            }), flexibleWidth: true);
        }

        /// <summary>One 1/30 s step forward or backward; works while paused (H(k,t) can be evaluated at any t).</summary>
        private void StepFrame(float direction)
        {
            if (oceanSimulation != null)
                oceanSimulation.StepTime(direction / 30f);
        }

        private void BuildCompareSection(Transform parent)
        {
            Transform sec = CreateSection("Porównanie A/B", parent);

            CreateLabelWithInfo(sec, "A = edytujesz (lewa strona), B = kopia (prawa)", InfoText.SplitScreen);

            GameObject row = CreateHorizontalRow("AbRow", sec, 26f, 6f);
            CreateButton("StoreBBtn", row.transform, "Zapisz jako B", ButtonBgColor, 0f, 26f, () =>
            {
                if (oceanSimulation == null)
                    return;
                oceanSimulation.StoreParametersB();
                SyncUIFromParameters();
            }, flexibleWidth: true);
            CreateButton("SwapAbBtn", row.transform, "Zamień A↔B", ButtonBgColor, 0f, 26f, () =>
            {
                if (oceanSimulation == null)
                    return;
                oceanSimulation.SwapParametersAB();
                SyncUIFromParameters();
                UpdateTelemetry();
            }, flexibleWidth: true);

            Button splitBtn = CreateButton("SplitBtn", sec, "Podział ekranu: nie", ButtonBgColor, 0f, 26f, ToggleSplitScreen);
            _splitToggleText = splitBtn.GetComponentInChildren<Text>();

            CreateSliderRow(sec, "Pozycja podziału", 0.1f, 0.9f, false,
                out _splitPosSlider, out _splitPosVal,
                v =>
                {
                    if (_suppressCallbacks || oceanSimulation == null)
                        return;
                    oceanSimulation.SplitPosition = v;
                    SyncUIFromParameters();
                });

            _abStatusText = CreateText("AbStatus", sec, string.Empty, 11, FontStyle.Normal, TextMutedColor, TextAnchor.UpperLeft);
            _abStatusText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _abStatusText.verticalOverflow = VerticalWrapMode.Overflow;
            _abStatusText.gameObject.AddComponent<LayoutElement>().preferredHeight = 30f;
        }

        private void ToggleSplitScreen()
        {
            if (oceanSimulation == null)
                return;

            bool enable = !oceanSimulation.SplitScreenEnabled;
            if (enable && !oceanSimulation.HasParametersB)
                oceanSimulation.StoreParametersB();
            oceanSimulation.SplitScreenEnabled = enable;
            SyncUIFromParameters();
        }

        private RectTransform _splitDividerRect;
        private GameObject _splitOverlayGo;

        private void BuildSplitOverlay(Transform canvasTransform)
        {
            _splitOverlayGo = new GameObject("SplitOverlay");
            _splitOverlayGo.transform.SetParent(canvasTransform, false);
            RectTransform overlayRect = _splitOverlayGo.AddComponent<RectTransform>();
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = Vector2.zero;
            overlayRect.offsetMax = Vector2.zero;

            GameObject divider = CreatePanel("Divider", _splitOverlayGo.transform, new Color(1f, 1f, 1f, 0.85f));
            divider.GetComponent<Image>().raycastTarget = false;
            _splitDividerRect = divider.GetComponent<RectTransform>();
            _splitDividerRect.anchorMin = new Vector2(0.5f, 0f);
            _splitDividerRect.anchorMax = new Vector2(0.5f, 1f);
            _splitDividerRect.pivot = new Vector2(0.5f, 0.5f);
            _splitDividerRect.sizeDelta = new Vector2(3f, 0f);
            _splitDividerRect.anchoredPosition = Vector2.zero;

            AddSplitLabel(divider.transform, "A", -40f);
            AddSplitLabel(divider.transform, "B", 40f);
            _splitOverlayGo.SetActive(false);
        }

        private void AddSplitLabel(Transform parent, string label, float offsetX)
        {
            Text t = CreateText("Label_" + label, parent, label, 32, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            RectTransform rt = t.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(56f, 48f);
            rt.anchoredPosition = new Vector2(offsetX, 0f);
            Shadow shadow = t.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(2f, -2f);
        }

        private void UpdateSplitOverlay()
        {
            if (_splitOverlayGo == null)
                return;

            bool show = oceanSimulation != null && oceanSimulation.SplitScreenEnabled && !_capturingScreenshot;
            if (_splitOverlayGo.activeSelf != show)
                _splitOverlayGo.SetActive(show);
            if (!show)
                return;

            float x = oceanSimulation.SplitPosition;
            _splitDividerRect.anchorMin = new Vector2(x, 0f);
            _splitDividerRect.anchorMax = new Vector2(x, 1f);
        }

        private void TakeScreenshot()
        {
            if (oceanSimulation == null || _capturingScreenshot)
                return;
            StartCoroutine(CaptureScreenshotRoutine());
        }

        /// <summary>Saves a PNG of the scene without the HUD plus the current config as JSON with the same name.</summary>
        private IEnumerator CaptureScreenshotRoutine()
        {
            _capturingScreenshot = true;
            string dir = OceanConfig.ScreenshotDirectoryPath;
            string baseName = "ocean_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");

            if (_canvas != null)
                _canvas.enabled = false;

            yield return new WaitForEndOfFrame();

            Texture2D shot = null;
            string status;
            try
            {
                shot = ScreenCapture.CaptureScreenshotAsTexture();
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, baseName + ".png"), shot.EncodeToPNG());
                OceanConfig.TrySaveToPath(Path.Combine(dir, baseName + OceanConfig.FileExtension),
                    oceanSimulation.DefaultPreset, oceanSimulation.Parameters, out string cfgMessage);
                status = "Zapisano zrzut: " + baseName + ".png (+ .json)";
                Debug.Log($"[OceanShowcaseUI] Screenshot saved to {Path.Combine(dir, baseName)}.png ({cfgMessage})");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[OceanShowcaseUI] Screenshot failed: {e.Message}");
                status = "Błąd zrzutu ekranu: " + e.Message;
            }
            finally
            {
                if (shot != null)
                    Destroy(shot);
                if (_canvas != null)
                    _canvas.enabled = true;
                _capturingScreenshot = false;
            }

            SetConfigStatus(status);
        }

        private void AddFftButton(Transform parent, string label, OceanFFTResolution res)
        {
            Button btn = CreateButton($"FFT_{label}", parent, label, ButtonBgColor, 0f, 26f, () =>
            {
                UpdateParameters((ref OceanParameters p) => p.fftResolution = res);
            }, flexibleWidth: true);
            _fftButtons[res] = btn.GetComponent<Image>();
        }

        private void AddTileButton(Transform parent, string label, int count)
        {
            Button btn = CreateButton($"Tiles_{count}", parent, label, ButtonBgColor, 0f, 26f, () =>
            {
                UpdateParameters((ref OceanParameters p) =>
                {
                    p.tileCountX = count;
                    p.tileCountZ = count;
                });
            }, flexibleWidth: true);
            _tileButtons[count] = btn.GetComponent<Image>();
        }

        private void AddViewButton(Transform parent, string label, OceanDebugViewMode mode)
        {
            Button btn = CreateButton($"View_{label}", parent, label, ButtonBgColor, 0f, 28f, () =>
            {
                UpdateParameters((ref OceanParameters p) => p.debugViewMode = mode);
            }, flexibleWidth: true);
            _viewButtons[mode] = btn.GetComponent<Image>();
        }

        private void ApplyPreset(OceanPresetType preset)
        {
            if (oceanSimulation == null)
                return;

            oceanSimulation.ApplyPreset(preset);
            SyncUIFromParameters();
            UpdateTelemetry();
        }

        private void TogglePause()
        {
            UpdateParameters((ref OceanParameters p) => p.paused = !p.paused);
        }

        private void ToggleCollapse()
        {
            _collapsed = !_collapsed;
            if (_bodyScrollGo != null)
                _bodyScrollGo.SetActive(!_collapsed);

            if (_panelRect != null)
                _panelRect.sizeDelta = new Vector2(368f, _collapsed ? 82f : 860f);

            if (_collapseBtnText != null)
                _collapseBtnText.text = _collapsed ? "Rozwiń [H]" : "Zwiń [H]";
        }

        private delegate void ParameterMutator(ref OceanParameters parameters);

        private void UpdateParameters(ParameterMutator mutator)
        {
            if (_suppressCallbacks || oceanSimulation == null)
                return;

            OceanParameters p = oceanSimulation.Parameters;
            mutator(ref p);
            oceanSimulation.SetParameters(p);
            SyncUIFromParameters();
            UpdateTelemetry();
        }

        private void SyncUIFromParameters()
        {
            if (oceanSimulation == null)
                return;

            _suppressCallbacks = true;
            OceanParameters p = oceanSimulation.Parameters;

            _windSpeedSlider.SetValueWithoutNotify(p.windSpeed);
            _windSpeedVal.text = $"{p.windSpeed:F1} m/s";

            _windDirSlider.SetValueWithoutNotify(p.windDirectionDeg);
            _windDirVal.text = $"{p.windDirectionDeg:F0}°";

            _amplitudeSlider.SetValueWithoutNotify(p.amplitude);
            _amplitudeVal.text = $"{p.amplitude:F4}";

            _smallWaveSlider.SetValueWithoutNotify(p.smallWaveSuppression);
            _smallWaveVal.text = $"{p.smallWaveSuppression:F2} m";

            _directionalSlider.SetValueWithoutNotify(p.directionalPower);
            _directionalVal.text = $"{p.directionalPower:F1}";

            _oppositeWaveSlider.SetValueWithoutNotify(p.oppositeWaveFactor);
            _oppositeWaveVal.text = $"{p.oppositeWaveFactor:F2}";

            _geoCutoffSlider.SetValueWithoutNotify(p.geometryCutoff);
            _geoCutoffVal.text = p.geometryCutoff <= 0f ? "off" : $"{p.geometryCutoff:F2}";

            _choppinessSlider.SetValueWithoutNotify(p.choppiness);
            _choppinessVal.text = $"{p.choppiness:F2}";

            _patchSizeSlider.SetValueWithoutNotify(p.patchSize);
            _patchSizeVal.text = $"{p.patchSize:F0} m";

            _meshResSlider.SetValueWithoutNotify(p.meshResolution);
            _meshResVal.text = $"{p.meshResolution}×{p.meshResolution}";

            SyncColorPicker(_waterColorPicker, p.waterColor);
            SyncColorPicker(_secondaryColorPicker, p.secondaryColor);
            SyncColorPicker(_foamColorPicker, p.foamColor);

            _foamIntensitySlider.SetValueWithoutNotify(p.foamIntensity);
            _foamIntensityVal.text = $"{p.foamIntensity:F2}";

            _foamThresholdSlider.SetValueWithoutNotify(p.foamThreshold);
            _foamThresholdVal.text = $"{p.foamThreshold:F2}";

            _foamLifetimeSlider.SetValueWithoutNotify(p.foamLifetime);
            _foamLifetimeVal.text = p.foamLifetime <= 0f ? "off" : $"{p.foamLifetime:F1} s";

            bool hdriFound = OceanEnvironment.FindMap(oceanSimulation.EnvironmentMaps, p.environmentName) != null;
            _hdriNameText.text = hdriFound ? p.environmentName : $"brak: {p.environmentName}";

            _skyExposureSlider.SetValueWithoutNotify(p.skyExposure);
            _skyExposureVal.text = $"{p.skyExposure:F2}";

            _skyRotationSlider.SetValueWithoutNotify(p.skyRotationDeg);
            _skyRotationVal.text = $"{p.skyRotationDeg:F0}°";

            _sunAzimuthSlider.SetValueWithoutNotify(p.sunAzimuthDeg);
            _sunAzimuthVal.text = $"{p.sunAzimuthDeg:F0}°";

            _sunElevationSlider.SetValueWithoutNotify(p.sunElevationDeg);
            _sunElevationVal.text = $"{p.sunElevationDeg:F0}°";

            _sunIntensitySlider.SetValueWithoutNotify(p.sunIntensity);
            _sunIntensityVal.text = $"{p.sunIntensity:F2}";

            SyncColorPicker(_sunColorPicker, p.sunColor);

            if (_sunFollowsSkyText != null)
                _sunFollowsSkyText.text = p.sunFollowsSky ? "Słońce obraca się z niebem: tak" : "Słońce obraca się z niebem: nie";

            _timeScaleSlider.SetValueWithoutNotify(p.timeScale);
            _timeScaleVal.text = p.timeScale < 0f ? $"{p.timeScale:F2}× wstecz" : $"{p.timeScale:F2}×";

            if (_seedText != null)
                _seedText.text = $"Ziarno: {p.seed}";

            if (_splitToggleText != null)
                _splitToggleText.text = oceanSimulation.SplitScreenEnabled ? "Podział ekranu: tak" : "Podział ekranu: nie";
            if (_splitPosSlider != null)
            {
                _splitPosSlider.SetValueWithoutNotify(oceanSimulation.SplitPosition);
                _splitPosVal.text = $"{oceanSimulation.SplitPosition * 100f:F0}%";
            }
            if (_abStatusText != null)
            {
                if (oceanSimulation.HasParametersB)
                {
                    OceanParameters b = oceanSimulation.ParametersB;
                    _abStatusText.text = $"B: wiatr {b.windSpeed:F1} m/s, L = {b.patchSize:F0} m, λ = {b.choppiness:F2}, N = {(int)b.fftResolution}, A = {b.amplitude:F4}";
                }
                else
                {
                    _abStatusText.text = "B: brak - kliknij 'Zapisz jako B'.";
                }
            }

            if (_pauseBtnText != null)
                _pauseBtnText.text = p.paused ? "Wznów" : "Pauza";

            foreach (KeyValuePair<OceanFFTResolution, Image> kv in _fftButtons)
                kv.Value.color = kv.Key == p.fftResolution ? ButtonActiveColor : ButtonBgColor;

            foreach (KeyValuePair<int, Image> kv in _tileButtons)
                kv.Value.color = kv.Key == p.tileCountX ? ButtonActiveColor : ButtonBgColor;

            foreach (KeyValuePair<OceanDebugViewMode, Image> kv in _viewButtons)
                kv.Value.color = kv.Key == p.debugViewMode ? ButtonActiveColor : ButtonBgColor;

            foreach (KeyValuePair<OceanPresetType, Image> kv in _defaultPresetButtons)
                kv.Value.color = kv.Key == oceanSimulation.DefaultPreset ? ButtonActiveColor : ButtonBgColor;

            _suppressCallbacks = false;
        }

        private void UpdateTelemetry()
        {
            if (_telemetryText == null || oceanSimulation == null)
                return;

            OceanParameters p = oceanSimulation.Parameters;
            string idxFmt = oceanSimulation.Is32BitIndexFormat ? "UInt32" : "UInt16";
            _telemetryText.text = $"FPS: {_currentFps:F0} | N={(int)p.fftResolution} | {oceanSimulation.TotalVertices:N0} vtx ({idxFmt})";
        }

        /// <summary>Bold muted label with a "?" button that opens an explanation popup.</summary>
        private void CreateLabelWithInfo(Transform parent, string label, string info)
        {
            GameObject row = CreateHorizontalRow("Lbl_" + label, parent, 18f, 4f);
            Text t = CreateText("Text", row.transform, label, 12, FontStyle.Bold, TextMutedColor, TextAnchor.MiddleLeft);
            t.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            CreateButton("Info", row.transform, "?", ButtonBgColor, 18f, 18f, () => ShowInfo(label, info));
        }

        private Transform CreateSection(string title, Transform parent)
        {
            GameObject secGo = CreatePanel($"Sec_{title}", parent, SectionBgColor);
            VerticalLayoutGroup vlg = secGo.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(8, 8, 6, 8);
            vlg.spacing = 5f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            Text header = CreateText("SectionTitle", secGo.transform, title.ToUpperInvariant(), 11, FontStyle.Bold, SliderFillColor, TextAnchor.MiddleLeft);
            LayoutElement le = header.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 16f;

            return secGo.transform;
        }

        private void CreateSliderRow(Transform parent, string label, float min, float max, bool wholeNumbers,
            out Slider slider, out Text valueLabel, Action<float> onChanged, string info = null)
        {
            GameObject container = new GameObject($"Row_{label}");
            container.transform.SetParent(parent, false);
            VerticalLayoutGroup vlg = container.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 2f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            GameObject labelRow = CreateHorizontalRow("Labels", container.transform, 16f, 4f);
            Text nameText = CreateText("Name", labelRow.transform, label, 12, FontStyle.Normal, TextPrimaryColor, TextAnchor.MiddleLeft);
            LayoutElement nameLe = nameText.gameObject.AddComponent<LayoutElement>();
            nameLe.flexibleWidth = 1f;
            nameLe.preferredHeight = 16f;

            valueLabel = CreateText("Value", labelRow.transform, "0", 12, FontStyle.Bold, TextPrimaryColor, TextAnchor.MiddleRight);
            LayoutElement valLe = valueLabel.gameObject.AddComponent<LayoutElement>();
            valLe.preferredWidth = 86f;
            valLe.preferredHeight = 16f;

            if (!string.IsNullOrEmpty(info))
                CreateButton("Info", labelRow.transform, "?", ButtonBgColor, 18f, 16f, () => ShowInfo(label, info));

            slider = CreateSlider(container.transform, min, max, wholeNumbers);
            slider.onValueChanged.AddListener(v => onChanged?.Invoke(v));
        }

        private Slider CreateSlider(Transform parent, float min, float max, bool wholeNumbers)
        {
            GameObject sliderGo = new GameObject("Slider");
            sliderGo.transform.SetParent(parent, false);
            RectTransform sliderRect = sliderGo.AddComponent<RectTransform>();
            sliderRect.sizeDelta = new Vector2(0f, 18f);

            LayoutElement le = sliderGo.AddComponent<LayoutElement>();
            le.preferredHeight = 18f;

            Slider slider = sliderGo.AddComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = wholeNumbers;

            // Track background
            GameObject bg = CreatePanel("Background", sliderGo.transform, SliderTrackColor);
            RectTransform bgRect = bg.GetComponent<RectTransform>();
            bgRect.anchorMin = new Vector2(0f, 0.3f);
            bgRect.anchorMax = new Vector2(1f, 0.7f);
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;

            // Fill area
            GameObject fillArea = new GameObject("FillArea");
            fillArea.transform.SetParent(sliderGo.transform, false);
            RectTransform fillAreaRect = fillArea.AddComponent<RectTransform>();
            fillAreaRect.anchorMin = new Vector2(0f, 0.3f);
            fillAreaRect.anchorMax = new Vector2(1f, 0.7f);
            fillAreaRect.offsetMin = Vector2.zero;
            fillAreaRect.offsetMax = Vector2.zero;

            GameObject fill = CreatePanel("Fill", fillArea.transform, SliderFillColor);
            RectTransform fillRect = fill.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;

            // Handle slide area
            GameObject handleArea = new GameObject("HandleSlideArea");
            handleArea.transform.SetParent(sliderGo.transform, false);
            RectTransform handleAreaRect = handleArea.AddComponent<RectTransform>();
            handleAreaRect.anchorMin = Vector2.zero;
            handleAreaRect.anchorMax = Vector2.one;
            handleAreaRect.offsetMin = new Vector2(6f, 0f);
            handleAreaRect.offsetMax = new Vector2(-6f, 0f);

            GameObject handle = CreatePanel("Handle", handleArea.transform, TextPrimaryColor);
            RectTransform handleRect = handle.GetComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(12f, 16f);

            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.direction = Slider.Direction.LeftToRight;

            return slider;
        }

        private GameObject CreatePanel(string name, Transform parent, Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            Image img = go.AddComponent<Image>();
            img.color = color;
            return go;
        }

        private GameObject CreateHorizontalRow(string name, Transform parent, float height, float spacing)
        {
            GameObject row = new GameObject(name);
            row.transform.SetParent(parent, false);
            HorizontalLayoutGroup hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            return row;
        }

        private Text CreateText(string name, Transform parent, string content, int fontSize, FontStyle style, Color color, TextAnchor alignment)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.sizeDelta = new Vector2(0f, fontSize + 6f);
            Text txt = go.AddComponent<Text>();
            txt.font = _font;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = alignment;
            txt.raycastTarget = false;
            return txt;
        }

        private Button CreateButton(string name, Transform parent, string label, Color bgColor, float width, float height, Action onClick, bool flexibleWidth = false)
        {
            GameObject go = CreatePanel(name, parent, bgColor);
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            LayoutElement le = go.AddComponent<LayoutElement>();
            if (flexibleWidth)
                le.flexibleWidth = 1f;
            else if (width > 0f)
                le.preferredWidth = width;
            le.preferredHeight = height;

            Text txt = CreateText("Label", go.transform, label, 12, FontStyle.Bold, TextPrimaryColor, TextAnchor.MiddleCenter);
            RectTransform txtRect = txt.GetComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.offsetMin = Vector2.zero;
            txtRect.offsetMax = Vector2.zero;

            return btn;
        }
    }
}
