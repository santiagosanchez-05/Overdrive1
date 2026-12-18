using System.Collections.Generic;
using Overdrive.Core;
using Overdrive.Scoring;
using Overdrive.UI;
using UnityEngine;

namespace Overdrive.Driving
{
    /// <summary>Textos del HUD de la persecución (lógica pura, comprobable en el editor).</summary>
    public static class ChaseText
    {
        public const string Controls = "· A/D girar · Ratón apuntar · Clic izquierdo disparar";
        public const string Won = "Llegaste al refugio";
        public const string WonHint = "ESPACIO / ENTER · Ver el final";
        public const string Lost = "El coche ha quedado destrozado";
        public const string LostHint = "Presiona R o ESPACIO para reiniciar";

        public static string WonText => Loc.Pick(Won, "Safe House Reached");
        public static string WonHintText => Loc.Pick(WonHint, "SPACE / ENTER · Watch Ending");
        public static string LostText => Loc.Pick(Lost, "Vehicle Destroyed");
        public static string LostHintText => Loc.Pick(LostHint, "Press R or SPACE to restart");

        public static string Wave(int started, int total) => started < 0
            ? Loc.Pick("Oleada -", "Wave -")
            : Loc.Pick($"Oleada {started + 1}/{total}", $"Wave {started + 1}/{total}");
        public static string Kills(int kills) => Loc.Pick($"Dealers fuera: {kills}", $"Trucks wrecked: {kills}");
        public static string Health(float health01) => Loc.Pick(
            $"Coche {Mathf.CeilToInt(Mathf.Clamp01(health01) * 100f)}%",
            $"Car {Mathf.CeilToInt(Mathf.Clamp01(health01) * 100f)}%");
        public static string Distance(float meters) => Loc.Pick(
            $"Piso franco: {Mathf.Max(0, Mathf.CeilToInt(meters))} m",
            $"Safe house: {Mathf.Max(0, Mathf.CeilToInt(meters))} m");
    }

    /// <summary>HUD de la persecución: estado del coche, oleada, bajas, distancia a la meta y resumen neón.</summary>
    public class ChaseHUD : MonoBehaviour
    {
        [SerializeField] private ChaseLevel level;
        [SerializeField] private Font hudFont;
        private GUIStyle controlsStyle;
        private float previousScale = -1f;
        private GUIStyle label, big, sub, tipStyle;
        private GUIStyle sumTitle, sumLabel, sumValue, sumTotalLabel, sumTotalValue, sumCaption, sumRecordNew, sumGrade;
        private Texture2D white;
        private float summaryStart = -1f;

        private static readonly Color PanelFill = new Color32(0x08, 0x09, 0x0D, 0xD4);

        private void Update()
        {
            // Mientras se conduce, la mira del HUD sustituye al cursor (en pausa o al acabar vuelve el normal).
            Cursor.visible = level == null || GameInput.Blocked || level.State != ChaseState.Driving;
        }

        private void OnDisable() => Cursor.visible = true;

