using UnityEngine;
using UnityEngine.UI;

namespace OceanFFT
{
    /// <summary>"?" explanation popups: one shared modal panel plus the (Polish) texts for every control.</summary>
    public partial class OceanShowcaseUI
    {
        private GameObject _infoPopupGo;
        private Text _infoTitleText;
        private Text _infoBodyText;

        private static class InfoText
        {
            public const string WindSpeed =
                "Prędkość wiatru V wyznacza L_w = V²/g, czyli najdłuższą falę, jaką wiatr może podtrzymać. " +
                "Czynnik exp(-1/(k·L_w)²) w widmie Phillipsa wycina fale dłuższe niż L_w, a szczyt widma leży przy k_p = 1/(√2·L_w).\n\n" +
                "Silniejszy wiatr = dłuższe i wyższe fale. Gdy długość fali szczytowej λ_p = 2π/k_p przekracza rozmiar patcha L, " +
                "energia gromadzi się w najniższych modach i widać powtarzanie kafelków (patrz wykres widma w panelu Potok).";

            public const string WindDirection =
                "Kierunek wiatru. Czynnik kierunkowy |cos θ|^p (θ = kąt między falą a wiatrem) daje najwięcej energii falom " +
                "biegnącym z wiatrem i zero falom prostopadłym.\n\nW podglądzie widma H0(k) widać to jako jasny „płatek” wzdłuż kierunku wiatru.";

            public const string Amplitude =
                "Stała A w widmie Phillipsa:\nP(k) = A · exp(-1/(k·L_w)²) / k^4 · |cos θ|^p.\n\n" +
                "Skaluje energię wszystkich fal. Amplituda pojedynczego modu to √(P(k)·Δk²/2) razy liczba losowa z rozkładu Gaussa, " +
                "więc wysokość fal rośnie jak √A.";

            public const string SmallWave =
                "Długość l w tłumieniu exp(-k²·l²). Usuwa bardzo krótkie fale (kapilarne), które przy danej rozdzielczości " +
                "byłyby tylko szumem. Większe l = gładsza powierzchnia.";

            public const string Directional =
                "Wykładnik p w czynniku kierunkowym |cos θ|^p. p = 2 to oryginał Tessendorfa. " +
                "Większe p skupia fale wokół kierunku wiatru: grzbiety stają się bardziej równoległe.";

            public const string OppositeWaves =
                "Mnożnik energii fal biegnących pod wiatr (cos θ < 0). Przy 1 fale k i -k mają tę samą energię i składają się " +
                "w fale stojące, gdzie grzbiety pulsują w miejscu zamiast płynąć. Tessendorf sugeruje ok. 0,07.";

            public const string Choppiness =
                "Mnożnik λ poziomego przesunięcia (Tessendorf, rów. 28/29):\nD(x) = Σ -i·(k/|k|)·H(k,t)·e^(ik·x).\n\n" +
                "Wierzchołki przesuwają się w stronę grzbietów (x' = x - λ·D), więc grzbiety się wyostrzają, a doliny spłaszczają, co daje " +
                "kształt zbliżony do fali Gerstnera. Za duże λ przewija powierzchnię (jakobian < 0, widok „Jakobian”).";

            public const string PatchSize =
                "Rozmiar L kwadratowego patcha [m]. Wszystkie fale mają wektory k = 2π(n,m)/L, więc są okresowe na L, " +
                "przez co kafelki łączą się bez szwów.\n\nΔk = 2π/L to odstęp między modami. Najdłuższa fala w symulacji to L, " +
                "najkrótsza 2L/N.";

            public const string GeometryCutoff =
                "Filtr dolnoprzepustowy exp(-k²·l²) na przesunięciu wierzchołków; l zależy od gęstości wierzchołków. " +
                "Fale krótsze niż ~2 odstępy siatki nie dają się odwzorować wierzchołkami i dają aliasing (kolce).\n\n" +
                "Normalne liczone są z pełnego widma, więc drobne detale zostają w cieniowaniu. 0 = wyłączony. " +
                "Na wykresie widma: niebieska krzywa.";

            public const string FftResolution =
                "N to rozmiar siatki FFT (N×N modów, czyli N² fal). Więcej modów = więcej szczegółów i krótsze fale (2L/N).\n\n" +
                "GPU wykonuje na klatkę 2·log2(N) przejść „motylkowych”: koszt N²·2·log2(N) zamiast N^4 dla zwykłej DFT.";

            public const string MeshResolution =
                "Liczba kwadratów siatki na jeden patch (M). Określa, jak krótkie fale mogą jeszcze przesuwać wierzchołki " +
                "(Nyquist siatki: λ = 2L/M).";

