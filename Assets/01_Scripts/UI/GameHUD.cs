using System.Collections.Generic;
using Overdrive.Combat;
using Overdrive.Core;
using Overdrive.Enemies;
using Overdrive.Level;
using Overdrive.Player;
using Overdrive.Scoring;
using Overdrive.Weapons;
using UnityEngine;

namespace Overdrive.UI
{
    /// <summary>HUD con IMGUI: arma y munición, enemigos restantes y mensajes de muerte o victoria.</summary>
    public class GameHUD : MonoBehaviour
    {
        [SerializeField] private PlayerWeapons weapons;
        [SerializeField] private LevelManager level;
        [SerializeField] private TimeRewinder rewinder;
        [SerializeField] private ScoreKeeper score;
        [SerializeField] private Font hudFont;
        [SerializeField] private string objectiveHint;
        private GUIStyle controlsStyle;
        private GUIStyle finishPromptStyle;
        private GUIStyle finishPromptSubStyle;
        private GUIStyle microLabelLeft;
        private GUIStyle microLabelRight;
        private GUIStyle microLabelCenter;
        private GUIStyle comboRankStyle;
        private GUIStyle comboTierStyle;
        private GUIStyle enemyCountBigStyle;
        private PlayerFinisher finisher;

        // Animaciones reactivas del HUD (combo, puntos rodando, daño recibido).
        private float displayedPoints;
        private int lastPoints;
        private float scorePunch;
        private int lastCombo;
        private float comboPunch;
        private float lastHealth = -1f;
        private float damageFlash;

        private GUIStyle cornerLeft;
        private GUIStyle cornerRight;
        private GUIStyle center;
        private GUIStyle sub;
        private GUIStyle sneak;
        private GUIStyle suspicious;
        private GUIStyle alerted;
        private GUIStyle scoreStyle;
        private GUIStyle comboStyle;
        private GUIStyle popupStyle;
        private GUIStyle popupLabelStyle;
        private GUIStyle summaryTitle;
        private GUIStyle summaryLabel;
        private GUIStyle summaryValue;
        private GUIStyle summaryTotalLabel;
        private GUIStyle summaryTotalValue;
        private GUIStyle summaryCaption;
        private GUIStyle summaryTipStyle;
        private GUIStyle summaryRecordNew;
        private GUIStyle gradeStyle;
        private float scale = -1f;
        private PlayerController controller;

        public PlayerWeapons Weapons => weapons;
        public LevelManager Level => level;
        public TimeRewinder Rewinder => rewinder;
        public ScoreKeeper Score => score;

        private void OnGUI()
        {
            if (level == null || GameInput.Blocked) return; // en pausa manda el menú
            EnsureStyles();
            UpdateHudAnimations();

            float margin = 20f * scale;

            DrawWeaponPanel(margin);
            DrawEnemiesPanel(margin);

            if (controller == null && weapons != null) controller = weapons.GetComponent<PlayerController>();

            DrawAwarenessMarks();
            DrawFinishPrompts();

            DrawHealthBar(margin);
            if (controller != null && controller.IsSneaking) DrawSneakBadge(margin);
            NeonHudGraphics.Controls(scale, controlsStyle, false);

            DrawScore(margin);
            if (level.Progress.State == LevelState.Complete && score != null && score.Summary != null)
            {
                DrawSummary(score.Summary);
                return;
            }

            string message = HudText.CenterMessage(level.Progress.State);
            string hint = HudText.SubMessage(level.Progress.State, !level.Progress.HasObjective);
            if (level.Progress.State == LevelState.Playing && !string.IsNullOrEmpty(objectiveHint))
                hint = level.Briefcase != null && level.Progress.HasObjective
                    ? Loc.Pick("DESPEJA LA ZONA Y ALCANZA LA SALIDA", "CLEAR THE AREA AND REACH THE EXIT")
                    : Loc.Translate(objectiveHint);
            if (level.Progress.State == LevelState.Failed) hint = HudText.RestartHintText;
            float middle = Screen.height * 0.5f;
            if (message != null)
                DrawShadowed(new Rect(24f * scale, middle - 70f * scale, Screen.width - 48f * scale, 90f * scale), message, center);
            if (hint != null)
            {
                // Sin mensaje central, va arriba debajo de la zona de puntuación/combo con margen holgado.
                bool hasCombo = score != null && score.State.Combo >= 2;
                float y = message != null ? middle + 16f * scale : margin + (hasCombo ? 176f : 92f) * scale;
                DrawShadowed(new Rect(24f * scale, y, Screen.width - 48f * scale, 64f * scale), hint, sub);
            }
        }