        private void OnGUI()
        {
            if (level == null || level.Player == null || GameInput.Blocked) return;
            Ensure();
            float s = NeonHudGraphics.Scale;
            Car car = level.Player;

            // Barra del coche.
            var bar = new Rect(30f * s, 30f * s, 360f * s, 22f * s);
            NeonHudGraphics.Panel(new Rect(20f * s, 20f * s, 410f * s, 175f * s), NeonHudGraphics.Cyan, s);
            NeonHudGraphics.Meter(bar, car.Health01, car.Health01 < .25f ? NeonHudGraphics.Pink : NeonHudGraphics.Cyan);
            GUI.Label(new Rect(bar.x, bar.yMax + 4f * s, 500f * s, 34f * s), ChaseText.Health(car.Health01), label);
            GUI.Label(new Rect(bar.x, bar.yMax + 38f * s, 500f * s, 34f * s), ChaseText.Wave(level.WaveStarted, level.Waves.Length), label);
            GUI.Label(new Rect(bar.x, bar.yMax + 72f * s, 500f * s, 34f * s), ChaseText.Kills(level.Kills), label);

            // Progreso hasta el piso franco.
            var road = new Rect(Screen.width - 420f * s, 30f * s, 390f * s, 14f * s);
            NeonHudGraphics.Panel(new Rect(road.x - 12f * s, road.y - 10f * s, road.width + 24f * s, 94f * s), NeonHudGraphics.Pink, s, stripes: false);
            Fill(road, new Color(0f, 0f, 0f, 0.6f));
            Fill(new Rect(road.x, road.y, road.width * level.Progress01, road.height), new Color(1f, 0.35f, 0.75f));
            GUI.Label(new Rect(road.x, road.yMax + 4f * s, road.width, 34f * s),
                ChaseText.Distance(level.Road.Length - level.FinishDistance - level.Along), label);

            if (level.State == ChaseState.Won)
            {
                // Espera a que Nina termine su despedida antes de sacar la pantalla de puntuaciones.
                bool ninaTalking = level.Dialogue != null && level.Dialogue.Pending > 0;
                if (!ninaTalking) DrawWinSummary(s);
                return;
            }

            if (level.State == ChaseState.Lost)
            {
                DrawLostOverlay(s);
            }

            NeonHudGraphics.Controls(s, controlsStyle, true);

            // Mira bajo el ratón.
            if (level.State == ChaseState.Driving)
            {
                Vector2 m = Event.current != null ? Event.current.mousePosition : Vector2.zero;
                float r = 14f * s, t = 3f * s;
                Color aim = new Color(1f, 0.35f, 0.75f);
                Fill(new Rect(m.x - r, m.y - t * 0.5f, r * 0.7f, t), aim);
                Fill(new Rect(m.x + r * 0.3f, m.y - t * 0.5f, r * 0.7f, t), aim);
                Fill(new Rect(m.x - t * 0.5f, m.y - r, t, r * 0.7f), aim);
                Fill(new Rect(m.x - t * 0.5f, m.y + r * 0.3f, t, r * 0.7f), aim);
            }
        }

        /// <summary>Pantalla de puntuación final del Nivel 4 con el mismo acabado neón animado que Levels 1–3.</summary>
        private void DrawWinSummary(float s)
        {
            if (summaryStart < 0f) summaryStart = Time.unscaledTime;
            float t = Time.unscaledTime - summaryStart;
            Matrix4x4 baseMatrix = GUI.matrix;

            LevelRecord rec = level.LastWinRecord;
            int killPts = level.Kills * 600;
            int hpPct = Mathf.RoundToInt(level.WinHealth01 * 100f);
            int hpPts = Mathf.RoundToInt(level.WinHealth01 * 5000f);
            const int escapePts = 2000;
            int totalPts = rec.Completed ? rec.BestScore : (killPts + hpPts + escapePts);
            string grade = rec.Completed && !string.IsNullOrEmpty(rec.BestGrade) ? rec.BestGrade : "B";
            Color gradeColor = GradeColor(grade);
            bool showTip = rec.Completed && !string.IsNullOrEmpty(rec.NextGrade) && !string.IsNullOrEmpty(rec.Tip);

            var rows = new List<(string label, string value)>
            {
                (Loc.Pick($"CAMIONETAS DESTRUIDAS (x{level.Kills})", $"TRUCKS WRECKED (x{level.Kills})"), "+" + LevelRecords.FormatPoints(killPts)),
                (Loc.Pick($"INTEGRIDAD DEL COCHE ({hpPct}%)", $"CAR INTEGRITY ({hpPct}%)"), "+" + LevelRecords.FormatPoints(hpPts)),
                (Loc.Pick("BONUS DE HUIDA", "GETAWAY BONUS"), "+" + LevelRecords.FormatPoints(escapePts)),
            };

            float pad = 48f * s, rowH = 46f * s, gap = 8f * s, totalH = 62f * s, gradeSize = 224f * s;
            float rowsH = rows.Count * (rowH + gap) + 12f * s + totalH;
            float contentH = Mathf.Max(rowsH, gradeSize + 76f * s) + (showTip ? 58f * s : 0f);
            float panelW = Mathf.Min(960f * s, Screen.width - 24f);
            float panelH = 128f * s + contentH + 104f * s;
            float enter = Ease01(t / 0.35f);
            var panel = new Rect((Screen.width - panelW) * 0.5f, (Screen.height - panelH) * 0.5f + (1f - enter) * 38f * s, panelW, panelH);

            // Fondo y marco neón.
            Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.58f * enter));
            NeonHudGraphics.Glow(panel, NeonHudGraphics.Cyan, s, 0.55f * enter);
            Fill(panel, WithAlpha(PanelFill, PanelFill.a * enter));
            DrawBorder(panel, 2f * s, WithAlpha(NeonHudGraphics.Cyan, enter));
            Fill(new Rect(panel.x, panel.y, panel.width, 4f * s), WithAlpha(NeonHudGraphics.Pink, enter));
            DrawStripes(new Rect(panel.xMax - 188f * s, panel.y + 28f * s, 148f * s, 54f * s), enter, s);

