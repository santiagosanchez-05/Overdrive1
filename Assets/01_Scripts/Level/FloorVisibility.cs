using System.Collections.Generic;
using System.Text.RegularExpressions;
using Overdrive.Combat;
using Overdrive.Core;
using Overdrive.Enemies;
using Overdrive.UI;
using Overdrive.Weapons;
using UnityEngine;

namespace Overdrive.Level
{
    /// <summary>
    /// Con cámara cenital, los pisos de arriba taparían al jugador: se ocultan los pisos superiores
    /// al del jugador, y también los enemigos, armas y sangre que estén en ellos.
    /// En Play Mode aplica histéresis en las escaleras (sin parpadeo en el rellano), encendido suave
    /// de las luces del piso superior y una micro-transición visual con indicador discreto de planta.
    /// </summary>
    public class FloorVisibility : MonoBehaviour
    {
        [SerializeField] private Transform player;
        [Tooltip("Raíz de cada piso, empezando por el piso 1 (la planta baja siempre se ve).")]
        [SerializeField] private GameObject[] upperFloors = new GameObject[0];
        [SerializeField] private BriefcasePickup briefcase;
        [SerializeField] private float refreshInterval = 0.08f;
        [Tooltip("Segundos que tardan en encenderse/apagarse suavemente las luces del piso superior.")]
        [SerializeField] private float lightFadeDuration = 0.38f;
        [Tooltip("Duración de la micro-transición visual al cambiar de planta.")]
        [SerializeField] private float transitionFadeDuration = 0.32f;

        private sealed class FloorLight
        {
            public Light Light;
            public float BaseIntensity;
        }

        private sealed class FloorCache
        {
            public readonly List<Renderer> Renderers = new List<Renderer>();
            public readonly List<FloorLight> Lights = new List<FloorLight>();
            public float LightBlend;
            public bool TargetVisible;
            public bool Initialized;
        }

        private readonly List<Renderer> buffer = new List<Renderer>();
        private readonly List<Light> lightBuffer = new List<Light>();
        private readonly List<Collider> stairs = new List<Collider>();
        private static readonly Regex StairsName = new Regex(@"^Stairs\d+$");

        private static FloorVisibility active;

        private FloorCache[] floorCaches;
        private float dynamicTimer;
        private int currentFloor = -1;
        private int lastAppliedFloor = -1;
        private float lastAppliedY;
        private float stairsHoldLeft;

        // Micro-transición visual y aviso discreto de planta (sin bloquear al jugador).
        private float veilAlpha;
        private float veilTarget;
        private float bannerLeft;
        private string bannerText;
        private GUIStyle bannerStyle;
        private float bannerStyleScale = -1f;

        private const float UpMarginFromNextFloor = 1.15f;    // Sube a piso N en BaseY(N) - 1.15 (p. ej. 2.85 m)
        private const float DownMarginFromCurrentFloor = 1.75f; // Baja a piso N-1 en BaseY(N) - 1.75 (p. ej. 2.25 m)
        private const float StairsHoldSeconds = 0.35f;
        private const float MaxVeilAlpha = 0.28f;
        private const float BannerDuration = 1.35f;

        public Transform Player => player;
        public GameObject[] UpperFloors => upperFloors;
        public BriefcasePickup Briefcase => briefcase;

        /// <summary>Un objeto se ve si está en el piso del jugador o en uno inferior.</summary>
        public static bool IsVisible(float objectY, float playerY) => Floors.IndexOf(objectY) <= Floors.IndexOf(playerY);

        /// <summary>Altura efectiva de visibilidad en Play Mode (sincronizada con la histéresis de escaleras).</summary>
        public static float ActiveVisibleY(float fallbackY) =>
            active != null && active.lastAppliedFloor >= 0 ? active.lastAppliedY : fallbackY;

        private void OnEnable() => active = this;
        private void OnDisable() { if (active == this) active = null; }

        private void Start()
        {
            foreach (Collider c in FindObjectsByType<Collider>(FindObjectsInactive.Exclude))
                if (StairsName.IsMatch(c.gameObject.name)) stairs.Add(c);

            CacheUpperFloors();
            if (player != null)
            {
                currentFloor = Floors.IndexOf(player.position.y);
                lastAppliedFloor = currentFloor;
                lastAppliedY = player.position.y;
                ApplyImmediate(currentFloor, player.position.y);
            }
        }

        private void CacheUpperFloors()
        {
            floorCaches = new FloorCache[upperFloors.Length];
            for (int i = 0; i < upperFloors.Length; i++)
            {
                var cache = new FloorCache();
                floorCaches[i] = cache;
                if (upperFloors[i] == null) continue;
                upperFloors[i].GetComponentsInChildren(true, cache.Renderers);
                var rawLights = new List<Light>();
                upperFloors[i].GetComponentsInChildren(true, rawLights);
                foreach (Light l in rawLights)
                    if (l != null) cache.Lights.Add(new FloorLight { Light = l, BaseIntensity = l.intensity });
            }
        }