            public const string Tiles =
                "Ile kopii patcha L×L jest rysowanych. Wszystkie czytają tę samą teksturę przesunięć: okresowość FFT gwarantuje " +
                "płynne połączenia. Widok „Kafelki” pokazuje granice powtórzeń.";

            public const string ViewMode =
                "Shaded - pełne cieniowanie.\nGrid - siatka mesha.\nNormals - normalne jako RGB.\n" +
                "Wysokość - h(x): czerwony = grzbiet, niebieski = dolina.\n" +
                "Przes. D - poziome przesunięcie: kolor = kierunek, nasycenie = długość.\n" +
                "Jakobian - J: biały = bez zmian, pomarańczowy = ściśnięcie, niebieski = rozciągnięcie, fiolet = przewinięcie (J < 0).\n" +
                "Piana - maska piany.\nKafelki - UV patcha i granice powtórzeń.";

            public const string WaterColor =
                "Podstawowy kolor ciała wody. Wynik cieniowania to mieszanka tego koloru (światło rozproszone) " +
                "z odbiciem nieba według Fresnela (Schlick): F = 0,02 + 0,98·(1 - N·V)^5. " +
                "Patrząc z góry widzisz głównie kolor wody, pod małym kątem lustrzane odbicie.";

            public const string SecondaryColor =
                "Drugi odcień imituje światło przechodzące przez cienkie grzbiety fal (subsurface scattering). " +
                "Najsilniejszy na wysokich grzbietach i przy patrzeniu pod światło.";

            public const string FoamIntensity = "Krycie piany w cieniowaniu (0 = brak piany).";

            public const string FoamThreshold =
                "Piana pojawia się tam, gdzie jakobian J odwzorowania x → x - λ·D(x) spada poniżej progu:\n" +
                "J = (1 + ∂Dx/∂x)(1 + ∂Dz/∂z) - (∂Dx/∂z)(∂Dz/∂x).\n\n" +
                "J < 1: powierzchnia ściśnięta (ostry grzbiet), J < 0: fala się łamie. Wymaga choppiness > 0.";

            public const string FoamLifetime =
                "Piana kumuluje się w czasie: piana(t) = max(nowa, piana(t - dt)·e^(-dt/τ)), τ = czas zaniku. " +
                "Zostawia smugi za grzbietami. 0 = piana tylko tam, gdzie teraz jest grzbiet.";

            public const string SkyExposure = "Mnożnik jasności HDRI: niebo, oświetlenie otoczenia i odbicia na wodzie.";

            public const string SkyRotation =
                "Obrót HDRI wokół osi pionowej. Odbicia na wodzie używają tego samego obrotu, więc zgadzają się z niebem.";

            public const string SunDirection =
                "Kierunek światła kierunkowego (azymut i wysokość). Słońce nie jest odczytywane z HDRI, " +
                "najlepiej ustawić zgodnie ze słońcem widocznym na niebie.";

            public const string SunIntensity = "Natężenie światła kierunkowego: rozproszenie, połysk i cienie.";

            public const string TimeScale =
                "Szybkość czasu symulacji";

            public const string Seed =
                "Ziarno generatora liczb losowych ξ ~ N(0,1). Wpływa na amplitudy i fazy poszczególnych fal";

            public const string SplitScreen =
                "„Zapisz jako B” zamraża obecne ustawienia. Potem zmieniaj A: lewa strona ekranu pokazuje A, prawa B. " +
                "Ta sama siatka jest rysowana dwoma materiałami, a każdy odrzuca piksele po „cudzej” stronie podziału.\n\n" +
                "Obie strony używają siatki (mesh, kafelki), nieba i trybu widoku z A. Cień rzuca tylko A. " +
                "Filtr pasmowy i izolacja modów działają tylko na A.";

            public const string Isolation =
                "Kliknij piksel w powiększonym widmie (H0 lub H(k,t)), aby zostawić tylko tę falę; kliknij ponownie, aby ją usunąć. " +
                "Każdy piksel to jedna fala płaska o wektorze k = 2π(n,m)/L.\n\n" +
                "„Para hermitowska” dodaje partnera -k: dopiero H(k)·e^(ikx) + H(-k)·e^(-ikx) = 2·Re(H(k)·e^(ikx)) jest rzeczywistą falą. " +
                "Wyłącz ją, aby zobaczyć, co się psuje: Dx i Dz pakowane razem jako Dx + i·Dz zaczynają się mieszać.\n\n" +
                "„Równa amplituda” skaluje wybrane fale do zadanej wysokości, żeby były dobrze widoczne.";