        private void UpdateHudAnimations()
        {
            if (Event.current.type != EventType.Repaint) return;
            float dt = Time.unscaledDeltaTime;

            if (score != null)
            {
                ScoreState s = score.State;
                if (s.Points > lastPoints)
                {
                    scorePunch = 1f;
                    lastPoints = s.Points;
                }
                else if (s.Points < lastPoints)
                {
                    // Rebobinado: baja al instante.
                    lastPoints = s.Points;
                    displayedPoints = s.Points;
                }
                displayedPoints = Mathf.MoveTowards(displayedPoints, s.Points, Mathf.Max(900f, (s.Points - displayedPoints) * 8f) * dt);

                if (s.Combo > lastCombo && s.Combo >= 2) comboPunch = 1f;
                lastCombo = s.Combo;
            }

            scorePunch = Mathf.MoveTowards(scorePunch, 0f, dt * 4.5f);
            comboPunch = Mathf.MoveTowards(comboPunch, 0f, dt * 3.8f);

            PlayerLife life = level.Player;
            if (life != null)
            {
                if (lastHealth >= 0f && life.CurrentHealth < lastHealth - 0.1f) damageFlash = 1f;
                lastHealth = life.CurrentHealth;
            }
            damageFlash = Mathf.MoveTowards(damageFlash, 0f, dt * 3.2f);
        }

        private void DrawWeaponPanel(float margin)
        {
            WeaponItem current = weapons != null ? weapons.Current : null;
            WeaponDefinition def = current != null ? current.Definition : null;
            bool isGun = def != null && !def.IsMelee;
            int ammo = current != null ? current.State.Ammo : 0;
            int capacity = current != null ? current.Capacity : 0;
            bool empty = isGun && ammo <= 0;
            bool lowAmmo = isGun && capacity > 0 && (float)ammo / capacity <= 0.25f;
            bool carrying = level.Briefcase != null && level.Briefcase.IsCollected;

            float w = 384f * scale;
            float h = (isGun ? 84f : 68f) * scale + (carrying ? 30f * scale : 0f);
            Color accent = empty || lowAmmo ? NeonHudGraphics.Pink : NeonHudGraphics.Cyan;
            var rect = new Rect(margin - 6f * scale, margin - 4f * scale, w, h);
            NeonHudGraphics.Panel(rect, accent, scale);

            DrawShadowed(new Rect(rect.x + 14f * scale, rect.y + 7f * scale, w - 82f * scale, 20f * scale),
                isGun ? Loc.Pick("ARMA DE FUEGO", "FIREARM")
                : (def != null ? Loc.Pick("CUERPO A CUERPO", "MELEE") : Loc.Pick("DESARMADO", "UNARMED")), microLabelLeft);

            string weaponText = HudText.Weapon(def, ammo, capacity);
            SetTextColor(cornerLeft, empty ? NeonHudGraphics.Pink : Color.white);
            DrawShadowed(new Rect(rect.x + 14f * scale, rect.y + 24f * scale, w - 24f * scale, 36f * scale), weaponText, cornerLeft);

            if (isGun && capacity > 0)
            {
                float ammoFrac = Mathf.Clamp01((float)ammo / capacity);
                int segs = Mathf.Clamp(capacity, 6, 18);
                NeonHudGraphics.Meter(new Rect(rect.x + 14f * scale, rect.y + 62f * scale, w - 34f * scale, 10f * scale), ammoFrac, accent, segs);
            }

            if (carrying)
            {
                float by = rect.yMax - 28f * scale;
                NeonHudGraphics.Fill(new Rect(rect.x + 10f * scale, by, w - 20f * scale, 22f * scale), new Color(NeonHudGraphics.Gold.r, NeonHudGraphics.Gold.g, NeonHudGraphics.Gold.b, 0.16f));
                SetTextColor(microLabelLeft, NeonHudGraphics.Gold);
                DrawShadowed(new Rect(rect.x + 16f * scale, by + 2f * scale, w - 32f * scale, 20f * scale),
                    Loc.Pick("◆  MALETÍN ASEGURADO", "◆  BRIEFCASE SECURED"), microLabelLeft);
                SetTextColor(microLabelLeft, new Color(NeonHudGraphics.Cyan.r, NeonHudGraphics.Cyan.g, NeonHudGraphics.Cyan.b, 0.85f));
            }
        }

        private void DrawEnemiesPanel(float margin)
        {
            int remaining = level.Progress.Remaining;
            bool exitOpen = level.Progress.State == LevelState.ExitOpen;
            float w = 282f * scale;
            float h = 68f * scale;
            var rect = new Rect(Screen.width - margin - w + 6f * scale, margin - 4f * scale, w, h);

            Color accent = exitOpen ? NeonHudGraphics.Cyan : NeonHudGraphics.Pink;
            if (exitOpen)
            {
                float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 6f);
                NeonHudGraphics.Glow(rect, NeonHudGraphics.Cyan, scale, pulse);
            }
            NeonHudGraphics.Panel(rect, accent, scale);

            SetTextColor(microLabelRight, exitOpen ? NeonHudGraphics.Cyan : new Color(NeonHudGraphics.Pink.r, NeonHudGraphics.Pink.g, NeonHudGraphics.Pink.b, 0.9f));
            DrawShadowed(new Rect(rect.x + 14f * scale, rect.y + 7f * scale, w - 78f * scale, 20f * scale),
                exitOpen ? Loc.Pick("ZONA DESPEJADA", "AREA CLEAR") : Loc.Pick("ENEMIGOS", "ENEMIES"), microLabelRight);