        /// <summary>El jugador está sobre (o dentro de) una rampa de escalera.</summary>
        private bool OnStairs(Vector3 position)
        {
            foreach (Collider c in stairs)
            {
                if (c == null) continue;
                Bounds b = c.bounds;
                b.Expand(new Vector3(0.3f, 2f, 0.3f));
                if (b.Contains(position)) return true;
            }
            return false;
        }

        private void LateUpdate()
        {
            if (player == null) return;
            float dt = Time.deltaTime;

            int effectiveFloor = ComputeRuntimeFloor(dt, out float effectiveY);
            lastAppliedY = effectiveY;
            if (effectiveFloor != lastAppliedFloor)
            {
                if (lastAppliedFloor >= 0 && upperFloors.Length > 0)
                    TriggerFloorTransition(effectiveFloor, effectiveFloor > lastAppliedFloor);
                lastAppliedFloor = effectiveFloor;
                ApplyDynamicEntities(effectiveY);
                dynamicTimer = refreshInterval;
            }
            else
            {
                dynamicTimer -= dt;
                if (dynamicTimer <= 0f)
                {
                    dynamicTimer = refreshInterval;
                    ApplyDynamicEntities(effectiveY);
                }
            }

            UpdateUpperFloorsSmooth(effectiveFloor, dt);
            UpdateTransitionEffects(Time.unscaledDeltaTime);
        }

        /// <summary>Calcula la planta visible con histéresis para eliminar parpadeos en la escalera.</summary>
        private int ComputeRuntimeFloor(float dt, out float effectiveY)
        {
            float y = player.position.y;
            int raw = Floors.IndexOf(y);

            if (currentFloor < 0 || Mathf.Abs(raw - currentFloor) > 1)
            {
                currentFloor = raw;
            }
            else if (raw > currentFloor)
            {
                if (y >= Floors.BaseY(currentFloor + 1) - UpMarginFromNextFloor)
                    currentFloor++;
            }
            else if (raw < currentFloor)
            {
                if (y <= Floors.BaseY(currentFloor) - DownMarginFromCurrentFloor)
                    currentFloor--;
            }
            else if (y >= Floors.BaseY(currentFloor + 1) - UpMarginFromNextFloor)
            {
                currentFloor++;
            }

            int shownFloor = currentFloor;
            effectiveY = Floors.BaseY(shownFloor);

            // Primera persona: al pisar una escalera se muestra también la planta superior con un margen breve.
            if (ViewMode.FirstPerson)
            {
                if (OnStairs(player.position)) stairsHoldLeft = StairsHoldSeconds;
                else if (stairsHoldLeft > 0f) stairsHoldLeft = Mathf.Max(0f, stairsHoldLeft - dt);

                if (stairsHoldLeft > 0f)
                {
                    shownFloor++;
                    effectiveY = Floors.BaseY(shownFloor);
                }
            }
            else
            {
                stairsHoldLeft = 0f;
            }

            return shownFloor;
        }

        private void UpdateUpperFloorsSmooth(int visibleFloor, float dt)
        {
            if (floorCaches == null || floorCaches.Length != upperFloors.Length) CacheUpperFloors();

            float step = lightFadeDuration > 0.001f ? dt / lightFadeDuration : 1f;
            for (int i = 0; i < upperFloors.Length; i++)
            {
                if (upperFloors[i] == null) continue;
                FloorCache cache = floorCaches[i];
                bool wantVisible = i + 1 <= visibleFloor;

                if (!cache.Initialized || cache.TargetVisible != wantVisible)
                {
                    cache.Initialized = true;
                    cache.TargetVisible = wantVisible;
                    for (int r = 0; r < cache.Renderers.Count; r++)
                        if (cache.Renderers[r] != null) cache.Renderers[r].enabled = wantVisible;
                }

                float beforeBlend = cache.LightBlend;
                float targetBlend = wantVisible ? 1f : 0f;
                cache.LightBlend = Mathf.MoveTowards(cache.LightBlend, targetBlend, step);
                bool lightsOn = cache.LightBlend > 0.005f;
                bool intensityChanging = !Mathf.Approximately(beforeBlend, cache.LightBlend) || (lightsOn && cache.LightBlend < 0.999f);
                for (int l = 0; l < cache.Lights.Count; l++)
                {
                    FloorLight fl = cache.Lights[l];
                    if (fl.Light == null) continue;
                    fl.Light.enabled = lightsOn;
                    // Solo escala la intensidad durante el fundido para no pisar luces animadas (FlickerLights).
                    if (lightsOn && intensityChanging) fl.Light.intensity = fl.BaseIntensity * cache.LightBlend;
                }
            }
        }

        private void TriggerFloorTransition(int newFloor, bool goingUp)
        {
            veilTarget = MaxVeilAlpha;
            string word = Loc.Pick("PISO", "FLOOR");
            bannerText = goingUp ? $"▲  {word} {newFloor + 1}" : $"▼  {word} {newFloor + 1}";
            bannerLeft = BannerDuration;
        }