            public const string BandPass =
                "Filtr pasmowy na promieniu modu r = |(n,m)|, długość fali λ = L/r. Maska zależy tylko od |k|, więc jest symetryczna: " +
                "H(-k) = H*(k) nadal zachodzi i wynik jest rzeczywisty.\n\n" +
                "Same małe r = długa fala, same duże r = krótka fala. Fale spoza pasma są przyciemnione na widmie.";

            public const string StageSlider =
                "Liczba wykonanych przejść „motylkowych”. 0 = wejście (widmo). 1..log2(N) = przejścia poziome (każdy wiersz to " +
                "osobna 1D IFFT), dalej przejścia pionowe (kolumny). Ostatni etap to wynik przed korektą znaku (-1)^(x+y).";

            public const string LogRange =
                "Przesuwa zakres jasności podglądów zespolonych: jasność = log10|z|. Widmo ma wartości od ~1e-6 do ~1, " +
                "dlatego skala jest logarytmiczna. Kolor = faza (arg z).";

            public const string SpectrumPlot =
                "P(k) wzdłuż kierunku wiatru, skala log-log (8 dekad w pionie). Pionowe linie:\n" +
                "żółta - Δk = 2π/L, najdłuższa fala w patchu,\nbiała przerywana - szczyt widma k_p,\n" +
                "czerwona - Nyquist FFT πN/L (najkrótsza fala wzdłuż osi),\npomarańczowa przerywana - Nyquist siatki mesha,\n" +
                "zielone - granice filtra pasmowego.\n\n" +
                "Ciemne tło: k, których siatka FFT nie zawiera. Jeśli szczyt k_p leży na lewo od żółtej linii, patch jest za mały " +
                "na ten wiatr: najdłuższe fale są przycięte, a energia skupia się w kilku najniższych modach.";
        }

        private void BuildInfoPopup(Transform canvasTransform)
        {
            // Full-screen dimmer that also closes the popup when clicked.
            _infoPopupGo = CreatePanel("InfoPopup", canvasTransform, new Color(0f, 0f, 0f, 0.45f));
            RectTransform dimRect = _infoPopupGo.GetComponent<RectTransform>();
            dimRect.anchorMin = Vector2.zero;
            dimRect.anchorMax = Vector2.one;
            dimRect.offsetMin = Vector2.zero;
            dimRect.offsetMax = Vector2.zero;
            Button dimBtn = _infoPopupGo.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(HideInfo);

            GameObject box = CreatePanel("Box", _infoPopupGo.transform, HeaderBgColor);
            RectTransform boxRect = box.GetComponent<RectTransform>();
            boxRect.anchorMin = new Vector2(0.5f, 0.5f);
            boxRect.anchorMax = new Vector2(0.5f, 0.5f);
            boxRect.pivot = new Vector2(0.5f, 0.5f);
            boxRect.sizeDelta = new Vector2(600f, 0f);
            // Swallow clicks on the box itself so they do not reach the closing dimmer behind it.
            box.AddComponent<Button>().transition = Selectable.Transition.None;

            VerticalLayoutGroup vlg = box.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(16, 16, 12, 12);
            vlg.spacing = 10f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            ContentSizeFitter fitter = box.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _infoTitleText = CreateText("Title", box.transform, string.Empty, 16, FontStyle.Bold, SliderFillColor, TextAnchor.MiddleLeft);
            _infoTitleText.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

            _infoBodyText = CreateText("Body", box.transform, string.Empty, 14, FontStyle.Normal, TextPrimaryColor, TextAnchor.UpperLeft);
            _infoBodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _infoBodyText.verticalOverflow = VerticalWrapMode.Overflow;
            _infoBodyText.lineSpacing = 1.1f;

            GameObject row = CreateHorizontalRow("BtnRow", box.transform, 28f, 6f);
            GameObject spacer = new GameObject("Spacer");
            spacer.transform.SetParent(row.transform, false);
            spacer.AddComponent<RectTransform>();
            spacer.AddComponent<LayoutElement>().flexibleWidth = 1f;
            CreateButton("CloseBtn", row.transform, "Zamknij", ButtonBgColor, 110f, 28f, HideInfo);

            _infoPopupGo.SetActive(false);
        }

        private void ShowInfo(string title, string body)
        {
            if (_infoPopupGo == null)
                return;

            _infoTitleText.text = title;
            _infoBodyText.text = body;
            _infoPopupGo.transform.SetAsLastSibling();
            _infoPopupGo.SetActive(true);
        }

        private void HideInfo()
        {
            if (_infoPopupGo != null)
                _infoPopupGo.SetActive(false);
        }
    }
}