            string val = exitOpen ? Loc.Pick("VE A LA SALIDA", "HEAD TO EXIT") : remaining.ToString();
            SetTextColor(enemyCountBigStyle, exitOpen ? NeonHudGraphics.Cyan : Color.white);
            DrawShadowed(new Rect(rect.x + 14f * scale, rect.y + 24f * scale, w - 30f * scale, 36f * scale),
                val, exitOpen ? cornerRight : enemyCountBigStyle);
        }

        private void DrawSneakBadge(float margin)
        {
            float w = 138f * scale;
            float h = 38f * scale;
            var rect = new Rect(margin + 332f * scale, Screen.height - 116f * scale, w, h);
            NeonHudGraphics.Panel(rect, NeonHudGraphics.Cyan, scale, stripes: false);
            DrawShadowed(new Rect(rect.x + 8f * scale, rect.y + 4f * scale, w - 16f * scale, h - 8f * scale),
                Loc.Pick("SIGILO", "STEALTH"), sneak);
        }

        private static Texture2D white;

        /// <summary>Barra segmentada de vida del jugador, abajo a la izquierda, con destello al recibir daño.</summary>
        private void DrawHealthBar(float margin)
        {
            PlayerLife life = level.Player;
            if (life == null) return;
            if (white == null) white = Texture2D.whiteTexture;
            float fraction = life.MaxHealth > 0f ? Mathf.Clamp01(life.CurrentHealth / life.MaxHealth) : 0f;
            float w = 300f * scale, h = 15f * scale;
            float x = margin, y = Screen.height - 106f * scale;
            Color baseAccent = fraction <= .25f ? NeonHudGraphics.Pink : NeonHudGraphics.Cyan;
            Color accent = Color.Lerp(baseAccent, NeonHudGraphics.Pink, damageFlash);
            var panelRect = new Rect(x - 6f * scale, y - 38f * scale, w + 24f * scale, 66f * scale);
            if (damageFlash > 0.05f) NeonHudGraphics.Glow(panelRect, NeonHudGraphics.Pink, scale, damageFlash);
            NeonHudGraphics.Panel(panelRect, accent, scale);

            SetTextColor(cornerLeft, Color.Lerp(Color.white, NeonHudGraphics.Pink, damageFlash * 0.7f));
            DrawShadowed(new Rect(x + 8f * scale, y - 34f * scale, w - 40f * scale, 32f * scale), HudText.Health(life.CurrentHealth), cornerLeft);
            NeonHudGraphics.Meter(new Rect(x + 8f * scale, y + 3f * scale, w - 4f * scale, h), fraction, accent);
        }

        /// <summary>Dibuja "?" o "!" sobre la cabeza de cada enemigo visible que sospecha o te ha detectado.</summary>
        private void DrawAwarenessMarks()
        {
            Camera cam = Camera.main;
            if (cam == null || weapons == null) return;
            float playerY = FloorVisibility.ActiveVisibleY(weapons.transform.position.y);
            float size = 60f * scale;

            foreach (Enemy enemy in Enemy.All)
            {
                if (!FloorVisibility.IsVisible(enemy.transform.position.y, playerY)) continue;
                var ai = enemy.GetComponent<EnemyAI>();
                if (ai == null) continue;
                Awareness awareness = ai.Awareness;
                string mark = HudText.AwarenessMark(awareness);
                if (mark == null) continue;

                Vector3 screen = cam.WorldToScreenPoint(enemy.transform.position + Vector3.up * 2.4f);
                if (screen.z <= 0f) continue;
                var rect = new Rect(screen.x - size * 0.5f, Screen.height - screen.y - size * 0.5f, size, size);
                DrawShadowed(rect, mark, awareness == Awareness.Alerted ? alerted : suspicious);
            }
        }

        /// <summary>
        /// Muestra un aviso visible "[ESPACIO] REMATAR" sobre enemigos derribados cercanos para que el jugador
        /// sepa que puede acercarse y ejecutarlos en el suelo (funciona en cenital y en primera persona).
        /// </summary>
        private void DrawFinishPrompts()
        {
            Camera cam = Camera.main;
            if (cam == null || weapons == null) return;
            if (level.Player != null && level.Player.IsDead) return;
            if (finisher == null) finisher = weapons.GetComponent<PlayerFinisher>();
            if (finisher != null && finisher.IsFinishing) return;

            float finishRadius = finisher != null ? finisher.Radius : 1.6f;
            const float noticeRadius = 6.5f;
            Vector3 playerPos = weapons.transform.position;
            float visibleY = FloorVisibility.ActiveVisibleY(playerPos.y);
            bool drewOnScreenReady = false;
            bool anyInRange = false;

            foreach (Enemy enemy in Enemy.All)
            {
                if (enemy == null || !enemy.isActiveAndEnabled || enemy.Posture != Combat.Posture.Down) continue;
                if (!FloorVisibility.IsVisible(enemy.transform.position.y, visibleY)) continue;
                if (!Combat.MeleeTargeting.SameLevel(playerPos, enemy.transform.position)) continue;

                float dist = Combat.MeleeTargeting.FlatDistance(playerPos, enemy.transform.position);
                if (dist > noticeRadius) continue;

                bool inRange = dist <= finishRadius;
                if (inRange) anyInRange = true;

                Vector3 worldPos = enemy.transform.position + Vector3.up * (ViewMode.FirstPerson ? 0.9f : 1.15f);
                Vector3 screen = cam.WorldToScreenPoint(worldPos);
                bool onScreen = screen.z > 0f && screen.x > 40f && screen.x < Screen.width - 40f && screen.y > 40f && screen.y < Screen.height - 40f;
                if (!onScreen) continue;

                if (inRange) drewOnScreenReady = true;
                float pulse = inRange ? (0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 9f)) : 0.72f;
                float w = (inRange ? 236f : 196f) * scale;
                float h = (inRange ? 38f : 32f) * scale;
                float sx = Mathf.Clamp(screen.x - w * 0.5f, 12f, Screen.width - w - 12f);
                float sy = Mathf.Clamp(Screen.height - screen.y - h - 10f * scale, 12f, Screen.height - h - 12f);
                DrawFinishBadge(new Rect(sx, sy, w, h), inRange, pulse);
            }