        private void UpdateTransitionEffects(float dt)
        {
            if (veilTarget > 0f)
            {
                veilAlpha = Mathf.MoveTowards(veilAlpha, veilTarget, dt * 4.5f);
                if (veilAlpha >= veilTarget - 0.001f) veilTarget = 0f;
            }
            else if (veilAlpha > 0f)
            {
                float fadeSpeed = transitionFadeDuration > 0.01f ? MaxVeilAlpha / transitionFadeDuration : 2f;
                veilAlpha = Mathf.MoveTowards(veilAlpha, 0f, dt * fadeSpeed);
            }

            if (bannerLeft > 0f) bannerLeft = Mathf.Max(0f, bannerLeft - dt);
        }

        private void OnGUI()
        {
            if (GameInput.Blocked) return;

            if (veilAlpha > 0.002f)
                NeonHudGraphics.Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.01f, 0.008f, 0.03f, veilAlpha));

            if (bannerLeft > 0f && !string.IsNullOrEmpty(bannerText))
            {
                float s = NeonHudGraphics.Scale;
                if (bannerStyle == null || !Mathf.Approximately(s, bannerStyleScale))
                {
                    bannerStyleScale = s;
                    bannerStyle = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = Mathf.RoundToInt(22 * s),
                        fontStyle = FontStyle.Bold,
                        alignment = TextAnchor.MiddleCenter,
                    };
                    GameHUD.SetTextColor(bannerStyle, Color.white);
                }

                float t = 1f - bannerLeft / BannerDuration;
                float alpha = t < 0.15f ? t / 0.15f : (bannerLeft < 0.35f ? bannerLeft / 0.35f : 1f);
                float slide = t < 0.15f ? (1f - t / 0.15f) * 14f * s : 0f;
                float margin = 20f * s;
                float textW = bannerStyle.CalcSize(new GUIContent(bannerText)).x;
                float w = Mathf.Max(156f * s, textW + 36f * s);
                float h = 38f * s;
                // Arriba a la derecha, justo bajo el recuadro de ENEMIGOS: nunca pisa puntuación, combo ni objetivo.
                var rect = new Rect(Screen.width - margin - w + 6f * s, margin + 74f * s + slide, w, h);

                Color prev = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, alpha);
                NeonHudGraphics.Panel(rect, NeonHudGraphics.Cyan, s, stripes: false);
                GUI.Label(rect, bannerText, bannerStyle);
                GUI.color = prev;
            }
        }

        /// <summary>Aplica la visibilidad inmediatamente. Público para simularlo en el editor.</summary>
        public void Refresh()
        {
            if (player == null) return;
            float playerY = player.position.y;
            int playerFloor = Floors.IndexOf(playerY);
            // Solo en primera persona: desde la escalera ya se ve el piso de arriba. En cenital taparía al jugador.
            if (ViewMode.FirstPerson && OnStairs(player.position))
            {
                playerFloor++;
                playerY = Floors.BaseY(playerFloor);
            }
            currentFloor = playerFloor;
            lastAppliedFloor = playerFloor;
            ApplyImmediate(playerFloor, playerY);
        }

        private void ApplyImmediate(int playerFloor, float playerY)
        {
            for (int i = 0; i < upperFloors.Length; i++)
            {
                bool vis = i + 1 <= playerFloor;
                if (upperFloors[i] != null) SetVisible(upperFloors[i].transform, vis);
                if (floorCaches != null && i < floorCaches.Length && floorCaches[i] != null)
                {
                    floorCaches[i].Initialized = true;
                    floorCaches[i].TargetVisible = vis;
                    floorCaches[i].LightBlend = vis ? 1f : 0f;
                    foreach (FloorLight fl in floorCaches[i].Lights)
                        if (fl.Light != null) fl.Light.intensity = vis ? fl.BaseIntensity : 0f;
                }
            }
            ApplyDynamicEntities(playerY);
        }

        private void ApplyDynamicEntities(float playerY)
        {
            foreach (Enemy enemy in Enemy.All) SetVisible(enemy.transform, IsVisible(enemy.transform.position.y, playerY));
            foreach (WeaponItem item in WeaponItem.All)
                if (item.transform.parent == null) SetVisible(item.transform, IsVisible(item.transform.position.y, playerY));
            // Recogido, va a la espalda del jugador y siempre se ve.
            if (briefcase != null && !briefcase.IsCollected)
                SetVisible(briefcase.transform, IsVisible(briefcase.transform.position.y, playerY));

            BloodSpawner blood = BloodSpawner.Instance;
            if (blood != null)
                foreach (Transform splat in blood.transform)
                    SetVisible(splat, IsVisible(splat.position.y, playerY));
        }

        private void SetVisible(Transform root, bool visible)
        {
            bool hasModel = root.GetComponentInChildren<Animator>(true) != null;
            root.GetComponentsInChildren(true, buffer);
            foreach (Renderer r in buffer)
            {
                if (hasModel && (r.gameObject.name == "Body" || r.gameObject.name == "Nose"))
                {
                    r.enabled = false;
                    continue;
                }
                r.enabled = visible;
            }
            // Las luces de un piso oculto (cables LED) tampoco deben teñir el piso de abajo a través de la losa.
            root.GetComponentsInChildren(true, lightBuffer);
            foreach (Light l in lightBuffer) l.enabled = visible;
        }
    }
}
