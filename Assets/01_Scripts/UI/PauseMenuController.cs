using System.Collections;
using System.Collections.Generic;
using Overdrive.Core;
using Overdrive.Level;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Overdrive.UI
{
    /// <summary>
    /// Menú de pausa (Esc o P): reanudar, controles, reiniciar nivel (con confirmación),
    /// volumen y volver al menú. Mientras está abierto el tiempo se detiene y los controles se bloquean.
    /// </summary>
    public class PauseMenuController : MonoBehaviour
    {
        private enum SubView
        {
            Main,
            Controls,
            ConfirmRestart,
        }

        [Header("Partes")]
        public CanvasGroup panel;
        public NeonMenuButton resumeButton;
        public NeonMenuButton saveButton;
        public NeonMenuButton menuButton;
        public Slider musicSlider;
        public Slider sfxSlider;
        public TMP_Text status;

        [Header("Escena")]
        public string menuScene = "Menu";

        [Header("Animación")]
        public float fade = 0.2f;
        public float statusTime = 2.5f;

        private LevelManager level;
        private bool open;
        private bool leaving;
        private Coroutine fadeRoutine;
        private Coroutine statusRoutine;
        private bool completeHandled;

        private SubView currentView = SubView.Main;
        private TMP_Text titleText;
        private GameObject mainView;
        private GameObject controlsView;
        private GameObject confirmRestartView;
        private NeonMenuButton controlsButton;
        private NeonMenuButton restartButton;
        private NeonMenuButton controlsBackButton;
        private NeonMenuButton confirmYesButton;
        private NeonMenuButton confirmCancelButton;

        public bool IsOpen => open;

        private void Awake()
        {
            GameInput.Blocked = false;
            Time.timeScale = 1f;
            Hide();
        }

        private void Start()
        {
            level = FindAnyObjectByType<LevelManager>();
            if (saveButton) saveButton.gameObject.SetActive(false);

            BuildPauseStructure();

            resumeButton.Clicked += _ => Resume();
            menuButton.Clicked += _ => GoToMenu();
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
        }

        /// <summary>
        /// Organiza el panel de pausa en 3 subvistas (principal, controles y confirmación de reinicio),
        /// clonando botones NeonMenuButton existentes para conservar sonido, estilo y navegación.
        /// </summary>
        private void BuildPauseStructure()
        {
            if (panel == null || panel.transform.Find("MainView") != null) return;
            Transform root = panel.transform;

            var box = root.Find("Box") as RectTransform;
            if (box != null)
            {
                box.sizeDelta = new Vector2(Mathf.Max(box.sizeDelta.x, 900f), 820f);
                box.anchoredPosition = Vector2.zero;
            }

            Transform titleTr = root.Find("Title");
            if (titleTr != null)
            {
                titleText = titleTr.GetComponent<TMP_Text>();
                ((RectTransform)titleTr).anchoredPosition = new Vector2(0f, 330f);
            }
            if (status != null) status.rectTransform.anchoredPosition = new Vector2(0f, 268f);

            // Contenedor para los elementos de la vista principal de pausa.
            mainView = CreateStretchContainer(root, "MainView");
            var toMove = new List<Transform>();
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                string n = child.name;
                if (n == "Dim" || n == "Neon Ambience" || n == "Box" || n == "Title" || n == "Status" || n == "MainView") continue;
                toMove.Add(child);
            }
            foreach (Transform child in toMove) child.SetParent(mainView.transform, true);

            // Clona botones neón reales para CONTROLES y REINICIAR NIVEL.
            controlsButton = CloneButton(resumeButton, mainView.transform, "ControlsButton",
                Loc.Pick("CONTROLES", "CONTROLS"), new Vector2(0f, 90f), NeonHudGraphics.Cyan);
            controlsButton.Clicked += _ => ShowView(SubView.Controls);

            restartButton = CloneButton(menuButton != null ? menuButton : resumeButton, mainView.transform, "RestartButton",
                Loc.Pick("REINICIAR NIVEL", "RESTART LEVEL"), new Vector2(0f, -10f), NeonHudGraphics.Pink);
            restartButton.Clicked += _ => ShowView(SubView.ConfirmRestart);

            if (resumeButton != null && resumeButton.label != null)
                resumeButton.label.text = Loc.Pick("REANUDAR", "RESUME");
            if (menuButton != null && menuButton.label != null)
                menuButton.label.text = Loc.Pick("MENÚ PRINCIPAL", "MAIN MENU");

            // Reposiciona y traduce las etiquetas de los sliders de volumen.
            SetY(resumeButton != null ? resumeButton.transform : null, 190f);
            MoveSliderWithLabel(mainView.transform, musicSlider, "MÚSICA", -105f, Loc.Pick("MÚSICA", "MUSIC"));
            MoveSliderWithLabel(mainView.transform, sfxSlider, "EFECTOS", -175f, Loc.Pick("EFECTOS", "SFX"));
            SetY(menuButton != null ? menuButton.transform : null, -280f);

            WireVertical(new Selectable[]
            {
                resumeButton != null ? resumeButton.GetComponent<Button>() : null,
                controlsButton != null ? controlsButton.GetComponent<Button>() : null,
                restartButton != null ? restartButton.GetComponent<Button>() : null,
                musicSlider,
                sfxSlider,
                menuButton != null ? menuButton.GetComponent<Button>() : null,
            });

            BuildControlsView(root);
            BuildConfirmRestartView(root);
            ShowView(SubView.Main, selectDefault: false);
        }

        private void BuildControlsView(Transform root)
        {
            controlsView = CreateStretchContainer(root, "ControlsView");
            TMP_FontAsset font = status != null ? status.font : (titleText != null ? titleText.font : null);
            bool driving = level == null;

            var cardGo = new GameObject("ControlsCard", typeof(RectTransform), typeof(Image));
            var card = (RectTransform)cardGo.transform;
            card.SetParent(controlsView.transform, false);
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(820f, 430f);
            card.anchoredPosition = new Vector2(0f, 20f);
            var bg = cardGo.GetComponent<Image>();
            bg.color = new Color(0.03f, 0.025f, 0.08f, 0.88f);
            bg.raycastTarget = false;

            var bar = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            var barRt = (RectTransform)bar.transform;
            barRt.SetParent(card, false);
            barRt.anchorMin = new Vector2(0f, 1f);
            barRt.anchorMax = new Vector2(1f, 1f);
            barRt.pivot = new Vector2(0.5f, 1f);
            barRt.sizeDelta = new Vector2(0f, 3f);
            barRt.anchoredPosition = Vector2.zero;
            var barImg = bar.GetComponent<Image>();
            barImg.color = NeonHudGraphics.Cyan;
            barImg.raycastTarget = false;

            if (driving)
            {
                string body = Loc.Pick(
                    "<color=#23D8EF><b>A / D</b></color>   Conducir y esquivar\n" +
                    "<color=#23D8EF><b>RATÓN</b></color>   Apuntar torreta\n" +
                    "<color=#23D8EF><b>CLIC IZQ</b></color>   Disparar\n" +
                    "<color=#FF267F><b>R / ESPACIO</b></color>   Reiniciar al ser destruido\n" +
                    "<color=#FF267F><b>ESC / P</b></color>   Abrir o cerrar pausa",
                    "<color=#23D8EF><b>A / D</b></color>   Steer & dodge\n" +
                    "<color=#23D8EF><b>MOUSE</b></color>   Aim weapon\n" +
                    "<color=#23D8EF><b>LEFT CLICK</b></color>   Shoot\n" +
                    "<color=#FF267F><b>R / SPACE</b></color>   Restart when wrecked\n" +
                    "<color=#FF267F><b>ESC / P</b></color>   Pause / Resume");
                AddText(card, "Body", body, font, 25f, FontStyles.Normal,
                    new Color(0.94f, 0.97f, 1f, 0.96f), TextAlignmentOptions.Center, new Vector2(0f, 10f), new Vector2(760f, 320f), 18f);
            }
            else
            {
                string leftCol = Loc.Pick(
                    "<color=#23D8EF><b>WASD</b></color>   Moverse\n" +
                    "<color=#23D8EF><b>RATÓN</b></color>   Apuntar / Mirar\n" +
                    "<color=#23D8EF><b>CLIC IZQ</b></color>   Golpear / Disparar\n" +
                    "<color=#23D8EF><b>CLIC DER</b></color>   Lanzar arma\n" +
                    "<color=#23D8EF><b>E</b></color>   Recoger / Cambiar arma",
                    "<color=#23D8EF><b>WASD</b></color>   Move\n" +
                    "<color=#23D8EF><b>MOUSE</b></color>   Aim / Look\n" +
                    "<color=#23D8EF><b>LEFT CLICK</b></color>   Attack / Shoot\n" +
                    "<color=#23D8EF><b>RIGHT CLICK</b></color>   Throw weapon\n" +
                    "<color=#23D8EF><b>E</b></color>   Pick up / Swap weapon");
                string rightCol = Loc.Pick(
                    "<color=#FF267F><b>ESPACIO</b></color>   Rematar en el suelo\n" +
                    "<color=#FF267F><b>CTRL</b></color>   Sigilo (sin ruido)\n" +
                    "<color=#FF267F><b>SHIFT</b></color>   Adelantar cámara\n" +
                    "<color=#FF267F><b>V</b></color>   Vista cenital / 1ª persona\n" +
                    "<color=#FF267F><b>ESC / P</b></color>   Pausa",
                    "<color=#FF267F><b>SPACE</b></color>   Finish downed enemy\n" +
                    "<color=#FF267F><b>CTRL</b></color>   Sneak (silent)\n" +
                    "<color=#FF267F><b>SHIFT</b></color>   Look ahead\n" +
                    "<color=#FF267F><b>V</b></color>   Top-down / First-person\n" +
                    "<color=#FF267F><b>ESC / P</b></color>   Pause");

                AddText(card, "LeftCol", leftCol, font, 23f, FontStyles.Normal,
                    new Color(0.94f, 0.97f, 1f, 0.96f), TextAlignmentOptions.TopLeft, new Vector2(-190f, 40f), new Vector2(365f, 270f), 18f);
                AddText(card, "RightCol", rightCol, font, 23f, FontStyles.Normal,
                    new Color(0.94f, 0.97f, 1f, 0.96f), TextAlignmentOptions.TopLeft, new Vector2(200f, 40f), new Vector2(385f, 270f), 18f);

                string tip = Loc.Pick(
                    "<color=#23D8EF><b>CONSEJO:</b></color> Cuando un enemigo caiga aturdido, acércate y pulsa <color=#FF267F><b>ESPACIO</b></color> para rematarlo.\n" +
                    "Al morir puedes pulsar <color=#23D8EF><b>R</b></color> o <color=#23D8EF><b>ESPACIO</b></color> para reiniciar al instante.",
                    "<color=#23D8EF><b>TIP:</b></color> When an enemy is knocked down, walk up and press <color=#FF267F><b>SPACE</b></color> to finish them off.\n" +
                    "When dead, press <color=#23D8EF><b>R</b></color> or <color=#23D8EF><b>SPACE</b></color> to restart immediately.");
                AddText(card, "Tip", tip, font, 19f, FontStyles.Italic,
                    new Color(0.8f, 0.88f, 0.96f, 0.9f), TextAlignmentOptions.Center, new Vector2(0f, -155f), new Vector2(760f, 75f), 8f);
            }

            controlsBackButton = CloneButton(resumeButton, controlsView.transform, "ControlsBackButton",
                Loc.Pick("VOLVER", "BACK"), new Vector2(0f, -280f), NeonHudGraphics.Cyan);
            controlsBackButton.Clicked += _ => ShowView(SubView.Main, focusTarget: controlsButton);
            WireVertical(new Selectable[] { controlsBackButton.GetComponent<Button>() });
            controlsView.SetActive(false);
        }

        private void BuildConfirmRestartView(Transform root)
        {
            confirmRestartView = CreateStretchContainer(root, "ConfirmRestartView");
            TMP_FontAsset font = status != null ? status.font : (titleText != null ? titleText.font : null);

            var cardGo = new GameObject("ConfirmCard", typeof(RectTransform), typeof(Image));
            var card = (RectTransform)cardGo.transform;
            card.SetParent(confirmRestartView.transform, false);
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(760f, 210f);
            card.anchoredPosition = new Vector2(0f, 95f);
            var bg = cardGo.GetComponent<Image>();
            bg.color = new Color(0.04f, 0.02f, 0.08f, 0.9f);
            bg.raycastTarget = false;

            var bar = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            var barRt = (RectTransform)bar.transform;
            barRt.SetParent(card, false);
            barRt.anchorMin = new Vector2(0f, 1f);
            barRt.anchorMax = new Vector2(1f, 1f);
            barRt.pivot = new Vector2(0.5f, 1f);
            barRt.sizeDelta = new Vector2(0f, 3f);
            barRt.anchoredPosition = Vector2.zero;
            var barImg = bar.GetComponent<Image>();
            barImg.color = NeonHudGraphics.Pink;
            barImg.raycastTarget = false;

            AddText(card, "Question", Loc.Pick("¿SEGURO QUE QUIERES REINICIAR EL NIVEL?", "RESTART THIS LEVEL?"), font, 28f, FontStyles.Bold,
                Color.white, TextAlignmentOptions.Center, new Vector2(0f, 32f), new Vector2(710f, 60f), 6f);
            AddText(card, "Warning", Loc.Pick("Perderás el progreso actual de este intento.", "You will lose your progress in the current run."), font, 22f, FontStyles.Normal,
                new Color(0.84f, 0.9f, 0.98f, 0.88f), TextAlignmentOptions.Center, new Vector2(0f, -42f), new Vector2(710f, 50f), 6f);

            confirmYesButton = CloneButton(menuButton != null ? menuButton : resumeButton, confirmRestartView.transform,
                "ConfirmYesButton", Loc.Pick("SÍ, REINICIAR", "YES, RESTART"), new Vector2(0f, -95f), NeonHudGraphics.Pink);
            confirmYesButton.Clicked += _ => ConfirmRestart();

            confirmCancelButton = CloneButton(resumeButton, confirmRestartView.transform,
                "ConfirmCancelButton", Loc.Pick("CANCELAR", "CANCEL"), new Vector2(0f, -205f), NeonHudGraphics.Cyan);
            confirmCancelButton.Clicked += _ => ShowView(SubView.Main, focusTarget: restartButton);

            WireVertical(new Selectable[]
            {
                confirmYesButton.GetComponent<Button>(),
                confirmCancelButton.GetComponent<Button>(),
            });
            confirmRestartView.SetActive(false);
        }

        private void ShowView(SubView view, bool selectDefault = true, NeonMenuButton focusTarget = null)
        {
            currentView = view;
            if (mainView != null) mainView.SetActive(view == SubView.Main);
            if (controlsView != null) controlsView.SetActive(view == SubView.Controls);
            if (confirmRestartView != null) confirmRestartView.SetActive(view == SubView.ConfirmRestart);
            if (status != null) status.gameObject.SetActive(view == SubView.Main);

            if (titleText != null)
            {
                titleText.text = view == SubView.Controls ? Loc.Pick("CONTROLES", "CONTROLS")
                    : view == SubView.ConfirmRestart ? Loc.Pick("REINICIAR NIVEL", "RESTART LEVEL")
                    : Loc.Pick("PAUSA", "PAUSED");
            }

            if (!selectDefault) return;
            GameObject target = focusTarget != null ? focusTarget.gameObject
                : view == SubView.Controls && controlsBackButton != null ? controlsBackButton.gameObject
                : view == SubView.ConfirmRestart && confirmCancelButton != null ? confirmCancelButton.gameObject
                : resumeButton != null ? resumeButton.gameObject : null;
            if (target != null) NeonMenuButton.SelectQuietly(target);
        }

        private void ConfirmRestart()
        {
            leaving = true;
            open = false;
            LevelRestart.Restart();
        }

        private static GameObject CreateStretchContainer(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go;
        }

        private static NeonMenuButton CloneButton(NeonMenuButton template, Transform parent, string name, string labelText,
            Vector2 anchoredPos, Color accent)
        {
            GameObject go = Instantiate(template.gameObject, parent);
            go.name = name;
            go.SetActive(true);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = anchoredPos;
            rt.localScale = Vector3.one;

            var btn = go.GetComponent<NeonMenuButton>();
            if (btn.label != null)
            {
                btn.label.text = labelText;
                var labelRt = btn.label.rectTransform;
                labelRt.offsetMin = new Vector2(Mathf.Max(40f, labelRt.offsetMin.x - 62f), labelRt.offsetMin.y);
            }
            btn.neon = accent;
            btn.borderNormal = new Color(accent.r * 0.65f, accent.g * 0.65f, accent.b * 0.65f, 0.95f);
            if (btn.border != null) btn.border.color = btn.borderNormal;
            if (btn.stripes != null) btn.stripes.color = new Color(accent.r, accent.g, accent.b, btn.stripesNormalAlpha);
            if (btn.icon != null) btn.icon.gameObject.SetActive(false);
            return btn;
        }

        private static void MoveSliderWithLabel(Transform container, Slider slider, string labelHint, float y, string localizedLabel)
        {
            if (slider == null) return;
            var sliderRt = (RectTransform)slider.transform;
            float oldY = sliderRt.anchoredPosition.y;
            sliderRt.anchoredPosition = new Vector2(sliderRt.anchoredPosition.x, y);

            for (int i = 0; i < container.childCount; i++)
            {
                Transform child = container.GetChild(i);
                if (child == slider.transform || child.GetComponent<NeonMenuButton>() != null || child.GetComponent<Slider>() != null) continue;
                var tmp = child.GetComponent<TMP_Text>();
                if (tmp == null) continue;
                var rt = (RectTransform)child;
                if (Mathf.Abs(rt.anchoredPosition.y - oldY) < 8f || string.Equals(tmp.text.Trim(), labelHint, System.StringComparison.OrdinalIgnoreCase))
                {
                    rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, y);
                    tmp.text = localizedLabel;
                    break;
                }
            }
        }

        private static void SetY(Transform tr, float y)
        {
            if (tr is RectTransform rt) rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, y);
        }

        private static void WireVertical(Selectable[] raw)
        {
            var items = new List<Selectable>();
            foreach (Selectable s in raw)
                if (s != null && s.gameObject.activeSelf) items.Add(s);
            for (int i = 0; i < items.Count; i++)
            {
                items[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = items[(i - 1 + items.Count) % items.Count],
                    selectOnDown = items[(i + 1) % items.Count],
                };
            }
        }

        private static void AddText(Transform parent, string name, string content, TMP_FontAsset font,
            float fontSize, FontStyles style, Color color, TextAlignmentOptions alignment, Vector2 pos, Vector2 size, float lineSpacing)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = content;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.lineSpacing = lineSpacing;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.raycastTarget = false;
        }

        private void OnDestroy()
        {
            GameInput.Blocked = false;
            Time.timeScale = 1f;
        }

        private void Update()
        {
            // Nivel superado: la partida guardada ya no tiene sentido.
            if (!completeHandled && level != null && level.Progress.State == LevelState.Complete)
            {
                completeHandled = true; // el LevelManager ya dejó el punto de guardado del nivel siguiente
            }

            if (leaving || !GameInput.PausePressed) return;
            if (!open)
            {
                Pause();
                return;
            }
            // Si estamos dentro de Controles o Confirmación, Esc/P vuelve al menú principal de pausa.
            if (currentView != SubView.Main)
            {
                NeonMenuButton returnFocus = currentView == SubView.Controls ? controlsButton : restartButton;
                ShowView(SubView.Main, focusTarget: returnFocus);
                return;
            }
            Resume();
        }

        public void Pause()
        {
            if (open || leaving) return;
            open = true;
            Time.timeScale = 0f;
            GameInput.Blocked = true;
            if (status) status.text = "";
            if (musicSlider) musicSlider.SetValueWithoutNotify(AudioPrefs.Music);
            if (sfxSlider) sfxSlider.SetValueWithoutNotify(AudioPrefs.Sfx);
            panel.gameObject.SetActive(true);
            ShowView(SubView.Main, selectDefault: true);
            Fade(1f);
        }

        public void Resume()
        {
            if (!open) return;
            open = false;
            Time.timeScale = 1f;
            GameInput.Blocked = false;
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            Fade(0f);
        }

        private void SaveGame()
        {
            bool canSave = level != null && level.Player != null && !level.Player.IsDead
                           && level.Progress.State != LevelState.Complete && level.Progress.State != LevelState.Failed;
            string msg = !canSave ? "NO SE PUEDE GUARDAR AHORA"
                : SaveSystem.Save() ? "PARTIDA GUARDADA · " + SaveSystem.SavedAt
                : "ERROR AL GUARDAR";
            if (statusRoutine != null) StopCoroutine(statusRoutine);
            statusRoutine = StartCoroutine(ShowStatus(msg));
        }

        private IEnumerator ShowStatus(string msg)
        {
            if (!status) yield break;
            status.text = msg;
            yield return new WaitForSecondsRealtime(statusTime);
            status.text = "";
        }

        private void GoToMenu()
        {
            leaving = true;
            Time.timeScale = 1f;
            GameInput.Blocked = false;
            SceneManager.LoadScene(menuScene);
        }

        private void Hide()
        {
            if (!panel) return;
            panel.alpha = 0f;
            panel.interactable = false;
            panel.blocksRaycasts = false;
            panel.gameObject.SetActive(false);
        }

        private void Fade(float target)
        {
            if (fadeRoutine != null) StopCoroutine(fadeRoutine);
            fadeRoutine = StartCoroutine(FadeTo(target));
        }

        private IEnumerator FadeTo(float target)
        {
            panel.interactable = target > 0f;
            panel.blocksRaycasts = target > 0f;
            float start = panel.alpha;
            for (float t = 0f; t < fade; t += Time.unscaledDeltaTime)
            {
                panel.alpha = Mathf.Lerp(start, target, t / fade);
                yield return null;
            }
            panel.alpha = target;
            if (target <= 0f) panel.gameObject.SetActive(false);
        }
    }
}