            // En primera persona el enemigo derribado puede quedar justo bajo los pies (fuera del encuadre):
            // si está al alcance real, se muestra el aviso centrado en la zona inferior.
            if (anyInRange && !drewOnScreenReady)
            {
                float w = 260f * scale;
                float h = 42f * scale;
                float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 9f);
                var rect = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.66f, w, h);
                DrawFinishBadge(rect, true, pulse);
            }
        }

        private void DrawFinishBadge(Rect rect, bool inRange, float alpha)
        {
            Color accent = inRange ? NeonHudGraphics.Pink : NeonHudGraphics.Cyan;
            FillRect(rect, WithAlpha(NeonHudGraphics.Ink, 0.92f * alpha));
            DrawBorder(rect, (inRange ? 2.5f : 1.5f) * scale, WithAlpha(accent, alpha));
            string text = inRange
                ? Loc.Pick("[ESPACIO] REMATAR", "[SPACE] FINISH")
                : Loc.Pick("ESPACIO · REMATAR", "SPACE · FINISH");
            DrawShadowed(rect, text, inRange ? finishPromptStyle : finishPromptSubStyle, alpha);
        }

        /// <summary>Puntos animados arriba en el centro, tarjeta de combo estilizada por niveles y "+puntos" flotantes.</summary>
        private void DrawScore(float margin)
        {
            if (score == null) return;
            ScoreState s = score.State;
            Matrix4x4 baseMatrix = GUI.matrix;

            // --- Cápsula de puntuación con contador animado ---
            float scoreW = 286f * scale;
            float scoreH = 66f * scale;
            var scoreBox = new Rect((Screen.width - scoreW) * 0.5f, margin - 4f * scale, scoreW, scoreH);
            Color scoreAccent = s.Combo >= 2 ? ComboColorFor(s.Combo) : NeonHudGraphics.Cyan;
            NeonHudGraphics.Panel(scoreBox, scoreAccent, scale);
            DrawShadowed(new Rect(scoreBox.x, scoreBox.y + 6f * scale, scoreBox.width, 18f * scale),
                Loc.Pick("PUNTUACIÓN", "SCORE"), microLabelCenter);

            float sScale = 1f + scorePunch * 0.16f;
            var scoreTextRect = new Rect(scoreBox.x, scoreBox.y + 20f * scale, scoreBox.width, 44f * scale);
            if (scorePunch > 0.01f) GUIUtility.ScaleAroundPivot(new Vector2(sScale, sScale), scoreTextRect.center);
            DrawShadowed(scoreTextRect, HudText.Points(Mathf.RoundToInt(displayedPoints)), scoreStyle);
            GUI.matrix = baseMatrix;

            // --- Tarjeta de combo activa (x2+ con rango, inclinación arcade y barra segmentada) ---
            string combo = HudText.Combo(s.Combo, s.Multiplier);
            if (combo != null)
            {
                Color tierColor = ComboColorFor(s.Combo);
                string tierTag = ComboTierFor(s.Combo);
                float ratio = Mathf.Clamp01(s.ComboTimeLeft / ScoreRules.ComboWindow);
                bool urgent = s.ComboTimeLeft <= 2f;
                float urgencyPulse = urgent ? (0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 16f)) : 1f;

                float cw = 264f * scale;
                float ch = 68f * scale;
                var comboRect = new Rect((Screen.width - cw) * 0.5f, scoreBox.yMax + 10f * scale, cw, ch);

                float punchScale = 1f + comboPunch * 0.28f;
                float tilt = Mathf.Sin(Time.unscaledTime * 3.2f) * 2.2f + comboPunch * 4.5f;
                GUIUtility.RotateAroundPivot(tilt, comboRect.center);
                GUIUtility.ScaleAroundPivot(new Vector2(punchScale, punchScale), comboRect.center);

                NeonHudGraphics.Glow(comboRect, tierColor, scale, (0.75f + comboPunch * 0.5f) * urgencyPulse);
                NeonHudGraphics.Panel(comboRect, tierColor, scale);

                // Multiplicador grande a la izquierda + etiqueta de rango a la derecha.
                SetTextColor(comboRankStyle, tierColor);
                DrawShadowed(new Rect(comboRect.x + 12f * scale, comboRect.y + 4f * scale, 108f * scale, 42f * scale),
                    $"x{s.Multiplier}", comboRankStyle);
                SetTextColor(comboStyle, Color.white);
                DrawShadowed(new Rect(comboRect.x + 114f * scale, comboRect.y + 6f * scale, cw - 126f * scale, 26f * scale),
                    "COMBO", comboStyle);
                SetTextColor(comboTierStyle, tierColor);
                DrawShadowed(new Rect(comboRect.x + 114f * scale, comboRect.y + 28f * scale, cw - 126f * scale, 20f * scale),
                    tierTag, comboTierStyle);

                // Barra de tiempo segmentada neón.
                Color barColor = urgent ? Color.Lerp(tierColor, Color.white, urgencyPulse * 0.5f) : tierColor;
                NeonHudGraphics.Meter(new Rect(comboRect.x + 12f * scale, comboRect.yMax - 14f * scale, cw - 24f * scale, 8f * scale),
                    ratio, barColor, 14);

                GUI.matrix = baseMatrix;
            }

            // --- Popups flotantes de bajas con entrada elástica y etiqueta neón ---
            Camera cam = Camera.main;
            if (cam == null) return;
            float playerY = FloorVisibility.ActiveVisibleY(weapons != null ? weapons.transform.position.y : 0f);
            foreach (ScoreKeeper.Popup popup in score.Popups)
            {
                if (!FloorVisibility.IsVisible(popup.Position.y, playerY)) continue;
                float t = Mathf.Clamp01(popup.Age / score.PopupDuration);
                Vector3 screen = cam.WorldToScreenPoint(popup.Position + Vector3.up * (2f + Ease01(t) * 1.45f));
                if (screen.z <= 0f) continue;

                float alpha = t > 0.65f ? 1f - (t - 0.65f) / 0.35f : 1f;
                float popScale = t < 0.14f ? Mathf.Lerp(0.6f, 1.24f, t / 0.14f)
                    : t < 0.28f ? Mathf.Lerp(1.24f, 1f, (t - 0.14f) / 0.14f) : 1f;

                var rect = new Rect(screen.x - 150f * scale, Screen.height - screen.y - 24f * scale, 300f * scale, 40f * scale);
                GUIUtility.ScaleAroundPivot(new Vector2(popScale, popScale), rect.center);

                Color ptsColor = popup.Gain.Multiplier >= 3 ? ComboColorFor(popup.Gain.Multiplier) : NeonHudGraphics.Gold;
                SetTextColor(popupStyle, ptsColor);
                DrawShadowed(rect, HudText.Gain(popup.Gain.Points, popup.Gain.Multiplier), popupStyle, alpha);

                string label = HudText.PopupLabel(popup.Cause, popup.Gain.Stealth);
                if (label != null)
                {
                    float pillW = Mathf.Clamp((label.Length * 13f + 26f) * scale, 110f * scale, 260f * scale);
                    var pill = new Rect(screen.x - pillW * 0.5f, rect.y + 34f * scale, pillW, 24f * scale);
                    FillRect(pill, WithAlpha(NeonHudGraphics.Ink, 0.85f * alpha));
                    DrawBorder(pill, 1.5f * scale, WithAlpha(NeonHudGraphics.Pink, alpha));
                    DrawShadowed(pill, label, popupLabelStyle, alpha);
                }
                GUI.matrix = baseMatrix;
            }
        }

        private static Color ComboColorFor(int combo)
        {
            if (combo >= 8) return Color.Lerp(NeonHudGraphics.Pink, NeonHudGraphics.Gold, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 10f));
            if (combo >= 5) return NeonHudGraphics.Gold;
            if (combo >= 3) return NeonHudGraphics.Pink;
            return NeonHudGraphics.Cyan;
        }

        private static string ComboTierFor(int combo)
        {
            if (combo >= 8) return "OVERDRIVE";
            if (combo >= 5) return "BRUTAL";
            if (combo >= 3) return Loc.Pick("IMPARABLE", "UNSTOPPABLE");
            return Loc.Pick("RACHA", "STREAK");
        }

        // ---------- Pantalla final ----------

        // Mismos tonos que los paneles del menú principal.
        private static readonly Color PanelFill = new Color32(0x08, 0x09, 0x0D, 0xC8);
        private static readonly Color PanelBorder = new Color32(35, 216, 239, 255);
        private static readonly Color Pink = new Color(1f, 0.3f, 0.85f);

        /// <summary>Momento en que apareció la pantalla final, para animar su entrada.</summary>
        private float summaryStart = -1f;

        /// <summary>
        /// Pantalla final con el estilo del menú: panel oscuro con borde y neón, filas que entran una a una,
        /// total que cuenta hacia arriba, nota en un recuadro que aparece de golpe y el récord.
        /// </summary>
        private void DrawSummary(ScoreSummary summary)
        {
            if (summaryStart < 0f) summaryStart = Time.unscaledTime;
            float t = Time.unscaledTime - summaryStart;
            float s = scale;
            Matrix4x4 baseMatrix = GUI.matrix;

            var lines = new List<(string label, string value)> { (Loc.Pick("COMBATE", "COMBAT"), HudText.Points(summary.CombatPoints)) };
            foreach (ScoreSummary.Line bonus in summary.Bonuses)
            {
                string label;
                if (bonus.Label == ScoreSummary.LabelTime)
                    label = $"{Loc.Pick("TIEMPO", "TIME")} {HudText.Time(summary.Seconds)}";
                else if (bonus.Label == ScoreSummary.LabelVariety)
                    label = Loc.Pick("VARIEDAD", "VARIETY");
                else if (bonus.Label.StartsWith(ScoreSummary.LabelCombo))
                    label = bonus.Label.Replace(ScoreSummary.LabelCombo, Loc.Pick("MEJOR COMBO", "BEST COMBO")).ToUpperInvariant();
                else
                    label = bonus.Label.ToUpperInvariant();
                lines.Add((label, "+" + HudText.Points(bonus.Points)));
            }

            // --- Medidas ---
            bool showTip = score != null && !string.IsNullOrEmpty(score.NextGradeTip);
            float pad = 50f * s, rowH = 46f * s, gap = 6f * s, totalH = 62f * s, gradeSize = 230f * s;
            float rowsH = lines.Count * (rowH + gap) + 10f * s + totalH;
            float contentH = Mathf.Max(rowsH, gradeSize + 80f * s) + (showTip ? 54f * s : 0f);
            float panelW = Mathf.Min(960f * s, Screen.width - 20f);
            float panelH = 130f * s + contentH + 110f * s;
            float enter = Ease01(t / 0.35f);
            var panel = new Rect((Screen.width - panelW) * 0.5f, (Screen.height - panelH) * 0.5f + (1f - enter) * 40f * s, panelW, panelH);

            // --- Fondo y panel ---
            FillRect(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.55f * enter));
            FillRect(panel, WithAlpha(PanelFill, PanelFill.a * enter));
            DrawBorder(panel, 2f * s, WithAlpha(PanelBorder, enter));
            FillRect(new Rect(panel.x, panel.y, panel.width, 4f * s), WithAlpha(Pink, enter));
            DrawStripes(new Rect(panel.xMax - 190f * s, panel.y + 30f * s, 150f * s, 56f * s), enter, s);

            // --- Título ---
            DrawShadowed(new Rect(panel.x + pad, panel.y + 26f * s, panel.width - pad * 2f, 70f * s),
                Loc.Pick(HudText.Complete, "Level Complete").ToUpperInvariant(), summaryTitle, enter);
            FillRect(new Rect(panel.x + pad, panel.y + 108f * s, panel.width - pad * 2f, 1f * s), WithAlpha(PanelBorder, 0.5f * enter));

            // --- Filas ---
            float top = panel.y + 130f * s;
            float rowsW = panel.width - pad * 2f - gradeSize - 40f * s;
            float y = top;
            for (int i = 0; i < lines.Count; i++)
            {
                float a = Ease01((t - 0.35f - i * 0.12f) / 0.25f);
                if (a > 0f)
                {
                    var row = new Rect(panel.x + pad - (1f - a) * 30f * s, y, rowsW, rowH);
                    FillRect(row, new Color(1f, 1f, 1f, 0.05f * a));
                    FillRect(new Rect(row.x, row.y, 4f * s, row.height), new Color(1f, 1f, 1f, 0.6f * a));
                    var inner = new Rect(row.x + 20f * s, row.y, row.width - 36f * s, row.height);
                    DrawShadowed(inner, lines[i].label, summaryLabel, a);
                    DrawShadowed(inner, lines[i].value, summaryValue, a);
                }
                y += rowH + gap;
            }

            // --- Total: cuenta hacia arriba ---
            y += 10f * s;
            float totalAt = 0.35f + lines.Count * 0.12f;
            float ta = Ease01((t - totalAt) / 0.25f);
            if (ta > 0f)
            {
                var totalRect = new Rect(panel.x + pad, y, rowsW, totalH);
                FillRect(totalRect, new Color(1f, 1f, 1f, 0.1f * ta));
                DrawBorder(totalRect, 2f * s, new Color(1f, 1f, 1f, 0.9f * ta));
                float count = Ease01((t - totalAt) / 0.9f);
                var inner = new Rect(totalRect.x + 20f * s, totalRect.y, totalRect.width - 36f * s, totalRect.height);
                DrawShadowed(inner, "TOTAL", summaryTotalLabel, ta);
                DrawShadowed(inner, HudText.Points(Mathf.RoundToInt(summary.Total * count)), summaryTotalValue, ta);
            }

            // --- Nota: aparece de golpe cuando termina de contar el total ---
            float gradeAt = totalAt + 0.9f;
            float ga = Ease01((t - gradeAt) / 0.25f);
            var box = new Rect(panel.xMax - pad - gradeSize, top, gradeSize, gradeSize);
            if (ga > 0f)
            {
                for (int g = 1; g <= 4; g++)
                {
                    float grow = g * 7f * s;
                    FillRect(new Rect(box.x - grow, box.y - grow, box.width + grow * 2f, box.height + grow * 2f), WithAlpha(Pink, 0.06f * ga));
                }
                FillRect(box, WithAlpha(PanelFill, ga));
                DrawBorder(box, 3f * s, WithAlpha(Pink, ga));
                DrawShadowed(new Rect(box.x, box.y + 14f * s, box.width, 30f * s), Loc.Pick("NOTA", "RANK"), summaryCaption, ga);

                float stamp = Mathf.Lerp(1.8f, 1f, ga);
                GUIUtility.ScaleAroundPivot(new Vector2(stamp, stamp), box.center);
                DrawShadowed(new Rect(box.x, box.y + 20f * s, box.width, box.height - 20f * s), summary.Grade, gradeStyle, ga);
                GUI.matrix = baseMatrix;

                // Récord bajo la nota.
                float ra = Ease01((t - gradeAt - 0.2f) / 0.3f);
                var recordRect = new Rect(box.x - 40f * s, box.yMax + 16f * s, box.width + 80f * s, 40f * s);
                if (score.IsNewRecord)
                {
                    float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f);
                    DrawShadowed(recordRect, HudText.NewRecordText.ToUpperInvariant(), summaryRecordNew, ra * pulse);
                }
                else
                {
                    DrawShadowed(recordRect, HudText.Record(score.BestTotal).ToUpperInvariant(), summaryCaption, ra);
                }
            }

            // --- Qué faltó para subir de rango (si no se alcanzó S) ---
            float ha = Ease01((t - gradeAt - 0.4f) / 0.3f);
            if (showTip && ha > 0f)
            {
                var tipRect = new Rect(panel.x + pad, panel.yMax - 142f * s, panel.width - pad * 2f, 44f * s);
                FillRect(tipRect, new Color(NeonHudGraphics.Cyan.r, NeonHudGraphics.Cyan.g, NeonHudGraphics.Cyan.b, 0.10f * ha));
                DrawBorder(tipRect, 1f * s, WithAlpha(NeonHudGraphics.Cyan, 0.45f * ha));
                DrawShadowed(new Rect(tipRect.x + 12f * s, tipRect.y + 4f * s, tipRect.width - 24f * s, tipRect.height - 8f * s),
                    score.NextGradeTip, summaryTipStyle, ha);
            }

            // --- Instrucciones ---
            FillRect(new Rect(panel.x + pad, panel.yMax - 92f * s, panel.width - pad * 2f, 1f * s), WithAlpha(PanelBorder, 0.5f * enter));
            string hint = HudText.CompleteActionHint(level != null ? level.NextScene : null);
            DrawShadowed(new Rect(panel.x, panel.yMax - 80f * s, panel.width, 56f * s), hint, sub, ha);
        }

        /// <summary>Rayas inclinadas como las de los botones del menú.</summary>
        private static void DrawStripes(Rect area, float alpha, float s)
        {
            Matrix4x4 before = GUI.matrix;
            float w = 14f * s, step = 30f * s;
            for (int i = 0; i < 5; i++)
            {
                var stripe = new Rect(area.x + i * step, area.y, w, area.height);
                GUI.matrix = before;
                GUIUtility.RotateAroundPivot(20f, stripe.center);
                FillRect(stripe, new Color(1f, 1f, 1f, (0.12f + i * 0.06f) * alpha));
            }
            GUI.matrix = before;
        }

        private static void FillRect(Rect rect, Color color)
        {
            Color before = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = before;
        }

        private static void DrawBorder(Rect r, float w, Color color)
        {
            FillRect(new Rect(r.x, r.y, r.width, w), color);
            FillRect(new Rect(r.x, r.yMax - w, r.width, w), color);
            FillRect(new Rect(r.x, r.y, w, r.height), color);
            FillRect(new Rect(r.xMax - w, r.y, w, r.height), color);
        }

        private static Color WithAlpha(Color c, float a)
        {
            c.a = a;
            return c;
        }

        /// <summary>Curva de entrada suave (rápida al principio, frena al final), de 0 a 1.</summary>
        private static float Ease01(float x)
        {
            x = Mathf.Clamp01(x);
            return 1f - (1f - x) * (1f - x) * (1f - x);
        }

        private void EnsureStyles()
        {
            // Escala el texto según la altura de la pantalla (referencia 1080p).
            float newScale = NeonHudGraphics.Scale;
            if (cornerLeft != null && Mathf.Approximately(newScale, scale)) return;
            scale = newScale;

            controlsStyle = MakeStyle(18, TextAnchor.MiddleCenter, new Color(.84f, .92f, 1f, .92f));
            controlsStyle.font = GUI.skin.font;
            finishPromptStyle = MakeStyle(22, TextAnchor.MiddleCenter, Color.white);
            finishPromptSubStyle = MakeStyle(18, TextAnchor.MiddleCenter, new Color(0.82f, 0.96f, 1f));
            microLabelLeft = MakeStyle(14, TextAnchor.MiddleLeft, new Color(NeonHudGraphics.Cyan.r, NeonHudGraphics.Cyan.g, NeonHudGraphics.Cyan.b, 0.85f), FontStyle.BoldAndItalic);
            microLabelRight = MakeStyle(14, TextAnchor.MiddleRight, new Color(NeonHudGraphics.Pink.r, NeonHudGraphics.Pink.g, NeonHudGraphics.Pink.b, 0.9f), FontStyle.BoldAndItalic);
            microLabelCenter = MakeStyle(14, TextAnchor.MiddleCenter, new Color(NeonHudGraphics.Cyan.r, NeonHudGraphics.Cyan.g, NeonHudGraphics.Cyan.b, 0.85f), FontStyle.BoldAndItalic);
            cornerLeft = MakeStyle(27, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold);
            sneak = MakeStyle(20, TextAnchor.MiddleCenter, NeonHudGraphics.Cyan, FontStyle.BoldAndItalic);
            suspicious = MakeStyle(48, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.1f));
            alerted = MakeStyle(48, TextAnchor.MiddleCenter, new Color(1f, 0.15f, 0.2f));
            cornerRight = MakeStyle(23, TextAnchor.MiddleRight, NeonHudGraphics.Cyan, FontStyle.BoldAndItalic);
            enemyCountBigStyle = MakeStyle(34, TextAnchor.MiddleRight, Color.white, FontStyle.BoldAndItalic);
            center = MakeStyle(64, TextAnchor.MiddleCenter, Color.white);
            center.wordWrap = true;
            sub = MakeStyle(25, TextAnchor.UpperCenter, NeonHudGraphics.Cyan);
            sub.wordWrap = true;
            scoreStyle = MakeStyle(38, TextAnchor.MiddleCenter, Color.white, FontStyle.BoldAndItalic);
            comboRankStyle = MakeStyle(40, TextAnchor.MiddleCenter, NeonHudGraphics.Pink, FontStyle.BoldAndItalic);
            comboStyle = MakeStyle(20, TextAnchor.MiddleLeft, Color.white, FontStyle.BoldAndItalic);
            comboTierStyle = MakeStyle(15, TextAnchor.MiddleLeft, NeonHudGraphics.Gold, FontStyle.BoldAndItalic);
            popupStyle = MakeStyle(30, TextAnchor.MiddleCenter, NeonHudGraphics.Gold, FontStyle.BoldAndItalic);
            popupLabelStyle = MakeStyle(16, TextAnchor.MiddleCenter, Color.white, FontStyle.BoldAndItalic);
            summaryTitle = MakeStyle(54, TextAnchor.MiddleLeft, Color.white, FontStyle.BoldAndItalic);
            summaryLabel = MakeStyle(26, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.82f), FontStyle.BoldAndItalic);
            summaryValue = MakeStyle(28, TextAnchor.MiddleRight, new Color(1f, 0.95f, 0.3f));
            summaryTotalLabel = MakeStyle(34, TextAnchor.MiddleLeft, Color.white, FontStyle.BoldAndItalic);
            summaryTotalValue = MakeStyle(38, TextAnchor.MiddleRight, new Color(1f, 0.95f, 0.3f));
            summaryCaption = MakeStyle(22, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.7f), FontStyle.BoldAndItalic);
            summaryTipStyle = MakeStyle(18, TextAnchor.MiddleCenter, new Color(0.86f, 0.96f, 1f, 0.95f), FontStyle.Bold);
            summaryTipStyle.wordWrap = true;
            summaryRecordNew = MakeStyle(26, TextAnchor.MiddleCenter, Pink, FontStyle.BoldAndItalic);
            gradeStyle = MakeStyle(150, TextAnchor.MiddleCenter, Pink, FontStyle.BoldAndItalic);
        }

        private GUIStyle MakeStyle(int size, TextAnchor anchor, Color color, FontStyle fontStyle = FontStyle.Bold)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(size * scale),
                font = hudFont,
                fontStyle = fontStyle,
                alignment = anchor,
                wordWrap = false,
            };
            SetTextColor(style, color);
            return style;
        }

        /// <summary>
        /// Color del texto en todos los estados. La etiqueta por defecto de IMGUI tiene su propio color
        /// "hover": sin esto, el texto se vuelve blanco al pasar el ratón por encima.
        /// </summary>
        public static void SetTextColor(GUIStyle style, Color color)
        {
            style.normal.textColor = color;
            style.hover.textColor = color;
            style.active.textColor = color;
            style.focused.textColor = color;
        }

        private static void DrawShadowed(Rect rect, string text, GUIStyle style, float alpha = 1f)
        {
            Color color = style.normal.textColor;
            SetTextColor(style, new Color(0f, 0f, 0f, 0.85f * alpha));
            GUI.Label(new Rect(rect.x + 3f, rect.y + 3f, rect.width, rect.height), text, style);
            SetTextColor(style, new Color(color.r, color.g, color.b, color.a * alpha));
            GUI.Label(rect, text, style);
            SetTextColor(style, color);
        }
    }
}
