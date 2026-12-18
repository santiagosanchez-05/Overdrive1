using Overdrive.Core;
using Overdrive.Level;
using Overdrive.Scoring;
using Overdrive.UI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Overdrive.Story
{
    public sealed class EndingScreen : MonoBehaviour
    {
        [SerializeField] private EndingContent content;
        [SerializeField] private CanvasGroup screen, epilogue, credits, thanks;
        [SerializeField] private TMP_Text storyText, creditText, chapterText, hintText, skipText;
        [SerializeField] private RectTransform creditViewport;
        [SerializeField] private Button skipButton;
        [SerializeField] private Button menuButton;
        [SerializeField] private MusicVolume musicVolume;
        private float aliveTime, creditHeight;
        private bool loadedMenu;
        private RectTransform thanksCard;
        private TMP_Text thankYouTitle;
        private float thanksShownTime;

        public EndingTimeline Timeline { get; private set; }
        public EndingContent Content => content;

        private void Awake()
        {
            Time.timeScale = 1f;
            GameInput.Blocked = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            creditText.text = content.credits;
            Canvas.ForceUpdateCanvases();
            creditHeight = creditText.preferredHeight + 120f;
            creditText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, creditHeight);
            float seconds = Mathf.Max(content.minimumCreditsSeconds, (creditHeight + creditViewport.rect.height) / 65f);
            Timeline = new EndingTimeline(content.epilogue?.Length ?? 0, content.cardSeconds, seconds);
            StyleThanksScreen();
            Present();
        }

        /// <summary>
        /// Viste la pantalla final de "Gracias por jugar" con una tarjeta neón synthwave,
        /// separador luminoso, animación sutil y el resumen de rangos de la campaña.
        /// </summary>
        private void StyleThanksScreen()
        {
            if (thanks == null || thanks.transform.Find("ThanksCard") != null) return;
            Transform root = thanks.transform;

            var cardGo = new GameObject("ThanksCard", typeof(RectTransform), typeof(Image));
            thanksCard = (RectTransform)cardGo.transform;
            thanksCard.SetParent(root, false);
            thanksCard.SetAsFirstSibling();
            thanksCard.anchorMin = thanksCard.anchorMax = new Vector2(0.5f, 0.5f);
            thanksCard.anchoredPosition = new Vector2(0f, -10f);
            thanksCard.sizeDelta = new Vector2(1060f, 440f);

            var bg = cardGo.GetComponent<Image>();
            bg.color = new Color(0.025f, 0.018f, 0.068f, 0.90f);
            bg.raycastTarget = false;
            var outline = cardGo.AddComponent<Outline>();
            outline.effectColor = new Color(NeonHudGraphics.Cyan.r, NeonHudGraphics.Cyan.g, NeonHudGraphics.Cyan.b, 0.78f);
            outline.effectDistance = new Vector2(2f, -2f);

            // Resplandor exterior suave detrás de la tarjeta (para que el centro quede oscuro y nítido).
            AddGlowLayer(root, thanksCard.anchoredPosition, thanksCard.sizeDelta, 28f, new Color(NeonHudGraphics.Cyan.r, NeonHudGraphics.Cyan.g, NeonHudGraphics.Cyan.b, 0.08f));
            AddGlowLayer(root, thanksCard.anchoredPosition, thanksCard.sizeDelta, 12f, new Color(NeonHudGraphics.Pink.r, NeonHudGraphics.Pink.g, NeonHudGraphics.Pink.b, 0.14f));
            thanksCard.SetSiblingIndex(2);

            // Barra superior fucsia + rayas diagonales neón en las esquinas.
            AddBar(thanksCard, "TopBar", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 4f), NeonHudGraphics.Pink);
            AddBar(thanksCard, "BottomBar", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 2f), new Color(NeonHudGraphics.Cyan.r, NeonHudGraphics.Cyan.g, NeonHudGraphics.Cyan.b, 0.5f));
            for (int i = 0; i < 4; i++)
            {
                AddStripe(thanksCard, new Vector2(465f - i * 22f, 188f), new Color(NeonHudGraphics.Pink.r, NeonHudGraphics.Pink.g, NeonHudGraphics.Pink.b, 0.25f + i * 0.14f));
                AddStripe(thanksCard, new Vector2(-465f + i * 22f, 188f), new Color(NeonHudGraphics.Cyan.r, NeonHudGraphics.Cyan.g, NeonHudGraphics.Cyan.b, 0.25f + i * 0.14f));
            }

            // Separador central luminoso entre el título y la frase final.
            AddBar(thanksCard, "Divider", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 18f), new Vector2(540f, 2f), new Color(NeonHudGraphics.Cyan.r, NeonHudGraphics.Cyan.g, NeonHudGraphics.Cyan.b, 0.65f));

            // Estiliza los textos existentes ("Thank You" y "Last Line").
            Transform titleTr = root.Find("Thank You");
            TMP_FontAsset font = null;
            if (titleTr != null)
            {
                thankYouTitle = titleTr.GetComponent<TMP_Text>();
                if (thankYouTitle != null)
                {
                    font = thankYouTitle.font;
                    thankYouTitle.text = Loc.Pick("GRACIAS POR JUGAR", "THANK YOU FOR PLAYING");
                    thankYouTitle.fontSize = 64f;
                    thankYouTitle.fontStyle = FontStyles.Bold | FontStyles.Italic;
                    thankYouTitle.characterSpacing = 4f;
                    thankYouTitle.rectTransform.anchoredPosition = new Vector2(0f, 95f);
                    var sh = thankYouTitle.gameObject.GetComponent<Shadow>() ?? thankYouTitle.gameObject.AddComponent<Shadow>();
                    sh.effectColor = new Color(NeonHudGraphics.Pink.r, NeonHudGraphics.Pink.g, NeonHudGraphics.Pink.b, 0.75f);
                    sh.effectDistance = new Vector2(3f, -3f);
                }
            }

            Transform subTr = root.Find("Last Line");
            if (subTr != null)
            {
                var sub = subTr.GetComponent<TMP_Text>();
                if (sub != null)
                {
                    if (font == null) font = sub.font;
                    sub.text = Loc.Pick("La noche termina. La historia se queda contigo.", "The night fades. The story stays with you.");
                    sub.fontSize = 27f;
                    sub.fontStyle = FontStyles.Italic;
                    sub.color = NeonHudGraphics.Cyan;
                    sub.rectTransform.anchoredPosition = new Vector2(0f, -34f);
                }
            }

            // Resumen de rangos de la campaña en la parte baja de la tarjeta.
            string[] scenes = { "Level01", "Level02", "Level03", "Level04" };
            string bestGlobal = LevelRecords.BestOverall(scenes, out int completed);
            if (completed > 0)
            {
                string prefix = Loc.Pick("RANGOS DE CAMPAÑA", "CAMPAIGN RANKS");
                string bestTxt = !string.IsNullOrEmpty(bestGlobal)
                    ? $"   ·   {Loc.Pick("MEJOR:", "BEST:")} <color=#FF267F><b>{bestGlobal}</b></color>"
                    : "";
                AddCardText(thanksCard, "CampaignHeader", prefix + bestTxt, font, 18f, FontStyles.Bold | FontStyles.Italic,
                    new Color(0.84f, 0.92f, 1f, 0.88f), new Vector2(0f, -104f), new Vector2(960f, 28f));

                string[] shortNames = Loc.IsEnglish
                    ? new[] { "01 · HOUSE", "02 · ELYSIUM", "03 · LOFT", "04 · GETAWAY" }
                    : new[] { "01 · CASA", "02 · ELYSIUM", "03 · LOFT", "04 · HUIDA" };
                for (int i = 0; i < scenes.Length; i++)
                {
                    LevelRecord rec = LevelRecords.Load(scenes[i]);
                    string g = rec.Completed && !string.IsNullOrEmpty(rec.BestGrade) ? rec.BestGrade : "—";
                    Color c = GradeColor(g);
                    float x = (-1.5f + i) * 232f;
                    var pillGo = new GameObject($"RankPill_{i}", typeof(RectTransform), typeof(Image));
                    var pill = (RectTransform)pillGo.transform;
                    pill.SetParent(thanksCard, false);
                    pill.anchorMin = pill.anchorMax = new Vector2(0.5f, 0.5f);
                    pill.anchoredPosition = new Vector2(x, -158f);
                    pill.sizeDelta = new Vector2(212f, 54f);
                    var pImg = pillGo.GetComponent<Image>();
                    pImg.color = new Color(0.04f, 0.03f, 0.1f, 0.92f);
                    pImg.raycastTarget = false;
                    var pOut = pillGo.AddComponent<Outline>();
                    pOut.effectColor = new Color(c.r, c.g, c.b, rec.Completed ? 0.78f : 0.25f);
                    pOut.effectDistance = new Vector2(1.5f, -1.5f);

                    string hex = ColorUtility.ToHtmlStringRGB(c);
                    AddCardText(pill, "Label", $"<color=#C8DCF0>{shortNames[i]}</color>   <color=#{hex}><b>{g}</b></color>",
                        font, 18f, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(202f, 44f));
                }
            }
        }

        private static Color GradeColor(string grade)
        {
            switch (grade)
            {
                case "S": return NeonHudGraphics.Pink;
                case "A": return NeonHudGraphics.Gold;
                case "B": return NeonHudGraphics.Cyan;
                case "C":
                case "D": return new Color(0.76f, 0.86f, 1f, 1f);
                default: return new Color(0.45f, 0.5f, 0.6f, 0.75f);
            }
        }

        private static void AddGlowLayer(Transform parent, Vector2 pos, Vector2 size, float expand, Color color)
        {
            var go = new GameObject("Glow", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.SetAsFirstSibling();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size + Vector2.one * (expand * 2f);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        private static void AddBar(RectTransform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 pivot,
            Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        private static void AddStripe(RectTransform parent, Vector2 pos, Color color)
        {
            var go = new GameObject("Stripe", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(10f, 34f);
            rt.localRotation = Quaternion.Euler(0f, 0f, -18f);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        private static void AddCardText(RectTransform parent, string name, string text, TMP_FontAsset font,
            float size, FontStyles style, Color color, Vector2 pos, Vector2 bounds)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = bounds;
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            aliveTime += dt;
            Timeline.Tick(dt);
            // Ignore the key which opened this scene and rapid repeats across the final card.
            if (aliveTime > .6f && Timeline.Elapsed > .35f)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) Skip();
                else if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return)) Timeline.Advance();
            }
            Present();
            if (Timeline.Phase == EndingPhase.Leaving && Timeline.Elapsed >= .7f && !loadedMenu)
            {
                loadedMenu = true;
                SaveSystem.SaveCheckpoint("Menu");
                Time.timeScale = 1f;
                GameInput.Blocked = false;
                SceneManager.LoadScene("Menu");
            }
        }

        public void Skip()
        {
            if (Timeline.Phase == EndingPhase.Epilogue) Timeline.SkipEpilogue();
            else Timeline.Advance();
        }

        public void ReturnToMenu() => Timeline.RequestReturn();

        private void Present()
        {
            var phase = Timeline.Phase;
            float fade = Mathf.Clamp01(Timeline.Elapsed / .7f);
            screen.alpha = phase == EndingPhase.Leaving ? 1f - fade : Mathf.Clamp01(aliveTime / 1.1f);
            if (musicVolume != null) musicVolume.baseVolume = .5f * screen.alpha;
            if (phase == EndingPhase.Leaving) return;
            SetVisible(epilogue, phase == EndingPhase.Epilogue);
            SetVisible(credits, phase == EndingPhase.Credits);
            SetVisible(thanks, phase == EndingPhase.Thanks);
            chapterText.text = phase == EndingPhase.Epilogue
                ? Loc.Pick("EPÍLOGO / PISO FRANCO", "EPILOGUE / SAFE HOUSE")
                : Loc.Pick("FIN DE LA HUIDA / OVERDRIVE", "END OF THE RUN / OVERDRIVE");
            if (phase == EndingPhase.Epilogue)
            {
                storyText.text = Loc.Translate(content.epilogue[Timeline.Card]);
                epilogue.alpha = Mathf.Min(fade, Mathf.Clamp01((content.cardSeconds - Timeline.Elapsed) / .7f));
            }
            if (phase == EndingPhase.Credits)
            {
                credits.alpha = fade;
                creditText.rectTransform.anchoredPosition = new Vector2(0f,
                    Mathf.Lerp(-creditViewport.rect.height, creditHeight, Timeline.CreditsProgress));
            }
            if (phase == EndingPhase.Thanks)
            {
                thanksShownTime += Time.unscaledDeltaTime;
                float intro = Mathf.Clamp01(thanksShownTime / 0.55f);
                float ease = 1f - (1f - intro) * (1f - intro) * (1f - intro);
                thanks.alpha = ease;
                if (thanksCard != null)
                    thanksCard.localScale = Vector3.one * Mathf.Lerp(0.93f, 1f, ease);
                if (thankYouTitle != null)
                {
                    float pulse = 0.92f + 0.08f * Mathf.Sin(thanksShownTime * 3.2f);
                    thankYouTitle.color = new Color(1f, 0.94f + 0.06f * pulse, 1f, 1f);
                }
            }
            else
            {
                thanksShownTime = 0f;
            }
            hintText.text = phase == EndingPhase.Thanks
                ? Loc.Pick("ESPACIO / ENTER · VOLVER AL MENÚ", "SPACE / ENTER · BACK TO MENU")
                : Loc.Pick("ESPACIO / ENTER · AVANZAR", "SPACE / ENTER · CONTINUE");
            skipButton.gameObject.SetActive(phase == EndingPhase.Epilogue || phase == EndingPhase.Credits);
            skipText.text = phase == EndingPhase.Epilogue
                ? Loc.Pick("VER CRÉDITOS", "SKIP TO CREDITS")
                : Loc.Pick("FINALIZAR CRÉDITOS", "FINISH CREDITS");
            if (menuButton != null)
            {
                var menuLabel = menuButton.GetComponentInChildren<TMP_Text>();
                if (menuLabel != null) menuLabel.text = Loc.Pick("MENÚ PRINCIPAL", "MAIN MENU");
                ((RectTransform)menuButton.transform).anchoredPosition = new Vector2(phase == EndingPhase.Thanks ? 0f : 285f, -423f);
            }
        }

        private static void SetVisible(CanvasGroup group, bool visible)
        {
            group.alpha = visible ? 1f : 0f;
            group.interactable = visible;
            group.blocksRaycasts = visible;
        }
    }
}
