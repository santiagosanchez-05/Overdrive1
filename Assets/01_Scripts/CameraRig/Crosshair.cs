using System.Collections.Generic;
using Overdrive.Core;
using Overdrive.Weapons;
using UnityEngine;
using UnityEngine.UI;

namespace Overdrive.CameraRig
{
    /// <summary>
    /// Mira blanca: sigue al ratón en la vista cenital y queda fija en el centro en primera persona.
    /// Se tiñe en rojo-coral cuando un enemigo está al alcance cuerpo a cuerpo y muestra un marcador X
    /// al conectar un golpe. Se oculta en pausa. La crea <see cref="FirstPersonCamera"/>.
    /// </summary>
    public class Crosshair : MonoBehaviour
    {
        public static Crosshair Instance { get; private set; }

        [SerializeField] private float size = 30f;
        [SerializeField] private float thickness = 3f;
        [SerializeField] private float gap = 6f;
        [SerializeField] private Color color = Color.white;
        [SerializeField] private Color meleeInRangeColor = new Color(1f, 0.26f, 0.34f, 1f);
        [SerializeField] private Color hitColor = new Color(1f, 0.92f, 0.38f, 1f);
        [SerializeField] private Color killColor = new Color(1f, 0.14f, 0.28f, 1f);
        [SerializeField] private Color outline = new Color(0f, 0f, 0f, 0.8f);

        private const float HitDuration = 0.2f;

        private RectTransform root;
        private RectTransform hitRoot;
        private Canvas canvas;
        private readonly List<Image> reticleBars = new List<Image>();
        private readonly List<Image> hitBars = new List<Image>();
        private PlayerWeapons playerWeapons;
        private float hitLeft;
        private bool hitLethal;
        private float inRangeBlend;

        /// <summary>Muestra un marcador de impacto (X) breve en la mira.</summary>
        public static void ShowHit(bool lethal = false)
        {
            if (Instance == null) return;
            Instance.hitLeft = HitDuration;
            Instance.hitLethal = lethal;
        }

        private void Awake()
        {
            Instance = this;
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40; // por debajo del menú de pausa
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            root = new GameObject("Reticle", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(transform, false);
            root.anchorMin = root.anchorMax = Vector2.zero;
            root.sizeDelta = Vector2.one * size;

            float arm = (size - gap) / 2f;
            float offset = gap / 2f + arm / 2f;
            Bar(root, new Vector2(0f, offset), new Vector2(thickness, arm), 0f, reticleBars);
            Bar(root, new Vector2(0f, -offset), new Vector2(thickness, arm), 0f, reticleBars);
            Bar(root, new Vector2(offset, 0f), new Vector2(arm, thickness), 0f, reticleBars);
            Bar(root, new Vector2(-offset, 0f), new Vector2(arm, thickness), 0f, reticleBars);
            Bar(root, Vector2.zero, new Vector2(thickness, thickness), 0f, reticleBars);

            // Marcador diagonal X de confirmación de impacto.
            hitRoot = new GameObject("HitMarker", typeof(RectTransform)).GetComponent<RectTransform>();
            hitRoot.SetParent(root, false);
            hitRoot.anchorMin = hitRoot.anchorMax = new Vector2(0.5f, 0.5f);
            hitRoot.anchoredPosition = Vector2.zero;
            hitRoot.sizeDelta = Vector2.one * (size * 1.4f);

            float diag = 11f;
            float diagLen = 11f;
            float diagThick = 3.2f;
            Bar(hitRoot, new Vector2(diag, diag), new Vector2(diagThick, diagLen), -45f, hitBars);
            Bar(hitRoot, new Vector2(-diag, -diag), new Vector2(diagThick, diagLen), -45f, hitBars);
            Bar(hitRoot, new Vector2(-diag, diag), new Vector2(diagThick, diagLen), 45f, hitBars);
            Bar(hitRoot, new Vector2(diag, -diag), new Vector2(diagThick, diagLen), 45f, hitBars);
            hitRoot.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Bar(Transform parent, Vector2 position, Vector2 barSize, float angle, List<Image> bucket)
        {
            var rt = new GameObject("Bar", typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchoredPosition = position;
            rt.sizeDelta = barSize;
            if (Mathf.Abs(angle) > 0.01f) rt.localRotation = Quaternion.Euler(0f, 0f, angle);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            var shadow = rt.gameObject.AddComponent<Outline>();
            shadow.effectColor = outline;
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
            bucket.Add(image);
        }

        private void LateUpdate()
        {
            bool show = !GameInput.Blocked;
            root.gameObject.SetActive(show);
            if (!show) return;
            Vector2 screen = ViewMode.FirstPerson
                ? new Vector2(Screen.width / 2f, Screen.height / 2f)
                : (Vector2)GameInput.MousePosition;
            // De píxeles de pantalla a unidades del canvas.
            root.anchoredPosition = screen / canvas.scaleFactor;

            if (playerWeapons == null) playerWeapons = FindAnyObjectByType<PlayerWeapons>();
            bool inMeleeRange = playerWeapons != null && playerWeapons.isActiveAndEnabled && playerWeapons.PreviewMeleeTarget() != null;
            inRangeBlend = Mathf.MoveTowards(inRangeBlend, inMeleeRange ? 1f : 0f, Time.unscaledDeltaTime * 14f);

            Color reticleColor = Color.Lerp(color, meleeInRangeColor, inRangeBlend);
            for (int i = 0; i < reticleBars.Count; i++) reticleBars[i].color = reticleColor;
            float reticleScale = Mathf.Lerp(1f, 1.18f, inRangeBlend);
            root.localScale = Vector3.one * reticleScale;

            if (hitLeft > 0f)
            {
                hitLeft = Mathf.Max(0f, hitLeft - Time.unscaledDeltaTime);
                float t = hitLeft / HitDuration;
                hitRoot.gameObject.SetActive(true);
                float baseScale = hitLethal ? 1.25f : 1f;
                hitRoot.localScale = Vector3.one * (baseScale * Mathf.Lerp(0.82f, 1.22f, t));
                Color c = hitLethal ? killColor : hitColor;
                c.a = Mathf.Clamp01(t * 1.4f);
                for (int i = 0; i < hitBars.Count; i++) hitBars[i].color = c;
            }
            else if (hitRoot.gameObject.activeSelf)
            {
                hitRoot.gameObject.SetActive(false);
            }
        }
    }
}
