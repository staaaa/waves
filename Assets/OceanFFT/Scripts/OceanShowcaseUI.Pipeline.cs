using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace OceanFFT
{
    public partial class OceanShowcaseUI
    {
        private const float PipelinePanelWidth = 420f;
        private const int PlotWidth = 388;
        private const int PlotHeight = 170;
        private const int StageIfft = 3;

        private sealed class PipelineStageView
        {
            public string Title;
            public string Description;
            public OceanVisMode Mode;
            public int Component;
            public bool IsSpectrum; // centered k-space image: log range, marks, click to isolate modes
            public Func<OceanFFTSolver, Texture> Source;
            public Image Frame;
            public RawImage Thumb;
            public RenderTexture Vis;
        }

        private readonly List<PipelineStageView> _stages = new List<PipelineStageView>();
        private GameObject _pipelinePanelGo;
        private bool _pipelineVisible;
        private int _selectedStage;
        private int _visResolution;

        private RawImage _bigView;
        private Text _bigTitle;
        private Text _bigBody;
        private Slider _stageSlider;
        private Text _stageVal;
        private Slider _logOffsetSlider;
        private Text _logOffsetVal;

        private Text _modeListText;
        private Text _pairingBtnText;
        private Text _equalAmpBtnText;
        private Slider _modeAmpSlider;
        private Text _modeAmpVal;
        private Slider _bandMinSlider;
        private Text _bandMinVal;
        private Slider _bandMaxSlider;
        private Text _bandMaxVal;

        private RawImage _plotImage;
        private Texture2D _plotTex;
        private Color32[] _plotPixels;
        private Text _plotLegend;
        private Text _statsText;
        private float _statsTimer;

        // Spectrum analysis cache (RMS height + plot are recomputed only when their inputs change).
        private bool _analysisValid;
        private OceanParameters _analysisParams;
        private float _analysisBandMin;
        private float _analysisBandMax;
        private float _rmsHeight;
        private float _rmsHeightGeometry;

        private void BuildPipelinePanel(Transform canvasTransform)
        {
            _pipelinePanelGo = CreatePanel("PipelinePanel", canvasTransform, PanelBgColor);
            RectTransform rt = _pipelinePanelGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-16f, -16f);
            rt.sizeDelta = new Vector2(PipelinePanelWidth, 1048f);

            VerticalLayoutGroup rootLayout = _pipelinePanelGo.AddComponent<VerticalLayoutGroup>();
            rootLayout.padding = new RectOffset(8, 8, 8, 8);
            rootLayout.spacing = 6f;
            rootLayout.childControlWidth = true;
            rootLayout.childControlHeight = true;
            rootLayout.childForceExpandWidth = true;
            rootLayout.childForceExpandHeight = false;

            GameObject header = CreatePanel("Header", _pipelinePanelGo.transform, HeaderBgColor);
            HorizontalLayoutGroup hlg = header.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(10, 8, 6, 6);
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;
            LayoutElement headerLe = header.AddComponent<LayoutElement>();
            headerLe.preferredHeight = 40f;
            headerLe.flexibleHeight = 0f;
            Text title = CreateText("Title", header.transform, "POTOK FFT NA GPU", 15, FontStyle.Bold, TextPrimaryColor, TextAnchor.MiddleLeft);
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            CreateButton("CloseBtn", header.transform, "Zamknij [P]", ButtonBgColor, 96f, 28f, TogglePipelinePanel);

            Transform content = CreateScrollContent(_pipelinePanelGo.transform);

            BuildStageSection(content);
            BuildIsolationSection(content);
            BuildPlotSection(content);
            BuildStatsSection(content);

            _pipelinePanelGo.SetActive(false);
        }

        private Transform CreateScrollContent(Transform parent)
        {
            GameObject scrollGo = new GameObject("ScrollBody");
            scrollGo.transform.SetParent(parent, false);
            scrollGo.AddComponent<RectTransform>();
            scrollGo.AddComponent<LayoutElement>().flexibleHeight = 1f;

            ScrollRect scrollRect = scrollGo.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 28f;

            GameObject viewport = new GameObject("Viewport");
            viewport.transform.SetParent(scrollGo.transform, false);
            RectTransform vpRect = viewport.AddComponent<RectTransform>();
            vpRect.anchorMin = Vector2.zero;
            vpRect.anchorMax = Vector2.one;
            vpRect.offsetMin = Vector2.zero;
            vpRect.offsetMax = Vector2.zero;
            viewport.AddComponent<Image>().color = Color.clear;
            viewport.AddComponent<RectMask2D>();

            GameObject content = new GameObject("Content");
            content.transform.SetParent(viewport.transform, false);
            RectTransform contentRect = content.AddComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.sizeDelta = Vector2.zero;

            VerticalLayoutGroup layout = content.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scrollRect.viewport = vpRect;
            scrollRect.content = contentRect;
            return content.transform;
        }

        private void BuildStageSection(Transform parent)
        {
            Transform sec = CreateSection("Etapy potoku", parent);

            AddStage("1. H0(k)", OceanVisMode.ComplexLogPolar, 0, true, s => s.InitialSpectrum,
                "Widmo startowe h0(k) = (ξr + i·ξi)·√(P(k)·Δk²/2), ξ ~ N(0,1). Środek obrazu to k = 0; piksel (i, j) to mod " +
                "n = i - N/2, m = j - N/2. Jasność = log|h0|, kolor = faza. Widać płatek energii wzdłuż wiatru oraz wyzerowany " +
                "pierwszy wiersz i kolumnę (Nyquist). Liczone tylko przy zmianie parametrów widma.\nKliknij piksel, aby wyizolować falę.");
            AddStage("2. ω(k)", OceanVisMode.UnsignedScalar, 2, false, s => s.InitialSpectrum,
                "Relacja dyspersji dla głębokiej wody: ω(k) = √(g·|k|). Rośnie od środka (k = 0) na zewnątrz. Prędkość fazowa " +
                "c = ω/k = √(g/k): długie fale (blisko środka) biegną szybciej niż krótkie. Zapisana w kanale z tekstury h0.");
            AddStage("3. H(k,t)", OceanVisMode.ComplexLogPolar, 0, true, s => s.DebugSpectrum,
                "Widmo w chwili t: H(k,t) = h0(k)·e^(iωt) + h0*(-k)·e^(-iωt). Moduł prawie się nie zmienia, obracają się fazy " +
                "(kolory) - każdy pierścień z inną prędkością ω(k). Ta postać daje H(-k,t) = H*(k,t), więc wynik IFFT jest " +
                "rzeczywisty. Zawiera już filtr pasmowy i izolację modów.\nKliknij piksel, aby wyizolować falę.");
            AddStage("4. Etap IFFT", OceanVisMode.ComplexLogPolar, 0, false, s => s.DebugStageTexture, string.Empty);
            AddStage("5. h(x)", OceanVisMode.SignedScalar, 1, false, s => s.DisplacementMap,
                "Wysokość h(x) po IFFT i korekcie znaku (-1)^(x+y). Czerwony = grzbiet, niebieski = dolina. Tekstura jest " +
                "okresowa, stąd bezszwowe kafelki.");
            AddStage("6. D(x)", OceanVisMode.Vector2D, 0, false, s => s.DisplacementMap,
                "Poziome przesunięcie λ·D(x) (fale „choppy”): kolor = kierunek, nasycenie = długość. D = IFFT(-i·k/|k|·H). " +
                "Dx i Dz liczone jedną zespoloną IFFT jako Dx + i·Dz, co działa, bo oba widma są hermitowskie.");
            AddStage("7. Normalne", OceanVisMode.NormalRgb, 0, false, s => s.NormalMap,
                "Normalna n = normalize(-∂h/∂x, 1, -∂h/∂z). Pochodne liczone w dziedzinie częstotliwości: ∂h/∂x = IFFT(i·kx·H) - " +
                "dokładnie, bez różnic skończonych. Spakowane jako Sx + i·Sz w drugiej teksturze. Bez filtra geometrii.");
            AddStage("8. Jakobian J", OceanVisMode.Jacobian, 3, false, s => s.DisplacementMap,
                "J = (1 + ∂Dx/∂x)(1 + ∂Dz/∂z) - (∂Dx/∂z)(∂Dz/∂x): jak zmienia się pole powierzchni po przesunięciu. " +
                "Biały: J ≈ 1, pomarańczowy: ściśnięcie (ostre grzbiety), niebieski: rozciągnięcie, fiolet: J < 0: " +
                "powierzchnia przechodzi sama przez siebie (łamanie fali).");
            AddStage("9. Piana", OceanVisMode.UnsignedScalar, 3, false, s => s.NormalMap,
                "Piana = max(nowa, poprzednia·e^(-dt/τ)), nowa = saturate((próg - J)/0,3). Przechowywana w kanale w tekstury " +
                "normalnych i kumulowana między klatkami.");

            GameObject grid = new GameObject("StageGrid");
            grid.transform.SetParent(sec, false);
            grid.AddComponent<RectTransform>();
            GridLayoutGroup glg = grid.AddComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(124f, 142f);
            glg.spacing = new Vector2(8f, 6f);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 3;
            grid.AddComponent<LayoutElement>().preferredHeight = 3f * 142f + 2f * 6f;

            for (int i = 0; i < _stages.Count; i++)
                BuildStageCell(grid.transform, i);

            GameObject bigHeader = CreateHorizontalRow("BigHeader", sec, 24f, 6f);
            _bigTitle = CreateText("BigTitle", bigHeader.transform, string.Empty, 13, FontStyle.Bold, TextPrimaryColor, TextAnchor.MiddleLeft);
            _bigTitle.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            CreateButton("ResetModesBtn", bigHeader.transform, "Resetuj fale", ButtonBgColor, 104f, 24f, ResetIsolatedModes);

            GameObject bigGo = new GameObject("BigView");
            bigGo.transform.SetParent(sec, false);
            bigGo.AddComponent<RectTransform>();
            _bigView = bigGo.AddComponent<RawImage>();
            _bigView.color = Color.white;
            bigGo.AddComponent<LayoutElement>().preferredHeight = 388f;
            OceanUIClickArea bigClick = bigGo.AddComponent<OceanUIClickArea>();
            bigClick.Clicked = OnBigViewClicked;

            _bigBody = CreateText("BigBody", sec, string.Empty, 11, FontStyle.Normal, TextPrimaryColor, TextAnchor.UpperLeft);
            _bigBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            _bigBody.verticalOverflow = VerticalWrapMode.Overflow;
            _bigBody.gameObject.AddComponent<LayoutElement>().preferredHeight = 120f;

            CreateSliderRow(sec, "Etap IFFT (przejścia motylkowe)", 0f, 16f, true,
                out _stageSlider, out _stageVal, v => SelectStage(StageIfft), InfoText.StageSlider);

            CreateSliderRow(sec, "Jasność podglądu zespolonego (log10)", -4f, 4f, false,
                out _logOffsetSlider, out _logOffsetVal, v => { }, InfoText.LogRange);
            _logOffsetSlider.SetValueWithoutNotify(0f);

            SelectStage(0);
        }

        private void AddStage(string title, OceanVisMode mode, int component, bool isSpectrum, Func<OceanFFTSolver, Texture> source, string description)
        {
            _stages.Add(new PipelineStageView
            {
                Title = title,
                Description = description,
                Mode = mode,
                Component = component,
                IsSpectrum = isSpectrum,
                Source = source
            });
        }

        private void BuildStageCell(Transform parent, int index)
        {
            PipelineStageView stage = _stages[index];

            GameObject cell = CreatePanel("Stage_" + index, parent, SectionBgColor);
            stage.Frame = cell.GetComponent<Image>();
            VerticalLayoutGroup vlg = cell.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(3, 3, 3, 2);
            vlg.spacing = 2f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            GameObject thumbGo = new GameObject("Thumb");
            thumbGo.transform.SetParent(cell.transform, false);
            thumbGo.AddComponent<RectTransform>();
            stage.Thumb = thumbGo.AddComponent<RawImage>();
            stage.Thumb.raycastTarget = false;
            thumbGo.AddComponent<LayoutElement>().preferredHeight = 118f;

            Text label = CreateText("Label", cell.transform, stage.Title, 11, FontStyle.Bold, TextPrimaryColor, TextAnchor.MiddleCenter);
            label.gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;

            OceanUIClickArea click = cell.AddComponent<OceanUIClickArea>();
            click.Clicked = _ => SelectStage(index);
        }

        private void BuildIsolationSection(Transform parent)
        {
            Transform sec = CreateSection("Izolacja fal i filtr pasmowy", parent);

            CreateLabelWithInfo(sec, "Kliknij piksel widma (etap 1 lub 3) powyżej", InfoText.Isolation);

            _modeListText = CreateText("ModeList", sec, string.Empty, 11, FontStyle.Normal, TextPrimaryColor, TextAnchor.UpperLeft);
            _modeListText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _modeListText.verticalOverflow = VerticalWrapMode.Overflow;
            _modeListText.gameObject.AddComponent<LayoutElement>().preferredHeight = 64f;

            GameObject row = CreateHorizontalRow("IsoRow", sec, 26f, 4f);
            CreateButton("ClearModes", row.transform, "Wyczyść", ButtonBgColor, 0f, 26f, () =>
            {
                if (oceanSimulation != null)
                    oceanSimulation.SpectrumFilter.modes.Clear();
            }, flexibleWidth: true);
            Button pairBtn = CreateButton("PairBtn", row.transform, "Para: tak", ButtonBgColor, 0f, 26f, () =>
            {
                if (oceanSimulation != null)
                    oceanSimulation.SpectrumFilter.keepHermitianPartner = !oceanSimulation.SpectrumFilter.keepHermitianPartner;
            }, flexibleWidth: true);
            _pairingBtnText = pairBtn.GetComponentInChildren<Text>();
            Button ampBtn = CreateButton("EqualAmpBtn", row.transform, "Równa amp.: tak", ButtonBgColor, 0f, 26f, () =>
            {
                if (oceanSimulation != null)
                    oceanSimulation.SpectrumFilter.equalAmplitude = !oceanSimulation.SpectrumFilter.equalAmplitude;
            }, flexibleWidth: true);
            _equalAmpBtnText = ampBtn.GetComponentInChildren<Text>();

            CreateSliderRow(sec, "Amplituda wybranych fal", 0.1f, 4f, false,
                out _modeAmpSlider, out _modeAmpVal, v =>
                {
                    if (oceanSimulation != null)
                        oceanSimulation.SpectrumFilter.modeAmplitude = v;
                });

            CreateSliderRow(sec, "Pasmo: min. promień modu r", 0f, 182f, false,
                out _bandMinSlider, out _bandMinVal, v =>
                {
                    if (oceanSimulation == null)
                        return;
                    OceanSpectrumFilter f = oceanSimulation.SpectrumFilter;
                    f.bandMinMode = v;
                    if (f.bandMaxMode < v)
                        f.bandMaxMode = v;
                }, InfoText.BandPass);

            CreateSliderRow(sec, "Pasmo: maks. promień modu r", 0f, 182f, false,
                out _bandMaxSlider, out _bandMaxVal, v =>
                {
                    if (oceanSimulation == null)
                        return;
                    OceanSpectrumFilter f = oceanSimulation.SpectrumFilter;
                    int n = (int)oceanSimulation.Parameters.fftResolution;
                    f.bandMaxMode = v >= OceanSpectrumFilter.MaxModeRadius(n) - 0.01f ? float.MaxValue : v;
                    if (f.bandMinMode > v)
                        f.bandMinMode = v;
                }, InfoText.BandPass);

            CreateButton("ResetFilter", sec, "Resetuj filtry (pełne widmo)", ButtonBgColor, 0f, 26f, () =>
            {
                if (oceanSimulation != null)
                    oceanSimulation.SpectrumFilter.ResetAll();
            });
        }

        private void BuildPlotSection(Transform parent)
        {
            Transform sec = CreateSection("Widmo 1D P(k)", parent);
            CreateLabelWithInfo(sec, "P(k) wzdłuż wiatru, skala log-log", InfoText.SpectrumPlot);

            _plotTex = new Texture2D(PlotWidth, PlotHeight, TextureFormat.RGBA32, false)
            {
                name = "OceanSpectrumPlot",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            _plotPixels = new Color32[PlotWidth * PlotHeight];

            GameObject plotGo = new GameObject("Plot");
            plotGo.transform.SetParent(sec, false);
            plotGo.AddComponent<RectTransform>();
            _plotImage = plotGo.AddComponent<RawImage>();
            _plotImage.texture = _plotTex;
            _plotImage.raycastTarget = false;
            plotGo.AddComponent<LayoutElement>().preferredHeight = PlotHeight;

            _plotLegend = CreateText("Legend", sec, string.Empty, 11, FontStyle.Normal, TextPrimaryColor, TextAnchor.UpperLeft);
            _plotLegend.supportRichText = true;
            _plotLegend.horizontalOverflow = HorizontalWrapMode.Wrap;
            _plotLegend.verticalOverflow = VerticalWrapMode.Overflow;
            _plotLegend.gameObject.AddComponent<LayoutElement>().preferredHeight = 100f;
        }

        private void BuildStatsSection(Transform parent)
        {
            Transform sec = CreateSection("Statystyki symulacji", parent);
            _statsText = CreateText("Stats", sec, string.Empty, 11, FontStyle.Normal, TextPrimaryColor, TextAnchor.UpperLeft);
            _statsText.supportRichText = true;
            _statsText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _statsText.verticalOverflow = VerticalWrapMode.Overflow;
            _statsText.gameObject.AddComponent<LayoutElement>().preferredHeight = 196f;
        }

        private void TogglePipelinePanel()
        {
            SetPipelineVisible(!_pipelineVisible);
        }

        private void SetPipelineVisible(bool visible)
        {
            _pipelineVisible = visible;
            if (_pipelinePanelGo != null)
                _pipelinePanelGo.SetActive(visible);
            if (!visible && oceanSimulation != null && oceanSimulation.Solver != null)
                oceanSimulation.Solver.DebugCaptureEnabled = false;
        }

        private void SelectStage(int index)
        {
            if (index < 0 || index >= _stages.Count)
                return;

            _selectedStage = index;
            for (int i = 0; i < _stages.Count; i++)
            {
                if (_stages[i].Frame != null)
                    _stages[i].Frame.color = i == index ? ButtonActiveColor : SectionBgColor;
            }
        }

        /// <summary>Sets the IFFT stage scrubber (clamped to the current pass count) and selects the IFFT view.</summary>
        private void SetIfftStage(int pass)
        {
            if (_stageSlider == null)
                return;

            OceanFFTSolver solver = oceanSimulation != null ? oceanSimulation.Solver : null;
            if (solver != null && solver.IfftPassCount > 0)
                _stageSlider.maxValue = solver.IfftPassCount;
            _stageSlider.SetValueWithoutNotify(Mathf.Clamp(pass, 0, Mathf.RoundToInt(_stageSlider.maxValue)));
            SelectStage(StageIfft);
        }

        /// <summary>
        /// Undoes waves toggled by clicking the spectrum: inside the tour back to the current step's selection,
        /// otherwise back to the full spectrum. Band-pass is left as it is.
        /// </summary>
        private void ResetIsolatedModes()
        {
            if (oceanSimulation == null)
                return;

            OceanSpectrumFilter filter = oceanSimulation.SpectrumFilter;
            if (TourActive)
            {
                filter.modes.Clear();
                filter.modes.AddRange(_tourStepFilter.modes);
                filter.keepHermitianPartner = _tourStepFilter.keepHermitianPartner;
                filter.equalAmplitude = _tourStepFilter.equalAmplitude;
                filter.modeAmplitude = _tourStepFilter.modeAmplitude;
            }
            else
            {
                filter.modes.Clear();
            }
        }

        private void OnBigViewClicked(Vector2 uv)
        {
            if (oceanSimulation == null || _selectedStage < 0 || _selectedStage >= _stages.Count)
                return;
            if (!_stages[_selectedStage].IsSpectrum)
                return;

            int n = (int)oceanSimulation.Parameters.fftResolution;
            int i = Mathf.Clamp(Mathf.FloorToInt(uv.x * n), 0, n - 1);
            int j = Mathf.Clamp(Mathf.FloorToInt(uv.y * n), 0, n - 1);
            oceanSimulation.SpectrumFilter.ToggleMode(new Vector2Int(i - n / 2, j - n / 2), n);
        }

        private void UpdatePipelinePanel()
        {
            if (_pipelinePanelGo == null || oceanSimulation == null)
                return;

            OceanFFTSolver solver = oceanSimulation.Solver;
            if (solver == null)
                return;

            solver.DebugCaptureEnabled = _pipelineVisible;
            if (!_pipelineVisible || solver.Resolution == 0)
                return;

            int n = solver.Resolution;
            EnsureVisTextures(n);

            OceanParameters p = oceanSimulation.Parameters;
            OceanSpectrumFilter filter = oceanSimulation.SpectrumFilter;

            SyncPipelineControls(solver, p, filter, n);
            solver.DebugStage = Mathf.RoundToInt(_stageSlider.value);

            float heightRange = Mathf.Max(p.EstimateMaxWaveHeight() * 0.65f, 1f);
            if (filter.IsolationActive && filter.equalAmplitude)
                heightRange = Mathf.Max(filter.modeAmplitude, 0.1f);
            float logOffset = _logOffsetSlider.value;
            float omegaMax = OceanSpectrumMath.Omega(OceanSpectrumMath.ModeSpacing(p) * OceanSpectrumFilter.MaxModeRadius(n));

            for (int i = 0; i < _stages.Count; i++)
            {
                PipelineStageView stage = _stages[i];
                Texture src = stage.Source(solver);
                if (src == null || stage.Vis == null)
                    continue;

                float range = 1f;
                float logMin = -5f + logOffset;
                float logMax = 0f + logOffset;
                switch (i)
                {
                    case 1:
                        range = Mathf.Max(omegaMax, 0.01f);
                        break;
                    case StageIfft:
                        // Partial sums grow from spectrum amplitudes towards metres.
                        logMin = -4f + logOffset;
                        logMax = 1f + logOffset;
                        break;
                    case 4:
                    case 5:
                        range = heightRange;
                        break;
                }

                solver.Visualize(src, stage.Vis, stage.Mode, stage.Component, range, 0f, logMin, logMax,
                    stage.IsSpectrum ? filter : null);
            }

            PipelineStageView selected = _stages[_selectedStage];
            _bigView.texture = selected.Vis;
            _bigTitle.text = selected.Title + (selected.IsSpectrum ? "  (kliknij piksel = fala)" : string.Empty);
            _bigBody.text = _selectedStage == StageIfft ? BuildIfftStageDescription(solver) : selected.Description;

            RefreshSpectrumAnalysis(p, filter, n);

            _statsTimer -= Time.unscaledDeltaTime;
            if (_statsTimer <= 0f)
            {
                _statsTimer = 0.25f;
                UpdateStatsText(solver, p);
                UpdateModeListText(p, filter, n);
            }
        }

        private void SyncPipelineControls(OceanFFTSolver solver, in OceanParameters p, OceanSpectrumFilter filter, int n)
        {
            int passes = solver.IfftPassCount;
            if (!Mathf.Approximately(_stageSlider.maxValue, passes))
                _stageSlider.maxValue = passes;
            int stage = Mathf.RoundToInt(_stageSlider.value);
            _stageVal.text = $"{stage} / {passes}";

            _logOffsetVal.text = $"{_logOffsetSlider.value:+0.0;-0.0;0.0}";

            float maxR = OceanSpectrumFilter.MaxModeRadius(n);
            if (!Mathf.Approximately(_bandMinSlider.maxValue, maxR))
            {
                _bandMinSlider.maxValue = maxR;
                _bandMaxSlider.maxValue = maxR;
            }

            float patch = Mathf.Max(p.patchSize, 0.1f);
            _bandMinSlider.SetValueWithoutNotify(Mathf.Min(filter.bandMinMode, maxR));
            _bandMinVal.text = filter.bandMinMode <= 0.01f ? "off" : $"r ≥ {filter.bandMinMode:F0} ({patch / filter.bandMinMode:F1} m)";

            bool maxOff = filter.IsBandMaxOff(n);
            _bandMaxSlider.SetValueWithoutNotify(maxOff ? maxR : filter.bandMaxMode);
            _bandMaxVal.text = maxOff ? "off" : (filter.bandMaxMode < 0.5f ? "r ≤ 0" : $"r ≤ {filter.bandMaxMode:F0} ({patch / filter.bandMaxMode:F1} m)");

            _modeAmpSlider.SetValueWithoutNotify(filter.modeAmplitude);
            _modeAmpVal.text = $"{filter.modeAmplitude:F2} m";
            _pairingBtnText.text = filter.keepHermitianPartner ? "Para: tak" : "Para: NIE";
            _equalAmpBtnText.text = filter.equalAmplitude ? "Równa amp.: tak" : "Równa amp.: nie";
        }

        private string BuildIfftStageDescription(OceanFFTSolver solver)
        {
            int log2 = solver.Log2N;
            int passes = solver.IfftPassCount;
            int s = Mathf.Clamp(Mathf.RoundToInt(_stageSlider.value), 0, passes);
            long n = solver.Resolution;
            StringBuilder sb = new StringBuilder();

            if (s == 0)
            {
                sb.Append("Etap 0: wejście IFFT, czyli widmo H(k,t) (indeksy wyśrodkowane, k = 0 w środku). ");
            }
            else
            {
                bool horizontal = s <= log2;
                int local = horizontal ? s : s - log2;
                int span = 1 << (local - 1);
                sb.Append(horizontal ? $"Przejście poziome {local}/{log2}: " : $"Przejście pionowe {local}/{log2}: ");
                sb.Append($"motylek X = p ± W·q, W = e^(+2πi·j/{2 * span}), odległość par = {span}. ");
                sb.Append(horizontal
                    ? "Każdy wiersz to osobna 1D IFFT. "
                    : "Wiersze są już przekształcone, teraz kolumny. ");
                if (local == 1)
                    sb.Append("Pierwsze przejście czyta dane w odwróconej kolejności bitów indeksu (bit reversal). ");
            }

            if (s == passes)
                sb.Append("Wynik przed korektą: widać szachownicę (-1)^(x+y) - skutek wyśrodkowania widma (mod n zapisany " +
                          "w pikselu n + N/2). Kernel FinalizeTextures mnoży przez (-1)^(x+y) i daje h(x) z etapu 5. ");
            else if (s == log2)
                sb.Append("Po wszystkich przejściach poziomych dane są „pół w przestrzeni, pół w częstotliwości”. ");

            sb.Append($"\nKoszt na pole: N²·2·log2 N = {FormatCount(n * n * 2 * log2)} mnożeń zespolonych, naiwna DFT: N^4 = {FormatCount(n * n * n * n)}.");
            return sb.ToString();
        }

        private void UpdateModeListText(in OceanParameters p, OceanSpectrumFilter filter, int n)
        {
            if (_modeListText == null)
                return;

            if (!filter.IsolationActive)
            {
                _modeListText.text = $"Brak izolacji - pełne widmo: {n}×{n} = {(long)n * n:N0} fal.";
                return;
            }

            float dk = OceanSpectrumMath.ModeSpacing(p);
            float patch = Mathf.Max(p.patchSize, 0.1f);
            StringBuilder sb = new StringBuilder();
            sb.Append($"Wybrane fale ({filter.modes.Count}/{OceanSpectrumFilter.MaxModes}):\n");
            for (int i = 0; i < filter.modes.Count; i++)
            {
                Vector2Int m = filter.modes[i];
                float r = Mathf.Sqrt(m.x * m.x + m.y * m.y);
                float lambda = patch / Mathf.Max(r, 1e-3f);
                float dir = Mathf.Atan2(m.y, m.x) * Mathf.Rad2Deg;
                float period = 2f * Mathf.PI / Mathf.Max(OceanSpectrumMath.Omega(r * dk), 1e-4f);
                float speed = lambda / period;
                if (i > 0)
                    sb.Append(i % 2 == 0 ? "\n" : "   ");
                sb.Append($"({m.x},{m.y}): λ={lambda:F1} m, {dir:F0}°, T={period:F1} s, c={speed:F1} m/s");
            }
            _modeListText.text = sb.ToString();
        }

        private void UpdateStatsText(OceanFFTSolver solver, in OceanParameters p)
        {
            if (_statsText == null)
                return;

            int n = (int)p.fftResolution;
            int log2 = Mathf.Max(solver.Log2N, 1);
            float patch = Mathf.Max(p.patchSize, 0.1f);
            float dk = OceanSpectrumMath.ModeSpacing(p);
            float lw = OceanSpectrumMath.WindLength(p);
            float kp = OceanSpectrumMath.PeakWaveNumber(p);
            float lambdaP = 2f * Mathf.PI / kp;
            float periodP = 2f * Mathf.PI / Mathf.Max(OceanSpectrumMath.Omega(kp), 1e-4f);
            float spacing = patch / Mathf.Max(p.meshResolution, 1);
            long modes = (long)n * n;
            long fftMul = 3L * modes * 2L * log2;
            double dftMul = 3.0 * modes * modes;

            StringBuilder sb = new StringBuilder();
            sb.Append($"t = {oceanSimulation.SimulationTime:F2} s,  N = {n},  L = {patch:F0} m,  Δk = 2π/L = {dk:F4} rad/m\n");
            sb.Append($"Fale (mody): N² = {modes:N0},  przejścia IFFT na klatkę: 2·log2 N = {2 * log2}\n");
            sb.Append($"Najdłuższa fala: L = {patch:F0} m,  najkrótsza (Nyquist FFT): 2L/N = {2f * patch / n:F2} m\n");
            sb.Append($"Siatka mesha: odstęp {spacing:F2} m → najkrótsza fala w geometrii ≈ {2f * spacing:F2} m\n");
            sb.Append($"Wiatr: L_w = V²/g = {lw:F1} m,  szczyt widma λ_p = {lambdaP:F0} m,  T_p = {periodP:F1} s\n");
            if (lambdaP > patch)
                sb.Append($"<color=#FFB347>Uwaga: λ_p > L - patch za mały dla tego wiatru (widoczne kafelkowanie).</color>\n");
            sb.Append($"RMS wysokości σ_h = {_rmsHeight:F2} m (po filtrze geometrii {_rmsHeightGeometry:F2} m),  H_s ≈ 4σ = {4f * _rmsHeight:F1} m\n");
            sb.Append($"Koszt FFT/klatkę (3 pola: h, D, nachylenia): {FormatCount(fftMul)} mnożeń zesp.\n");
            sb.Append($"Naiwna DFT tego samego: {FormatCount(dftMul)}  ({dftMul / Math.Max(fftMul, 1L):F0}× więcej)");
            _statsText.text = sb.ToString();
        }

        private static string FormatCount(double value)
        {
            if (value >= 1e12) return $"{value / 1e12:F1} T";
            if (value >= 1e9) return $"{value / 1e9:F1} G";
            if (value >= 1e6) return $"{value / 1e6:F1} M";
            if (value >= 1e3) return $"{value / 1e3:F1} k";
            return $"{value:F0}";
        }

        private void RefreshSpectrumAnalysis(in OceanParameters p, OceanSpectrumFilter filter, int n)
        {
            bool same = _analysisValid
                && p.SpectrumEquals(_analysisParams)
                && Mathf.Approximately(p.geometryCutoff, _analysisParams.geometryCutoff)
                && p.meshResolution == _analysisParams.meshResolution
                && Mathf.Approximately(filter.bandMinMode, _analysisBandMin)
                && Mathf.Approximately(filter.bandMaxMode, _analysisBandMax);
            if (same)
                return;

            _analysisValid = true;
            _analysisParams = p;
            _analysisBandMin = filter.bandMinMode;
            _analysisBandMax = filter.bandMaxMode;

            OceanSpectrumMath.RmsHeights(p, filter, out _rmsHeight, out _rmsHeightGeometry);
            DrawSpectrumPlot(p, filter, n);
        }

        private void DrawSpectrumPlot(in OceanParameters p, OceanSpectrumFilter filter, int n)
        {
            if (_plotTex == null || _plotPixels == null)
                return;

            Color32 bg = new Color32(16, 25, 38, 255);
            Color32 bgOutside = new Color32(6, 9, 14, 255);
            Color32 bgRejected = new Color32(40, 18, 24, 255);
            Color32 grid = new Color32(42, 58, 80, 255);
            Color32 curve = new Color32(238, 242, 250, 255);
            Color32 curveGeo = new Color32(70, 200, 230, 255);
            Color32 colFund = new Color32(255, 213, 74, 255);
            Color32 colPeak = new Color32(255, 255, 255, 255);
            Color32 colNyq = new Color32(240, 80, 70, 255);
            Color32 colMesh = new Color32(255, 150, 40, 255);
            Color32 colBand = new Color32(90, 220, 120, 255);

            float dk = OceanSpectrumMath.ModeSpacing(p);
            float patch = Mathf.Max(p.patchSize, 0.1f);
            float kNyq = dk * n * 0.5f;                           // PI N / L along an axis
            float kCorner = dk * OceanSpectrumFilter.MaxModeRadius(n);
            float kMesh = Mathf.PI * Mathf.Max(p.meshResolution, 1) / patch;
            float kPeak = OceanSpectrumMath.PeakWaveNumber(p);
            float kLo = Mathf.Min(dk, kPeak) * 0.4f;
            float kHi = Mathf.Max(kCorner, kMesh) * 1.6f;
            float lx0 = Mathf.Log10(kLo);
            float lx1 = Mathf.Log10(kHi);
            float l = OceanSpectrumMath.GeometryCutoffLength(p);
            bool bandActive = filter.BandActive(n);

            float[] yLog = new float[PlotWidth];
            float[] yGeo = new float[PlotWidth];
            float maxLog = -60f;
            for (int x = 0; x < PlotWidth; x++)
            {
                float k = Mathf.Pow(10f, lx0 + (x + 0.5f) / PlotWidth * (lx1 - lx0));
                float pk = OceanSpectrumMath.Phillips(p, k, 1f);
                yLog[x] = pk > 0f ? Mathf.Log10(pk) : -60f;
                float pg = pk * Mathf.Exp(-2f * k * k * l * l);
                yGeo[x] = pg > 0f ? Mathf.Log10(pg) : -60f;
                maxLog = Mathf.Max(maxLog, yLog[x]);
            }

            float top = maxLog + 0.5f;
            float bottom = top - 8f;

            for (int x = 0; x < PlotWidth; x++)
            {
                float k = Mathf.Pow(10f, lx0 + (x + 0.5f) / PlotWidth * (lx1 - lx0));
                Color32 c = bg;
                if (k < dk * 0.999f || k > kCorner)
                    c = bgOutside;
                else if (bandActive && (k / dk < filter.bandMinMode || k / dk > filter.bandMaxMode))
                    c = bgRejected;
                for (int y = 0; y < PlotHeight; y++)
                    _plotPixels[y * PlotWidth + x] = c;
            }

            for (int d = Mathf.CeilToInt(lx0); d <= Mathf.FloorToInt(lx1); d++)
                PlotVLine(KToPlotX(Mathf.Pow(10f, d), lx0, lx1), grid, false);
            for (int d = Mathf.CeilToInt(bottom); d <= Mathf.FloorToInt(top); d++)
                PlotHLine(LogToPlotY(d, bottom, top), grid);

            PlotVLine(KToPlotX(dk, lx0, lx1), colFund, false);
            PlotVLine(KToPlotX(kPeak, lx0, lx1), colPeak, true);
            PlotVLine(KToPlotX(kNyq, lx0, lx1), colNyq, false);
            PlotVLine(KToPlotX(kMesh, lx0, lx1), colMesh, true);
            if (bandActive)
            {
                if (filter.bandMinMode > 0.01f)
                    PlotVLine(KToPlotX(filter.bandMinMode * dk, lx0, lx1), colBand, false);
                if (!filter.IsBandMaxOff(n))
                    PlotVLine(KToPlotX(Mathf.Max(filter.bandMaxMode, 0.01f) * dk, lx0, lx1), colBand, false);
            }

            if (p.geometryCutoff > 0f)
                PlotCurve(yGeo, bottom, top, curveGeo);
            PlotCurve(yLog, bottom, top, curve);

            _plotTex.SetPixels32(_plotPixels);
            _plotTex.Apply(false);

            float meshSpacing = patch / Mathf.Max(p.meshResolution, 1);
            _plotLegend.text =
                "<color=#EEF2FA>biała krzywa: P(k)</color>   <color=#46C8E6>niebieska: po filtrze geometrii</color>\n" +
                $"<color=#FFD54A>żółta: Δk = 2π/L (λ = {patch:F0} m)</color>   <color=#FFFFFF>przerywana: szczyt k_p (λ = {2f * Mathf.PI / kPeak:F0} m)</color>\n" +
                $"<color=#F05046>czerwona: Nyquist FFT πN/L (λ = {2f * patch / n:F2} m)</color>\n" +
                $"<color=#FF9628>pomarańczowa: Nyquist siatki (λ = {2f * meshSpacing:F2} m)</color>" +
                (bandActive ? "   <color=#5ADC78>zielone: pasmo</color>" : string.Empty) +
                "\nCiemne tło: k poza siatką FFT. Oś x: log k, oś y: log P (8 dekad).";
        }

        private static int KToPlotX(float k, float lx0, float lx1)
        {
            return Mathf.RoundToInt((Mathf.Log10(Mathf.Max(k, 1e-9f)) - lx0) / (lx1 - lx0) * PlotWidth - 0.5f);
        }

        private static int LogToPlotY(float logValue, float bottom, float top)
        {
            return Mathf.RoundToInt((logValue - bottom) / (top - bottom) * (PlotHeight - 1));
        }

        private void PlotVLine(int x, Color32 color, bool dashed)
        {
            if (x < 0 || x >= PlotWidth)
                return;
            for (int y = 0; y < PlotHeight; y++)
            {
                if (dashed && (y / 4) % 2 == 1)
                    continue;
                _plotPixels[y * PlotWidth + x] = color;
            }
        }

        private void PlotHLine(int y, Color32 color)
        {
            if (y < 0 || y >= PlotHeight)
                return;
            for (int x = 0; x < PlotWidth; x++)
                _plotPixels[y * PlotWidth + x] = color;
        }

        private void PlotCurve(float[] values, float bottom, float top, Color32 color)
        {
            int prev = int.MinValue;
            for (int x = 0; x < PlotWidth; x++)
            {
                int y = LogToPlotY(values[x], bottom, top);
                int from = prev == int.MinValue ? y : prev;
                int y0 = Mathf.Min(from, y);
                int y1 = Mathf.Max(from, y);
                prev = y;
                if (y1 < 0 || y0 >= PlotHeight)
                    continue;

                y0 = Mathf.Max(y0, 0);
                y1 = Mathf.Min(y1 + 1, PlotHeight - 1); // 2 px thick
                for (int yy = y0; yy <= y1; yy++)
                    _plotPixels[yy * PlotWidth + x] = color;
            }
        }

        private void EnsureVisTextures(int n)
        {
            if (_visResolution == n && _stages.Count > 0 && _stages[0].Vis != null)
                return;

            ReleaseVisTextures();
            _visResolution = n;

            RenderTextureFormat format = SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.ARGB32)
                ? RenderTextureFormat.ARGB32
                : RenderTextureFormat.ARGBHalf;

            for (int i = 0; i < _stages.Count; i++)
            {
                RenderTexture rt = new RenderTexture(n, n, 0, format, RenderTextureReadWrite.Linear)
                {
                    name = "OceanVis_" + i,
                    enableRandomWrite = true,
                    useMipMap = false,
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
                rt.Create();
                _stages[i].Vis = rt;
                if (_stages[i].Thumb != null)
                    _stages[i].Thumb.texture = rt;
            }
        }

        private void ReleaseVisTextures()
        {
            for (int i = 0; i < _stages.Count; i++)
            {
                RenderTexture rt = _stages[i].Vis;
                if (rt == null)
                    continue;
                rt.Release();
                Destroy(rt);
                _stages[i].Vis = null;
                if (_stages[i].Thumb != null)
                    _stages[i].Thumb.texture = null;
            }
            _visResolution = 0;
        }

        private void ReleasePipelineResources()
        {
            ReleaseVisTextures();
            if (_plotTex != null)
            {
                Destroy(_plotTex);
                _plotTex = null;
            }

            if (oceanSimulation != null && oceanSimulation.Solver != null)
                oceanSimulation.Solver.DebugCaptureEnabled = false;
        }
    }
}
