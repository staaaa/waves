using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OceanFFT
{
    public partial class OceanShowcaseUI
    {
        private sealed class TourStep
        {
            public string Title;
            public string Body;
            public Action Apply;
        }

        private readonly List<TourStep> _tourSteps = new List<TourStep>();
        private int _tourIndex = -1;
        private GameObject _tourPanelGo;
        private Text _tourTitleText;
        private Text _tourBodyText;
        private Text _tourNextText;

        private OceanParameters _tourSavedParams;
        private readonly OceanSpectrumFilter _tourSavedFilter = new OceanSpectrumFilter();
        private readonly OceanSpectrumFilter _tourStepFilter = new OceanSpectrumFilter(); // filter as the current step set it
        private bool _tourSavedPipelineVisible;
        private int _tourSavedStage;

        private bool TourActive => _tourIndex >= 0;

        private void BuildTourPanel(Transform canvasTransform)
        {
            _tourPanelGo = CreatePanel("TourPanel", canvasTransform, new Color(0.05f, 0.08f, 0.13f, 0.94f));
            RectTransform rt = _tourPanelGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 16f);
            rt.sizeDelta = new Vector2(820f, 0f);

            VerticalLayoutGroup vlg = _tourPanelGo.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(16, 16, 12, 12);
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            _tourPanelGo.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _tourTitleText = CreateText("Title", _tourPanelGo.transform, string.Empty, 16, FontStyle.Bold, SliderFillColor, TextAnchor.MiddleLeft);
            _tourTitleText.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

            _tourBodyText = CreateText("Body", _tourPanelGo.transform, string.Empty, 14, FontStyle.Normal, TextPrimaryColor, TextAnchor.UpperLeft);
            _tourBodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _tourBodyText.verticalOverflow = VerticalWrapMode.Overflow;
            _tourBodyText.lineSpacing = 1.1f;

            GameObject row = CreateHorizontalRow("TourButtons", _tourPanelGo.transform, 30f, 8f);
            CreateButton("TourPrev", row.transform, "< Wstecz", ButtonBgColor, 120f, 30f, () => GoToTourStep(_tourIndex - 1));
            Button next = CreateButton("TourNext", row.transform, "Dalej >", ButtonActiveColor, 120f, 30f, () =>
            {
                if (_tourIndex >= _tourSteps.Count - 1)
                    EndTour();
                else
                    GoToTourStep(_tourIndex + 1);
            });
            _tourNextText = next.GetComponentInChildren<Text>();
            GameObject spacer = new GameObject("Spacer");
            spacer.transform.SetParent(row.transform, false);
            spacer.AddComponent<RectTransform>();
            spacer.AddComponent<LayoutElement>().flexibleWidth = 1f;
            CreateButton("TourEnd", row.transform, "Zakończ (przywróć ustawienia)", ButtonBgColor, 230f, 30f, EndTour);

            _tourPanelGo.SetActive(false);
        }

        private void StartTour()
        {
            if (oceanSimulation == null || TourActive)
                return;

            _tourSavedParams = oceanSimulation.Parameters;
            _tourSavedFilter.CopyFrom(oceanSimulation.SpectrumFilter);
            _tourSavedPipelineVisible = _pipelineVisible;
            _tourSavedStage = _selectedStage;

            if (_tourSteps.Count == 0)
                BuildTourSteps();

            _tourPanelGo.SetActive(true);
            GoToTourStep(0);
        }

        private void EndTour()
        {
            if (!TourActive || oceanSimulation == null)
                return;

            _tourIndex = -1;
            oceanSimulation.SetParameters(_tourSavedParams);
            oceanSimulation.SpectrumFilter.CopyFrom(_tourSavedFilter);
            SetPipelineVisible(_tourSavedPipelineVisible);
            SelectStage(_tourSavedStage);
            _tourPanelGo.SetActive(false);
            SyncUIFromParameters();
            UpdateTelemetry();
        }

        private void GoToTourStep(int index)
        {
            if (oceanSimulation == null || _tourSteps.Count == 0)
                return;

            _tourIndex = Mathf.Clamp(index, 0, _tourSteps.Count - 1);
            TourStep step = _tourSteps[_tourIndex];

            oceanSimulation.SpectrumFilter.ResetAll();
            step.Apply();
            _tourStepFilter.CopyFrom(oceanSimulation.SpectrumFilter);

            _tourTitleText.text = $"Samouczek {_tourIndex + 1}/{_tourSteps.Count}: {step.Title}";
            _tourBodyText.text = step.Body;
            _tourNextText.text = _tourIndex >= _tourSteps.Count - 1 ? "Koniec" : "Dalej >";
            _tourPanelGo.transform.SetAsLastSibling();
            if (_infoPopupGo != null && _infoPopupGo.activeSelf)
                _infoPopupGo.transform.SetAsLastSibling();

            SyncUIFromParameters();
            UpdateTelemetry();
        }

        private void TourSetParameters(ParameterMutator mutator)
        {
            OceanParameters p = _tourSavedParams;
            p.paused = false;
            p.timeScale = 1f;
            mutator(ref p);
            oceanSimulation.SetParameters(p);
        }

        private Vector2Int TourMode(float radius, float angleFromWindDeg)
        {
            float rad = (_tourSavedParams.windDirectionDeg + angleFromWindDeg) * Mathf.Deg2Rad;
            Vector2Int v = new Vector2Int(Mathf.RoundToInt(Mathf.Cos(rad) * radius), Mathf.RoundToInt(Mathf.Sin(rad) * radius));
            return v == Vector2Int.zero ? new Vector2Int(1, 0) : v;
        }

        private void TourAddMode(Vector2Int mode)
        {
            OceanSpectrumFilter f = oceanSimulation.SpectrumFilter;
            if (!f.modes.Contains(mode) && !f.modes.Contains(-mode))
                f.ToggleMode(mode, (int)oceanSimulation.Parameters.fftResolution);
        }

        private void BuildTourSteps()
        {
            _tourSteps.Add(new TourStep
            {
                Title = "Jedna fala",
                Body =
                    "Ten ocean to suma fal sinusoidalnych. Każdy piksel widma H(k) (panel po prawej, etap 1) to jedna fala płaska: " +
                    "wektor k = 2π(n,m)/L wyznacza jej kierunek i długość λ = 2π/|k|.\n\n" +
                    "Teraz zostawiona jest tylko jedna para (k, -k), zaznaczona na widmie białym pikselem. Dzięki symetrii " +
                    "H(-k) = H*(k) ich suma to rzeczywista fala cosinusoidalna biegnąca z wiatrem. Kliknij inne piksele widma, " +
                    "aby dodać kolejne fale.",
                Apply = () =>
                {
                    TourSetParameters((ref OceanParameters p) =>
                    {
                        p.choppiness = 0f;
                        p.debugViewMode = OceanDebugViewMode.Shaded;
                    });
                    TourAddMode(TourMode(3f, 0f));
                    SetPipelineVisible(true);
                    SelectStage(0);
                }
            });

            _tourSteps.Add(new TourStep
            {
                Title = "Kilka fal - superpozycja i dyspersja",
                Body =
                    "Cztery fale o różnych długościach i kierunkach po prostu się dodają (superpozycja). Zwróć uwagę na prędkości: " +
                    "w głębokiej wodzie ω = √(g·k), więc prędkość fazowa c = ω/k = √(g/k). Długie fale biegną szybciej niż krótkie (relacja dyspersji). " +
                    "Lista po prawej podaje λ, okres T i prędkość c każdej fali.\n\n" +
                    "Widok „Wysokość”: czerwony = grzbiet, niebieski = dolina.",
                Apply = () =>
                {
                    TourSetParameters((ref OceanParameters p) =>
                    {
                        p.choppiness = 0f;
                        p.debugViewMode = OceanDebugViewMode.Height;
                    });
                    OceanSpectrumFilter f = oceanSimulation.SpectrumFilter;
                    f.modeAmplitude = 0.7f;
                    TourAddMode(TourMode(2f, 0f));
                    TourAddMode(TourMode(5f, 35f));
                    TourAddMode(TourMode(8f, -30f));
                    TourAddMode(TourMode(13f, 60f));
                    SetPipelineVisible(true);
                    SelectStage(2);
                }
            });

            _tourSteps.Add(new TourStep
            {
                Title = "Pełne widmo Phillipsa",
                Body =
                    "Teraz wszystkie N² fal naraz. Ich energię wyznacza widmo Phillipsa P(k) = A·exp(-1/(k·L_w)²)/k^4·|cos θ|^p " +
                    "(wykres w panelu), a amplitudy i fazy są losowe: h0(k) = (ξr + i·ξi)·√(P(k)·Δk²/2).\n\n" +
                    "Przy N = 256 to 65 536 fal w każdym z 65 536 punktów: ponad 4 miliardy składników na klatkę. " +
                    "Bezpośrednie sumowanie jest za wolne - dlatego używamy FFT.",
                Apply = () =>
                {
                    TourSetParameters((ref OceanParameters p) =>
                    {
                        p.choppiness = 0f;
                        p.debugViewMode = OceanDebugViewMode.Height;
                    });
                    SetPipelineVisible(true);
                    SelectStage(0);
                }
            });

            _tourSteps.Add(new TourStep
            {
                Title = "Filtr pasmowy: swell i chop",
                Body =
                    "Filtr pasmowy zostawił tylko długie fale (małe |k|, promień r ≤ 6 modów) - tzw. swell. Fale spoza pasma są " +
                    "przyciemnione na widmie, a na wykresie P(k) zaznaczone na czerwono.\n\n" +
                    "Maska zależy tylko od |k|, więc jest symetryczna i wynik pozostaje rzeczywisty. Przesuń suwaki pasma w panelu " +
                    "(sekcja „Izolacja fal i filtr pasmowy”), aby zobaczyć same krótkie fale.",
                Apply = () =>
                {
                    TourSetParameters((ref OceanParameters p) =>
                    {
                        p.choppiness = 0f;
                        p.debugViewMode = OceanDebugViewMode.Shaded;
                    });
                    oceanSimulation.SpectrumFilter.bandMaxMode = 6f;
                    SetPipelineVisible(true);
                    SelectStage(2);
                }
            });

            _tourSteps.Add(new TourStep
            {
                Title = "FFT krok po kroku",
                Body =
                    "Etap 4 w panelu pokazuje bufor po wybranej liczbie przejść „motylkowych” (suwak „Etap IFFT”). Najpierw " +
                    "log2(N) przejść po wierszach, potem log2(N) po kolumnach. Każde przejście łączy pary wartości: X = p ± W·q.\n\n" +
                    "Koszt: N²·2·log2(N) zamiast N^4. Po ostatnim przejściu widać szachownicę (-1)^(x+y) - skutek trzymania k = 0 " +
                    "w środku tekstury - usuwaną w ostatnim kernelu.",
                Apply = () =>
                {
                    TourSetParameters((ref OceanParameters p) => p.debugViewMode = OceanDebugViewMode.Height);
                    SetPipelineVisible(true);
                    OceanFFTSolver solver = oceanSimulation.Solver;
                    SetIfftStage(solver != null ? solver.Log2N : 8);
                }
            });

            _tourSteps.Add(new TourStep
            {
                Title = "Fale „choppy” - przesunięcie poziome",
                Body =
                    "Sinusoidy mają okrągłe grzbiety, a prawdziwe fale są ostre. Tessendorf przesuwa wierzchołki poziomo: " +
                    "D(x) = Σ -i·(k/|k|)·H(k,t)·e^(ik·x), x' = x - λ·D(x). To kolejne dwie IFFT (Dx i Dz, spakowane w jedną).\n\n" +
                    "Na siatce widać, jak wierzchołki zbiegają się na grzbietach i rozchodzą w dolinach. Etap 6 w panelu pokazuje D(x). " +
                    "Zmień „Choppiness λ” po lewej.",
                Apply = () =>
                {
                    TourSetParameters((ref OceanParameters p) =>
                    {
                        p.choppiness = Mathf.Max(_tourSavedParams.choppiness, 1.6f);
                        p.debugViewMode = OceanDebugViewMode.Wireframe;
                    });
                    SetPipelineVisible(true);
                    SelectStage(5);
                }
            });

            _tourSteps.Add(new TourStep
            {
                Title = "Jakobian i piana",
                Body =
                    "Przesunięcie ściska powierzchnię na grzbietach. Mierzy to jakobian J = (1 + ∂Dx/∂x)(1 + ∂Dz/∂z) - (∂Dx/∂z)(∂Dz/∂x). " +
                    "Biały: J ≈ 1, pomarańczowy: ściśnięcie, fiolet: J < 0: powierzchnia przewija się przez siebie, czyli fala się łamie.\n\n" +
                    "Tam, gdzie J spada poniżej progu, powstaje piana. Jest kumulowana i zanika wykładniczo (e^(-dt/τ)), więc zostawia smugi.",
                Apply = () =>
                {
                    TourSetParameters((ref OceanParameters p) =>
                    {
                        p.choppiness = Mathf.Max(_tourSavedParams.choppiness, 2.0f);
                        p.debugViewMode = OceanDebugViewMode.Jacobian;
                    });
                    SetPipelineVisible(true);
                    SelectStage(7);
                }
            });

            _tourSteps.Add(new TourStep
            {
                Title = "Cieniowanie: normalne, Fresnel, odbicia",
                Body =
                    "Normalne liczone są z nachyleń ∂h/∂x = IFFT(i·kx·H) - dokładnie i z pełnego widma (etap 7). Kolor łączy wodę " +
                    "z odbiciem nieba (HDRI) według Fresnela: F = 0,02 + 0,98·(1 - N·V)^5 - z góry widać głównie kolor wody, pod małym " +
                    "kątem prawie lustrzane odbicie. Do tego połysk słońca, rozpraszanie w grzbietach i piana.\n\n" +
                    "Po zakończeniu ustawienia wrócą do stanu sprzed samouczka. Przyciski „?” przy suwakach wyjaśniają każdy parametr.",
                Apply = () =>
                {
                    TourSetParameters((ref OceanParameters p) => p.debugViewMode = OceanDebugViewMode.Shaded);
                    SetPipelineVisible(true);
                    SelectStage(6);
                }
            });
        }
    }
}