            // Título.
            DrawShadowed(new Rect(panel.x + pad, panel.y + 24f * s, panel.width - pad * 2f - 170f * s, 68f * s),
                ChaseText.WonText.ToUpperInvariant(), sumTitle, enter);
            Fill(new Rect(panel.x + pad, panel.y + 104f * s, panel.width - pad * 2f, 1.5f * s), WithAlpha(NeonHudGraphics.Cyan, 0.5f * enter));

            // Filas de desglose.
            float top = panel.y + 126f * s;
            float rowsW = panel.width - pad * 2f - gradeSize - 38f * s;
            float y = top;
            for (int i = 0; i < rows.Count; i++)
            {
                float a = Ease01((t - 0.32f - i * 0.12f) / 0.25f);
                if (a > 0f)
                {
                    var row = new Rect(panel.x + pad - (1f - a) * 28f * s, y, rowsW, rowH);
                    Fill(row, new Color(1f, 1f, 1f, 0.055f * a));
                    Fill(new Rect(row.x, row.y, 4f * s, row.height), WithAlpha(NeonHudGraphics.Cyan, 0.75f * a));
                    var inner = new Rect(row.x + 18f * s, row.y, row.width - 32f * s, row.height);
                    DrawShadowed(inner, rows[i].label, sumLabel, a);
                    DrawShadowed(inner, rows[i].value, sumValue, a);
                }
                y += rowH + gap;
            }

            // Total animado.
            y += 10f * s;
            float totalAt = 0.32f + rows.Count * 0.12f;
            float ta = Ease01((t - totalAt) / 0.25f);
            if (ta > 0f)
            {
                var totalRect = new Rect(panel.x + pad, y, rowsW, totalH);
                Fill(totalRect, new Color(1f, 1f, 1f, 0.10f * ta));
                DrawBorder(totalRect, 2f * s, new Color(1f, 1f, 1f, 0.9f * ta));
                float count = Ease01((t - totalAt) / 0.85f);
                var inner = new Rect(totalRect.x + 18f * s, totalRect.y, totalRect.width - 32f * s, totalRect.height);
                DrawShadowed(inner, "TOTAL", sumTotalLabel, ta);
                DrawShadowed(inner, LevelRecords.FormatPoints(Mathf.RoundToInt(totalPts * count)), sumTotalValue, ta);
            }

