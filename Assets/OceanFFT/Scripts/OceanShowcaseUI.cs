using System;
using System.Collections.Generic;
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
    public class OceanShowcaseUI : MonoBehaviour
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

        private Slider _choppinessSlider;
        private Text _choppinessVal;
        private Slider _patchSizeSlider;
        private Text _patchSizeVal;
        private Slider _meshResSlider;
        private Text _meshResVal;
        private Slider _timeScaleSlider;
        private Text _timeScaleVal;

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

            EnsureInputSystemEventSystem();
            LoadFont();
            BuildUI();
            SyncUIFromParameters();
            Debug.Log($"[OceanShowcaseUI] UI initialized (oceanSimulation={(oceanSimulation != null ? oceanSimulation.name : "NULL")}).");
        }

        private void Update()
        {
            if (!Application.isPlaying)
                return;

            if (Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame)
                ToggleCollapse();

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

            CanvasScaler scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _canvasGo.AddComponent<GraphicRaycaster>();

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
            BuildTimeAndControlsSection(content.transform);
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

            // Top row: title + collapse button
            GameObject topRow = CreateHorizontalRow("TitleRow", header.transform, 28f, 6f);
            Text title = CreateText("Title", topRow.transform, "OCEAN IFFT", 15, FontStyle.Bold, TextPrimaryColor, TextAnchor.MiddleLeft);
            LayoutElement titleLe = title.gameObject.AddComponent<LayoutElement>();
            titleLe.flexibleWidth = 1f;
            titleLe.preferredHeight = 26f;

            Button collapseBtn = CreateButton("CollapseBtn", topRow.transform, "Zwiń [H]", ButtonBgColor, 82f, 26f, ToggleCollapse);
            _collapseBtnText = collapseBtn.GetComponentInChildren<Text>();

            _telemetryText = CreateText("Telemetry", header.transform, "FPS: -- | N: 256 | Mesh: --", 12, FontStyle.Normal, TextMutedColor, TextAnchor.MiddleLeft);
            LayoutElement telLe = _telemetryText.gameObject.AddComponent<LayoutElement>();
            telLe.preferredHeight = 18f;
        }

        private void BuildPresetsAndViewSection(Transform parent)
        {
            Transform sec = CreateSection("Presety i tryb widoku", parent);

            // Presets row
            CreateText("PresetsLbl", sec, "Presety morza", 12, FontStyle.Bold, TextMutedColor, TextAnchor.MiddleLeft).gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;
            GameObject presetRow = CreateHorizontalRow("PresetRow", sec, 28f, 6f);
            CreateButton("PresetCalm", presetRow.transform, "Spokojna", ButtonBgColor, 0f, 28f, () => ApplyPreset(OceanPresetType.Calm), flexibleWidth: true);
            CreateButton("PresetMod", presetRow.transform, "Wiatr", ButtonBgColor, 0f, 28f, () => ApplyPreset(OceanPresetType.Moderate), flexibleWidth: true);
            CreateButton("PresetStorm", presetRow.transform, "Sztorm", ButtonBgColor, 0f, 28f, () => ApplyPreset(OceanPresetType.Storm), flexibleWidth: true);

            // Debug view modes
            CreateText("ViewModeLbl", sec, "Tryb wizualizacji", 12, FontStyle.Bold, TextMutedColor, TextAnchor.MiddleLeft).gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;
            GameObject viewRow = CreateHorizontalRow("ViewRow", sec, 28f, 4f);
            AddViewButton(viewRow.transform, "Shaded", OceanDebugViewMode.Shaded);
            AddViewButton(viewRow.transform, "Grid", OceanDebugViewMode.Wireframe);
            AddViewButton(viewRow.transform, "Normals", OceanDebugViewMode.Normals);
        }

        private void BuildWindSection(Transform parent)
        {
            Transform sec = CreateSection("Wiatr i widmo Phillipsa", parent);

            CreateSliderRow(sec, "Prędkość wiatru", 1f, 40f, false,
                out _windSpeedSlider, out _windSpeedVal,
                v => UpdateParameters((ref OceanParameters p) => p.windSpeed = v));

            CreateSliderRow(sec, "Kierunek wiatru", 0f, 360f, false,
                out _windDirSlider, out _windDirVal,
                v => UpdateParameters((ref OceanParameters p) => p.windDirectionDeg = v));

            CreateSliderRow(sec, "Amplituda A", 0.0005f, 0.04f, false,
                out _amplitudeSlider, out _amplitudeVal,
                v => UpdateParameters((ref OceanParameters p) => p.amplitude = v));

            CreateSliderRow(sec, "Tłumienie małych fal l", 0.01f, 2.0f, false,
                out _smallWaveSlider, out _smallWaveVal,
                v => UpdateParameters((ref OceanParameters p) => p.smallWaveSuppression = v));

            CreateSliderRow(sec, "Kierunkowość fali", 1f, 8f, false,
                out _directionalSlider, out _directionalVal,
                v => UpdateParameters((ref OceanParameters p) => p.directionalPower = v));
        }

        private void BuildGeometrySection(Transform parent)
        {
            Transform sec = CreateSection("Geometria i IFFT", parent);

            CreateSliderRow(sec, "Choppiness λ", 0f, 2.5f, false,
                out _choppinessSlider, out _choppinessVal,
                v => UpdateParameters((ref OceanParameters p) => p.choppiness = v));

            CreateSliderRow(sec, "Rozmiar patcha L", 20f, 300f, false,
                out _patchSizeSlider, out _patchSizeVal,
                v => UpdateParameters((ref OceanParameters p) => p.patchSize = v));

            CreateText("FftResLbl", sec, "Rozdzielczość FFT (N)", 12, FontStyle.Bold, TextMutedColor, TextAnchor.MiddleLeft).gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;
            GameObject fftRow = CreateHorizontalRow("FftRow", sec, 26f, 4f);
            AddFftButton(fftRow.transform, "64", OceanFFTResolution.Res64);
            AddFftButton(fftRow.transform, "128", OceanFFTResolution.Res128);
            AddFftButton(fftRow.transform, "256", OceanFFTResolution.Res256);
            AddFftButton(fftRow.transform, "512", OceanFFTResolution.Res512);

            CreateSliderRow(sec, "Gęstość siatki mesha", 32f, 256f, true,
                out _meshResSlider, out _meshResVal,
                v => UpdateParameters((ref OceanParameters p) => p.meshResolution = Mathf.RoundToInt(v)));

            CreateText("TilesLbl", sec, "Liczba kafelków", 12, FontStyle.Bold, TextMutedColor, TextAnchor.MiddleLeft).gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;
            GameObject tileRow = CreateHorizontalRow("TileRow", sec, 26f, 6f);
            AddTileButton(tileRow.transform, "1×1", 1);
            AddTileButton(tileRow.transform, "3×3", 3);
            AddTileButton(tileRow.transform, "5×5", 5);
        }

        private void BuildTimeAndControlsSection(Transform parent)
        {
            Transform sec = CreateSection("Czas i kamera", parent);

            CreateSliderRow(sec, "Prędkość czasu", 0f, 3f, false,
                out _timeScaleSlider, out _timeScaleVal,
                v => UpdateParameters((ref OceanParameters p) => p.timeScale = v));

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

            Text help = CreateText("HelpText", sec, "Kamera: PPM + ruch myszy | WASD + Q/E | Shift: szybko | Rolka: zoom | H: ukryj UI", 11, FontStyle.Normal, TextMutedColor, TextAnchor.UpperLeft);
            help.horizontalOverflow = HorizontalWrapMode.Wrap;
            help.verticalOverflow = VerticalWrapMode.Overflow;
            help.gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;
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

            _choppinessSlider.SetValueWithoutNotify(p.choppiness);
            _choppinessVal.text = $"{p.choppiness:F2}";

            _patchSizeSlider.SetValueWithoutNotify(p.patchSize);
            _patchSizeVal.text = $"{p.patchSize:F0} m";

            _meshResSlider.SetValueWithoutNotify(p.meshResolution);
            _meshResVal.text = $"{p.meshResolution}×{p.meshResolution}";

            _timeScaleSlider.SetValueWithoutNotify(p.timeScale);
            _timeScaleVal.text = $"{p.timeScale:F2}×";

            if (_pauseBtnText != null)
                _pauseBtnText.text = p.paused ? "Wznów" : "Pauza";

            foreach (KeyValuePair<OceanFFTResolution, Image> kv in _fftButtons)
                kv.Value.color = kv.Key == p.fftResolution ? ButtonActiveColor : ButtonBgColor;

            foreach (KeyValuePair<int, Image> kv in _tileButtons)
                kv.Value.color = kv.Key == p.tileCountX ? ButtonActiveColor : ButtonBgColor;

            foreach (KeyValuePair<OceanDebugViewMode, Image> kv in _viewButtons)
                kv.Value.color = kv.Key == p.debugViewMode ? ButtonActiveColor : ButtonBgColor;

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
            out Slider slider, out Text valueLabel, Action<float> onChanged)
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
