using System.Collections;
using System.Collections.Generic;
using Overdrive.Core;
using Overdrive.Level;
using Overdrive.Scoring;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Overdrive.UI
{
    /// <summary>
    /// Menú principal: animación de entrada, acciones de los botones y paneles
    /// (Ajustes / Selección de niveles) con fundido y vuelta al menú.
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        [Header("Botones principales (en orden)")]
        public NeonMenuButton playButton;
        [Tooltip("Solo aparece si hay una partida guardada.")]
        public NeonMenuButton continueButton;
        public NeonMenuButton settingsButton;
        public NeonMenuButton levelsButton;
        public NeonMenuButton quitButton;

        [Header("Paneles")]
        public CanvasGroup mainGroup;
        public CanvasGroup settingsPanel;
        public CanvasGroup levelsPanel;
        public NeonMenuButton[] backButtons;
        [Tooltip("Botones de niveles; cada uno carga levelScenes[i].")]
        public NeonMenuButton[] levelButtons;
        public string[] levelScenes = { "Level01" };

        [Header("Ajustes")]
        public Slider volumeSlider;
        public Slider musicSlider;
        public Slider sfxSlider;
        public Toggle fullscreenToggle;

        [Header("Escena")]
        public string gameScene = "Level01";

        [Header("Entrada")]
        public float entranceOffset = 420f;
        public float entranceDuration = 0.4f;
        public float entranceStagger = 0.08f;
        public float panelFade = 0.25f;
        public float buttonSpacing = 118f;

        private CanvasGroup _current;
        private NeonMenuButton _returnTo;
        private bool _busy;

        private NeonMenuButton[] main;
        private NeonMenuButton _languageButton;
        private readonly Dictionary<TMP_Text, string> _originalTexts = new Dictionary<TMP_Text, string>();
        private TMP_Text _overallRankText;
        private TMP_Text _detailHeaderText;
        private TMP_Text _detailTipText;
        private Image _detailAccentBar;
        private int _inspectedLevel = -1;
        private readonly List<(TMP_Text grade, TMP_Text score, Image border, Image topBar)> _levelBadges =
            new List<(TMP_Text, TMP_Text, Image, Image)>();

        private void Start()
        {
            Time.timeScale = 1f;
            GameInput.Blocked = false;
            LayoutMainButtons(continueButton != null && SaveSystem.HasSave);

            playButton.Clicked += _ => LoadScene(gameScene);
            if (continueButton) continueButton.Clicked += _ => Continue();
            settingsButton.Clicked += b => OpenPanel(settingsPanel, b);
            levelsButton.Clicked += b => OpenPanel(levelsPanel, b);
            quitButton.Clicked += _ => Quit();
            foreach (NeonMenuButton b in backButtons) b.Clicked += _ => ClosePanel();
            for (int i = 0; i < levelButtons.Length; i++)
            {
                string scene = i < levelScenes.Length ? levelScenes[i] : null;
                levelButtons[i].Clicked += _ => LoadScene(scene);
            }

            if (volumeSlider)
            {
                volumeSlider.SetValueWithoutNotify(AudioPrefs.Master);
                volumeSlider.onValueChanged.AddListener(v => AudioPrefs.Master = v);
            }
            if (musicSlider)
            {
                musicSlider.SetValueWithoutNotify(AudioPrefs.Music);
                musicSlider.onValueChanged.AddListener(v => AudioPrefs.Music = v);
            }
            if (sfxSlider)
            {
                sfxSlider.SetValueWithoutNotify(AudioPrefs.Sfx);
                sfxSlider.onValueChanged.AddListener(v => AudioPrefs.Sfx = v);
            }
            if (fullscreenToggle)
            {
                fullscreenToggle.SetIsOnWithoutNotify(Screen.fullScreen);
                fullscreenToggle.onValueChanged.AddListener(v => Screen.fullScreen = v);
            }

            HideInstant(settingsPanel);
            HideInstant(levelsPanel);
            BuildSettingsLanguageUI();
            BuildLevelsRankUI();
            CacheOriginalMenuTexts();
            ApplyLanguage();
            Loc.Changed += ApplyLanguage;
            _current = mainGroup;
            StartCoroutine(Entrance());
        }

        private void OnDestroy()
        {
            Loc.Changed -= ApplyLanguage;
        }

        private void Update()
        {
            bool back = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                        || (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);
            if (back && _current != mainGroup && !_busy) ClosePanel();

            // Si se pierde la selección (clic en vacío), recuperarla para teclado/mando.
            EventSystem es = EventSystem.current;
            if (es && !_busy && (es.currentSelectedGameObject == null || !es.currentSelectedGameObject.activeInHierarchy))
            {
                Selectable first = _current ? _current.GetComponentInChildren<Selectable>() : null;
                if (first) NeonMenuButton.SelectQuietly(first.gameObject);
            }
        }

        private IEnumerator Entrance()
        {
            _busy = true;
            NeonMenuButton[] buttons = main;
            var groups = new CanvasGroup[buttons.Length];
            var basePos = new Vector2[buttons.Length];
            for (int i = 0; i < buttons.Length; i++)
            {
                groups[i] = Group(buttons[i]);
                groups[i].alpha = 0f;
                basePos[i] = ((RectTransform)buttons[i].transform).anchoredPosition;
            }
            mainGroup.interactable = false;

            float total = entranceDuration + entranceStagger * (buttons.Length - 1);
            for (float t = 0f; t < total + Time.unscaledDeltaTime; t += Time.unscaledDeltaTime)
            {
                for (int i = 0; i < buttons.Length; i++)
                {
                    float k = Mathf.Clamp01((t - i * entranceStagger) / entranceDuration);
                    float e = 1f - Mathf.Pow(1f - k, 3f); // Ease Out
                    groups[i].alpha = e;
                    ((RectTransform)buttons[i].transform).anchoredPosition = basePos[i] + Vector2.left * entranceOffset * (1f - e);
                }
                yield return null;
            }
            for (int i = 0; i < buttons.Length; i++)
            {
                groups[i].alpha = 1f;
                ((RectTransform)buttons[i].transform).anchoredPosition = basePos[i];
            }
            mainGroup.interactable = true;
            _busy = false;
            Select(playButton);
        }

        /// <summary>Coloca en columna los botones visibles (CONTINUAR va bajo JUGAR) y enlaza la navegación.</summary>
        private void LayoutMainButtons(bool showContinue)
        {
            var list = new List<NeonMenuButton> { playButton };
            if (continueButton)
            {
                continueButton.gameObject.SetActive(showContinue);
                if (showContinue) list.Add(continueButton);
            }
            list.Add(settingsButton);
            list.Add(levelsButton);
            list.Add(quitButton);
            main = list.ToArray();

            Vector2 top = ((RectTransform)playButton.transform).anchoredPosition;
            for (int i = 0; i < main.Length; i++)
            {
                var rt = (RectTransform)main[i].transform;
                rt.anchoredPosition = new Vector2(top.x, top.y - i * buttonSpacing);
                var nav = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = main[(i - 1 + main.Length) % main.Length].GetComponent<Button>(),
                    selectOnDown = main[(i + 1) % main.Length].GetComponent<Button>(),
                };
                main[i].GetComponent<Button>().navigation = nav;
            }
        }

        private void Continue()
        {
            _busy = true;
            if (!SaveSystem.Continue())
            {
                _busy = false;
                Debug.LogWarning("No se pudo cargar la partida guardada.");
            }
        }

        private static CanvasGroup Group(Component c)
        {
            CanvasGroup g = c.GetComponent<CanvasGroup>();
            return g ? g : c.gameObject.AddComponent<CanvasGroup>();
        }

        private void OpenPanel(CanvasGroup panel, NeonMenuButton from)
        {
            if (_busy || !panel) return;
            if (panel == levelsPanel) RefreshLevelsRankUI();
            _returnTo = from;
            StartCoroutine(Switch(mainGroup, panel, null));
        }

        /// <summary>
        /// Enriquece el panel de Selección de Niveles con el mejor rango global, una insignia de rango por nivel
        /// y una tarjeta inferior que indica qué faltó para subir a un rango superior (A o S).
        /// </summary>
        private void BuildLevelsRankUI()
        {
            if (levelsPanel == null || levelButtons == null || levelButtons.Length == 0) return;
            Transform root = levelsPanel.transform;
            if (root.Find("OverallRankStrip") != null) return;

            var box = root.Find("Box") as RectTransform;
            if (box != null)
            {
                box.sizeDelta = new Vector2(1180f, 900f);
                box.anchoredPosition = Vector2.zero;
            }

            Transform titleTr = root.Find("Title");
            TMP_FontAsset font = titleTr != null && titleTr.GetComponent<TMP_Text>() != null
                ? titleTr.GetComponent<TMP_Text>().font
                : (levelButtons[0].label != null ? levelButtons[0].label.font : null);
            if (titleTr != null) ((RectTransform)titleTr).anchoredPosition = new Vector2(0f, 385f);

            // Franja superior con el mejor rango global entre todos los niveles.
            var strip = CreateCard(root, "OverallRankStrip", new Vector2(0f, 318f), new Vector2(960f, 46f),
                new Color(0.03f, 0.025f, 0.08f, 0.9f), NeonHudGraphics.Cyan, out _);
            _overallRankText = CreateLabel(strip, "OverallText", "", font, 22f, FontStyles.Bold | FontStyles.Italic,
                Color.white, TextAlignmentOptions.Center, Vector2.zero, new Vector2(920f, 38f));

            // Recoloca botones de nivel ligeramente a la izquierda y añade su tarjeta de rango a la derecha.
            _levelBadges.Clear();
            float startY = 216f;
            float stepY = 104f;
            for (int i = 0; i < levelButtons.Length; i++)
            {
                NeonMenuButton btn = levelButtons[i];
                if (btn == null) continue;
                float y = startY - i * stepY;
                var rt = (RectTransform)btn.transform;
                rt.anchoredPosition = new Vector2(-95f, y);

                var badge = CreateCard(root, $"LevelRankBadge_{i}", new Vector2(375f, y), new Vector2(190f, 86f),
                    new Color(0.028f, 0.022f, 0.072f, 0.94f), NeonHudGraphics.Cyan, out Image topBar);
                Image border = badge.GetComponent<Outline>() != null ? null : badge.GetComponent<Image>();
                var outline = badge.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(NeonHudGraphics.Cyan.r, NeonHudGraphics.Cyan.g, NeonHudGraphics.Cyan.b, 0.55f);
                outline.effectDistance = new Vector2(1.5f, -1.5f);

                TMP_Text gradeTxt = CreateLabel(badge, "Grade", "—", font, 46f, FontStyles.Bold | FontStyles.Italic,
                    Color.white, TextAlignmentOptions.Center, new Vector2(-46f, -2f), new Vector2(78f, 72f));
                TMP_Text scoreTxt = CreateLabel(badge, "Score", "SIN JUGAR", font, 16f, FontStyles.Bold,
                    new Color(0.84f, 0.9f, 0.98f, 0.85f), TextAlignmentOptions.Center, new Vector2(36f, -2f), new Vector2(98f, 64f));
                scoreTxt.textWrappingMode = TextWrappingModes.Normal;
                _levelBadges.Add((gradeTxt, scoreTxt, border, topBar));

                int idx = i;
                var trigger = btn.gameObject.GetComponent<EventTrigger>() ?? btn.gameObject.AddComponent<EventTrigger>();
                AddTrigger(trigger, EventTriggerType.PointerEnter, () => InspectLevel(idx));
                AddTrigger(trigger, EventTriggerType.Select, () => InspectLevel(idx));
            }

            // Tarjeta inferior de detalle: qué faltó para subir de rango.
            var detail = CreateCard(root, "LevelDetailCard", new Vector2(0f, -214f), new Vector2(960f, 98f),
                new Color(0.03f, 0.024f, 0.082f, 0.92f), NeonHudGraphics.Pink, out _detailAccentBar);
            _detailHeaderText = CreateLabel(detail, "DetailHeader", "", font, 20f, FontStyles.Bold | FontStyles.Italic,
                NeonHudGraphics.Cyan, TextAlignmentOptions.Center, new Vector2(0f, 24f), new Vector2(920f, 30f));
            _detailTipText = CreateLabel(detail, "DetailTip", "", font, 19f, FontStyles.Normal,
                new Color(0.93f, 0.96f, 1f, 0.95f), TextAlignmentOptions.Center, new Vector2(0f, -16f), new Vector2(910f, 52f));
            _detailTipText.textWrappingMode = TextWrappingModes.Normal;

            // Coloca el botón VOLVER de LevelsPanel limpio debajo de la tarjeta de detalle.
            if (backButtons != null)
            {
                foreach (NeonMenuButton back in backButtons)
                {
                    if (back != null && back.transform.IsChildOf(root))
                        ((RectTransform)back.transform).anchoredPosition = new Vector2(0f, -346f);
                }
            }

            RefreshLevelsRankUI();
        }

        private void RefreshLevelsRankUI()
        {
            if (_overallRankText == null || levelScenes == null) return;

            string bestGlobal = LevelRecords.BestOverall(levelScenes, out int completed);
            string bestLabel = Loc.Pick("MEJOR RANGO GLOBAL:", "BEST OVERALL RANK:");
            string compLabel = Loc.Pick("NIVELES COMPLETADOS:", "LEVELS COMPLETED:");
            if (!string.IsNullOrEmpty(bestGlobal))
            {
                string hex = ColorUtility.ToHtmlStringRGB(GradeColor(bestGlobal));
                _overallRankText.text = $"{bestLabel}  <color=#{hex}><b>{bestGlobal}</b></color>    ·    {compLabel}  <color=#23D8EF><b>{completed} / {levelScenes.Length}</b></color>";
            }
            else
            {
                _overallRankText.text = $"{bestLabel}  <b>—</b>    ·    {compLabel}  <color=#23D8EF><b>0 / {levelScenes.Length}</b></color>";
            }

            string unplayedText = Loc.Pick("SIN\nJUGAR", "NOT\nPLAYED");
            for (int i = 0; i < _levelBadges.Count && i < levelScenes.Length; i++)
            {
                LevelRecord rec = LevelRecords.Load(levelScenes[i]);
                var b = _levelBadges[i];
                Color c = rec.Completed ? GradeColor(rec.BestGrade) : new Color(0.45f, 0.5f, 0.62f, 0.85f);
                b.grade.text = rec.Completed ? rec.BestGrade : "—";
                b.grade.color = c;
                b.score.text = rec.Completed ? $"{LevelRecords.FormatPoints(rec.BestScore)}\nPTS" : unplayedText;
                b.score.color = rec.Completed ? new Color(0.92f, 0.96f, 1f, 0.92f) : new Color(0.65f, 0.7f, 0.8f, 0.7f);
                if (b.topBar != null) b.topBar.color = c;
                var outline = b.topBar != null && b.topBar.transform.parent != null
                    ? b.topBar.transform.parent.GetComponent<Outline>() : null;
                if (outline != null) outline.effectColor = new Color(c.r, c.g, c.b, rec.Completed ? 0.75f : 0.32f);
            }

            InspectLevel(_inspectedLevel >= 0 && _inspectedLevel < levelScenes.Length ? _inspectedLevel : 0);
        }

        private void InspectLevel(int index)
        {
            if (_detailHeaderText == null || levelScenes == null || index < 0 || index >= levelScenes.Length) return;
            _inspectedLevel = index;
            string scene = levelScenes[index];
            string title = index < levelButtons.Length && levelButtons[index] != null && levelButtons[index].label != null
                ? levelButtons[index].label.text : scene;
            LevelRecord rec = LevelRecords.Load(scene);

            if (!rec.Completed)
            {
                _detailHeaderText.text = $"{title}   ·   {Loc.Pick("AÚN SIN COMPLETAR", "NOT COMPLETED YET")}";
                _detailHeaderText.color = NeonHudGraphics.Cyan;
                _detailTipText.text = Loc.Pick(
                    "Completa este nivel para registrar tu mejor rango, récord y saber cómo alcanzar rango A o S.",
                    "Complete this level to save your best rank, high score, and tips to reach A or S rank.");
                if (_detailAccentBar != null) _detailAccentBar.color = NeonHudGraphics.Cyan;
                return;
            }

            Color c = GradeColor(rec.BestGrade);
            string hex = ColorUtility.ToHtmlStringRGB(c);
            string bestRankLabel = Loc.Pick("MEJOR RANGO:", "BEST RANK:");
            _detailHeaderText.text = $"{title}   ·   {bestRankLabel} <color=#{hex}><b>{rec.BestGrade}</b></color>   ({LevelRecords.FormatPoints(rec.BestScore)} PTS)";
            _detailHeaderText.color = Color.white;
            if (_detailAccentBar != null) _detailAccentBar.color = c;

            if (rec.BestGrade == "S")
                _detailTipText.text = Loc.Pick(
                    "<color=#FF267F><b>★ ¡RANGO S MÁXIMO!</b></color>  Has dominado este nivel por completo.",
                    "<color=#FF267F><b>★ MAX S RANK!</b></color>  You have completely mastered this level.");
            else
                _detailTipText.text = string.IsNullOrEmpty(rec.Tip)
                    ? Loc.Pick(
                        $"Mejora tu combo, velocidad y variedad de bajas para subir al rango {rec.NextGrade}.",
                        $"Chain higher combos, move faster, and mix up kill styles to reach rank {rec.NextGrade}.")
                    : rec.Tip;
        }

        /// <summary>Añade el selector de idioma (Español / English) dentro del panel de Ajustes.</summary>
        private void BuildSettingsLanguageUI()
        {
            if (settingsPanel == null || settingsPanel.transform.Find("LanguageButton") != null) return;
            Transform root = settingsPanel.transform;

            var box = root.Find("Box") as RectTransform;
            if (box != null)
            {
                box.sizeDelta = new Vector2(Mathf.Max(box.sizeDelta.x, 900f), 810f);
                box.anchoredPosition = Vector2.zero;
            }

            Transform titleTr = root.Find("Title");
            if (titleTr != null) ((RectTransform)titleTr).anchoredPosition = new Vector2(0f, 326f);

            MoveRowWithLabel(root, volumeSlider != null ? volumeSlider.transform : null, "VOLUMEN", 206f);
            MoveRowWithLabel(root, musicSlider != null ? musicSlider.transform : null, "MÚSICA", 132f);
            MoveRowWithLabel(root, sfxSlider != null ? sfxSlider.transform : null, "EFECTOS", 58f);
            MoveRowWithLabel(root, fullscreenToggle != null ? fullscreenToggle.transform : null, "PANTALLA COMPLETA", -18f);

            NeonMenuButton backSettings = null;
            if (backButtons != null)
            {
                foreach (NeonMenuButton b in backButtons)
                    if (b != null && b.transform.IsChildOf(root)) { backSettings = b; break; }
            }
            if (backSettings != null)
            {
                ((RectTransform)backSettings.transform).anchoredPosition = new Vector2(0f, -278f);

                GameObject go = Instantiate(backSettings.gameObject, root);
                go.name = "LanguageButton";
                go.SetActive(true);
                var rt = (RectTransform)go.transform;
                rt.anchoredPosition = new Vector2(0f, -146f);
                rt.localScale = Vector3.one;

                _languageButton = go.GetComponent<NeonMenuButton>();
                _languageButton.neon = NeonHudGraphics.Cyan;
                _languageButton.borderNormal = new Color(NeonHudGraphics.Cyan.r * 0.65f, NeonHudGraphics.Cyan.g * 0.65f, NeonHudGraphics.Cyan.b * 0.65f, 0.95f);
                if (_languageButton.border != null) _languageButton.border.color = _languageButton.borderNormal;
                if (_languageButton.stripes != null) _languageButton.stripes.color = new Color(NeonHudGraphics.Cyan.r, NeonHudGraphics.Cyan.g, NeonHudGraphics.Cyan.b, _languageButton.stripesNormalAlpha);
                if (_languageButton.icon != null) _languageButton.icon.gameObject.SetActive(false);
                if (_languageButton.label != null)
                {
                    var lr = _languageButton.label.rectTransform;
                    lr.offsetMin = new Vector2(Mathf.Max(40f, lr.offsetMin.x - 62f), lr.offsetMin.y);
                }
                _languageButton.Clicked += _ =>
                {
                    Loc.Language = Loc.IsEnglish ? GameLanguage.Spanish : GameLanguage.English;
                };

                var navList = new List<Selectable>();
                if (volumeSlider) navList.Add(volumeSlider);
                if (musicSlider) navList.Add(musicSlider);
                if (sfxSlider) navList.Add(sfxSlider);
                if (fullscreenToggle) navList.Add(fullscreenToggle);
                navList.Add(_languageButton.GetComponent<Button>());
                navList.Add(backSettings.GetComponent<Button>());
                for (int i = 0; i < navList.Count; i++)
                {
                    navList[i].navigation = new Navigation
                    {
                        mode = Navigation.Mode.Explicit,
                        selectOnUp = navList[(i - 1 + navList.Count) % navList.Count],
                        selectOnDown = navList[(i + 1) % navList.Count],
                    };
                }
            }
        }

        private static void MoveRowWithLabel(Transform container, Transform control, string labelHint, float y)
        {
            if (control == null) return;
            var ctrlRt = (RectTransform)control;
            float oldY = ctrlRt.anchoredPosition.y;
            ctrlRt.anchoredPosition = new Vector2(ctrlRt.anchoredPosition.x, y);

            for (int i = 0; i < container.childCount; i++)
            {
                Transform child = container.GetChild(i);
                if (child == control || child.GetComponent<NeonMenuButton>() != null || child.GetComponent<Selectable>() != null) continue;
                var tmp = child.GetComponent<TMP_Text>();
                if (tmp == null) continue;
                var rt = (RectTransform)child;
                if (Mathf.Abs(rt.anchoredPosition.y - oldY) < 8f || string.Equals(tmp.text.Trim(), labelHint, System.StringComparison.OrdinalIgnoreCase))
                {
                    rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, y);
                    break;
                }
            }
        }

        private void CacheOriginalMenuTexts()
        {
            _originalTexts.Clear();
            foreach (TMP_Text tmp in GetComponentsInChildren<TMP_Text>(true))
            {
                if (tmp == null) continue;
                if (_languageButton != null && tmp.transform.IsChildOf(_languageButton.transform)) continue;
                if (tmp == _overallRankText || tmp == _detailHeaderText || tmp == _detailTipText) continue;
                if (tmp.transform.parent != null && tmp.transform.parent.name.StartsWith("LevelRankBadge_")) continue;
                if (!string.IsNullOrEmpty(tmp.text)) _originalTexts[tmp] = tmp.text;
            }
        }

        private void ApplyLanguage()
        {
            foreach (KeyValuePair<TMP_Text, string> pair in _originalTexts)
            {
                if (pair.Key != null) pair.Key.text = Loc.Translate(pair.Value);
            }
            if (_languageButton != null && _languageButton.label != null)
                _languageButton.label.text = Loc.Pick("IDIOMA: ESPAÑOL", "LANGUAGE: ENGLISH");
            RefreshLevelsRankUI();
        }

        private static Color GradeColor(string grade)
        {
            switch (grade)
            {
                case "S": return NeonHudGraphics.Pink;
                case "A": return NeonHudGraphics.Gold;
                case "B": return NeonHudGraphics.Cyan;
                case "C": return new Color(0.68f, 0.85f, 1f, 1f);
                default: return new Color(0.75f, 0.78f, 0.85f, 1f);
            }
        }

        private static RectTransform CreateCard(Transform parent, string name, Vector2 pos, Vector2 size,
            Color fill, Color accent, out Image topBar)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = fill;
            img.raycastTarget = false;

            var barGo = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            var barRt = (RectTransform)barGo.transform;
            barRt.SetParent(rt, false);
            barRt.anchorMin = new Vector2(0f, 1f);
            barRt.anchorMax = new Vector2(1f, 1f);
            barRt.pivot = new Vector2(0.5f, 1f);
            barRt.sizeDelta = new Vector2(0f, 3f);
            barRt.anchoredPosition = Vector2.zero;
            topBar = barGo.GetComponent<Image>();
            topBar.color = accent;
            topBar.raycastTarget = false;
            return rt;
        }

        private static TMP_Text CreateLabel(Transform parent, string name, string text, TMP_FontAsset font,
            float fontSize, FontStyles style, Color color, TextAlignmentOptions alignment, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void AddTrigger(EventTrigger trigger, EventTriggerType type, System.Action callback)
        {
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener(_ => callback());
            trigger.triggers.Add(entry);
        }

        private void ClosePanel()
        {
            if (_busy || _current == mainGroup) return;
            StartCoroutine(Switch(_current, mainGroup, _returnTo ? _returnTo : playButton));
        }

        private IEnumerator Switch(CanvasGroup from, CanvasGroup to, NeonMenuButton select)
        {
            _busy = true;
            from.interactable = false;
            from.blocksRaycasts = false;
            to.gameObject.SetActive(true);
            to.interactable = false;
            for (float t = 0f; t < panelFade; t += Time.unscaledDeltaTime)
            {
                float k = t / panelFade;
                from.alpha = 1f - k;
                to.alpha = k;
                yield return null;
            }
            from.alpha = 0f;
            if (from != mainGroup) from.gameObject.SetActive(false);
            to.alpha = 1f;
            to.interactable = true;
            to.blocksRaycasts = true;
            _current = to;
            _busy = false;

            if (select) Select(select);
            else
            {
                Selectable first = to.GetComponentInChildren<Selectable>();
                if (first) NeonMenuButton.SelectQuietly(first.gameObject);
            }
        }

        private static void HideInstant(CanvasGroup g)
        {
            if (!g) return;
            g.alpha = 0f;
            g.interactable = false;
            g.blocksRaycasts = false;
            g.gameObject.SetActive(false);
        }

        private static void Select(NeonMenuButton b)
        {
            if (b) NeonMenuButton.SelectQuietly(b.gameObject);
        }

        private void LoadScene(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return;
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogWarning($"La escena '{scene}' no está en Build Settings.");
                return;
            }
            _busy = true;
            // JUGAR and level selection start a fresh level checkpoint. Otherwise
            // CONTINUAR could reopen an older campaign after returning to the menu.
            SaveSystem.SaveCheckpoint(scene);
            SceneManager.LoadScene(scene);
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