            // Sello de rango (NOTA / RANK) con resplandor y récord.
            float gradeAt = totalAt + 0.8f;
            float ga = Ease01((t - gradeAt) / 0.25f);
            var box = new Rect(panel.xMax - pad - gradeSize, top, gradeSize, gradeSize);
            if (ga > 0f)
            {
                NeonHudGraphics.Glow(box, gradeColor, s, ga * 1.15f);
                Fill(box, WithAlpha(PanelFill, ga));
                DrawBorder(box, 3f * s, WithAlpha(gradeColor, ga));
                DrawShadowed(new Rect(box.x, box.y + 12f * s, box.width, 30f * s), Loc.Pick("RANGO", "RANK"), sumCaption, ga);

                float stamp = Mathf.Lerp(1.85f, 1f, ga);
                GUIUtility.ScaleAroundPivot(new Vector2(stamp, stamp), box.center);
                GameHUD.SetTextColor(sumGrade, gradeColor);
                DrawShadowed(new Rect(box.x, box.y + 18f * s, box.width, box.height - 18f * s), grade, sumGrade, ga);
                GUI.matrix = baseMatrix;

                float ra = Ease01((t - gradeAt - 0.18f) / 0.28f);
                var recordRect = new Rect(box.x - 36f * s, box.yMax + 14f * s, box.width + 72f * s, 36f * s);
                if (level.IsNewWinRecord)
                {
                    float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f);
                    DrawShadowed(recordRect, HudText.NewRecordText.ToUpperInvariant(), sumRecordNew, ra * pulse);
                }
                else
                {
                    int best = Mathf.Max(level.PreviousBestScore, totalPts);
                    DrawShadowed(recordRect, HudText.Record(best).ToUpperInvariant(), sumCaption, ra);
                }
            }

            // Consejo de mejora si no se alcanzó S.
            float ha = Ease01((t - gradeAt - 0.35f) / 0.3f);
            if (showTip && ha > 0f)
            {
                var tipRect = new Rect(panel.x + pad, panel.yMax - 144f * s, panel.width - pad * 2f, 48f * s);
                Fill(tipRect, new Color(NeonHudGraphics.Cyan.r, NeonHudGraphics.Cyan.g, NeonHudGraphics.Cyan.b, 0.10f * ha));
                DrawBorder(tipRect, 1f * s, WithAlpha(NeonHudGraphics.Cyan, 0.48f * ha));
                DrawShadowed(new Rect(tipRect.x + 14f * s, tipRect.y + 4f * s, tipRect.width - 28f * s, tipRect.height - 8f * s),
                    rec.Tip, tipStyle, ha);
            }

            // Línea de acción inferior.
            Fill(new Rect(panel.x + pad, panel.yMax - 86f * s, panel.width - pad * 2f, 1f * s), WithAlpha(NeonHudGraphics.Cyan, 0.48f * enter));
            DrawShadowed(new Rect(panel.x, panel.yMax - 76f * s, panel.width, 54f * s), ChaseText.WonHintText, sub, ha);
        }

        private void DrawLostOverlay(float s)
        {
            float w = Mathf.Min(760f * s, Screen.width - 36f);
            float h = 170f * s;
            var box = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.33f, w, h);
            NeonHudGraphics.Glow(box, NeonHudGraphics.Pink, s, 0.85f);
            NeonHudGraphics.Panel(box, NeonHudGraphics.Pink, s);
            DrawShadowed(new Rect(box.x + 20f * s, box.y + 22f * s, box.width - 40f * s, 72f * s), ChaseText.LostText, big);
            DrawShadowed(new Rect(box.x + 20f * s, box.y + 104f * s, box.width - 40f * s, 44f * s), ChaseText.LostHintText, sub);
        }

        private static Color GradeColor(string grade)
        {
            switch (grade)
            {
                case "S": return NeonHudGraphics.Pink;
                case "A": return NeonHudGraphics.Gold;
                case "B": return NeonHudGraphics.Cyan;
                default: return new Color(0.84f, 0.9f, 1f, 1f);
            }
        }

        private void DrawStripes(Rect area, float alpha, float s)
        {
            Matrix4x4 before = GUI.matrix;
            float w = 13f * s, step = 28f * s;
            for (int i = 0; i < 5; i++)
            {
                var stripe = new Rect(area.x + i * step, area.y, w, area.height);
                GUI.matrix = before;
                GUIUtility.RotateAroundPivot(20f, stripe.center);
                Fill(stripe, new Color(1f, 1f, 1f, (0.12f + i * 0.06f) * alpha));
            }
            GUI.matrix = before;
        }

        private void DrawBorder(Rect r, float w, Color color)
        {
            Fill(new Rect(r.x, r.y, r.width, w), color);
            Fill(new Rect(r.x, r.yMax - w, r.width, w), color);
            Fill(new Rect(r.x, r.y, w, r.height), color);
            Fill(new Rect(r.xMax - w, r.y, w, r.height), color);
        }

        private void Fill(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, white);
            GUI.color = prev;
        }

        private static Color WithAlpha(Color c, float a) { c.a = a; return c; }

        private static float Ease01(float x)
        {
            x = Mathf.Clamp01(x);
            return 1f - (1f - x) * (1f - x) * (1f - x);
        }

        private static void DrawShadowed(Rect rect, string text, GUIStyle style, float alpha = 1f)
        {
            Color color = style.normal.textColor;
            GameHUD.SetTextColor(style, new Color(0f, 0f, 0f, 0.85f * alpha));
            GUI.Label(new Rect(rect.x + 3f, rect.y + 3f, rect.width, rect.height), text, style);
            GameHUD.SetTextColor(style, new Color(color.r, color.g, color.b, color.a * alpha));
            GUI.Label(rect, text, style);
            GameHUD.SetTextColor(style, color);
        }

        private void Ensure()
        {
            float s = NeonHudGraphics.Scale;
            if (label != null && Mathf.Approximately(s, previousScale)) return;
            previousScale = s;
            white = Texture2D.whiteTexture;
            label = new GUIStyle(GUI.skin.label) { font = hudFont, fontSize = Mathf.RoundToInt(26 * s), fontStyle = FontStyle.Bold };
            controlsStyle = new GUIStyle(label) { fontSize = Mathf.RoundToInt(20 * s), alignment = TextAnchor.MiddleCenter };
            controlsStyle.font = GUI.skin.font;
            big = new GUIStyle(label) { fontSize = Mathf.RoundToInt(48 * s), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.BoldAndItalic };
            sub = new GUIStyle(label) { fontSize = Mathf.RoundToInt(26 * s), alignment = TextAnchor.MiddleCenter };
            tipStyle = new GUIStyle(label) { fontSize = Mathf.RoundToInt(19 * s), alignment = TextAnchor.MiddleCenter, wordWrap = true };

            sumTitle = new GUIStyle(label) { fontSize = Mathf.RoundToInt(48 * s), alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.BoldAndItalic };
            sumLabel = new GUIStyle(label) { fontSize = Mathf.RoundToInt(24 * s), alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.BoldAndItalic };
            sumValue = new GUIStyle(label) { fontSize = Mathf.RoundToInt(26 * s), alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
            sumTotalLabel = new GUIStyle(label) { fontSize = Mathf.RoundToInt(32 * s), alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.BoldAndItalic };
            sumTotalValue = new GUIStyle(label) { fontSize = Mathf.RoundToInt(36 * s), alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
            sumCaption = new GUIStyle(label) { fontSize = Mathf.RoundToInt(21 * s), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.BoldAndItalic };
            sumRecordNew = new GUIStyle(label) { fontSize = Mathf.RoundToInt(25 * s), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.BoldAndItalic };
            sumGrade = new GUIStyle(label) { fontSize = Mathf.RoundToInt(144 * s), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.BoldAndItalic };

            GameHUD.SetTextColor(label, Color.white);
            GameHUD.SetTextColor(big, NeonHudGraphics.Pink);
            GameHUD.SetTextColor(sub, NeonHudGraphics.Cyan);
            GameHUD.SetTextColor(tipStyle, new Color(0.88f, 0.96f, 1f, 0.96f));
            GameHUD.SetTextColor(sumTitle, Color.white);
            GameHUD.SetTextColor(sumLabel, new Color(1f, 1f, 1f, 0.85f));
            GameHUD.SetTextColor(sumValue, NeonHudGraphics.Gold);
            GameHUD.SetTextColor(sumTotalLabel, Color.white);
            GameHUD.SetTextColor(sumTotalValue, NeonHudGraphics.Gold);
            GameHUD.SetTextColor(sumCaption, new Color(1f, 1f, 1f, 0.72f));
            GameHUD.SetTextColor(sumRecordNew, NeonHudGraphics.Pink);
            GameHUD.SetTextColor(sumGrade, NeonHudGraphics.Pink);
        }
    }
}
